public sealed class SUPerfTables
{
	SUPerfSection _page;
	string _tab;
	SuperuserTable _first;
	SuperuserTable _second;
	SuperuserTextField _search;
	string _query = "";
	string _selected = "";
	string _shape;
	Sandbox.UI.Label _name;
	List<Sandbox.UI.Label> _hookRows = new List<Sandbox.UI.Label>();
	Dictionary<string, JsonNode> _rows = new Dictionary<string, JsonNode>();
	Sandbox.UI.Panel _side;
	Sandbox.UI.Panel _status;

	public SUPerfTables( SUPerfSection page, Sandbox.UI.Panel canvas, string tab )
	{
		_page = page;
		_tab = tab;
		var column = canvas.AddChild<Sandbox.UI.Panel>( "perf-main-column" );
		var hint = tab == "modules" ? "Search modules and components" : tab == "entities" ? "Search players and models" : tab == "physics" ? "Search clusters and owners" : "Search connections and requests";
		_search = SuperuserSearchInput.Plain( column, SuperuserLocale.Text( hint ), "", 64 );
		_search.AddClass( "ui-page-search" );
		if ( tab == "modules" )
		{
			_first = Table( column, "Module,Calls/s,ms/tick,Peak ms,Budget %", new float[] { 0, 84, 92, 92, 98 } );
			System.Action<SuperuserTableRowView> name = NameCell;
			_first.CustomCells( 0, name );
			_first.Empty = SuperuserLocale.Text( "No installed modules" );
			_second = Table( column, "C# component,Instances", new float[] { 0, 100 } );
		}
		if ( tab == "entities" )
		{
			_status = column.AddChild<Sandbox.UI.Panel>( "perf-strip" );
			_first = Table( column, "Player,Owned,Props,Awake,NPC,Ragdolls,Physics share", new float[] { 0, 68, 62, 68, 54, 82, 116 } );
			SuperuserSectionHeader.Add( column, SuperuserLocale.Text( "Heavy models & prefabs" ) );
			_second = Table( column, "Path,Count,Awake,Owners", new float[] { 0, 72, 76, 140 } );
		}
		if ( tab == "physics" )
		{
			_status = column.AddChild<Sandbox.UI.Panel>( "perf-strip" );
			_first = Table( column, "Location,Awake,Fast-moving,Overlapping,Primary owner", new float[] { 0, 80, 116, 116, 140 } );
			_first.Empty = SuperuserLocale.Text( "No dense or fast-moving groups detected" );
		}
		if ( tab == "network" )
		{
			SuperuserSectionHeader.Add( column, SuperuserLocale.Text( "Connections · rates per second" ) );
			_first = Table( column, "Player,Ping ms,Jitter ms,Loss ~%,In KB/s,Out KB/s,Sent,Received", new float[] { 0, 76, 80, 76, 74, 84, 66, 86 } );
			SuperuserSectionHeader.Add( column, SuperuserLocale.Text( "Superuser · top requests and commands" ) );
			_second = Table( column, "Request,Calls / second", new float[] { 0, 150 } );
			_second.Empty = SuperuserLocale.Text( "No measured requests this second" );
			return;
		}
		_side = canvas.AddChild<Sandbox.UI.Panel>( "perf-inspector superuser-scroll" );
		Details( "" );
	}

	SuperuserTable Table( Sandbox.UI.Panel parent, string titles, float[] sizes )
	{
		var table = parent.AddChild( new SuperuserTable() );
		table.AddClass( "dense perf-table" );
		var names = titles.Split( ',' );
		for ( int i = 0; i < names.Length; i++ )
		{
			var numeric = i > 0 && !names[i].ToLowerInvariant().Contains( "owner" );
			table.AddColumn( SuperuserLocale.Text( names[i] ), sizes[i], true, numeric );
			if ( numeric ) table.SetQuiet( i );
		}
		if ( _tab != "network" )
		{
			table.ActivateOnClick = true;
			System.Action<string> select = Details;
			table.RowActivated = select;
		}
		return table;
	}
	// The column is narrow: the icon says where an addon comes from, so the room is left for its name
	void NameCell( SuperuserTableRowView view )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "perf-name" );
		var mark = SuperuserAddonMark.Icon( cell, "" );
		var name = SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( "" ) ) );
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is null ) return;
			SuperuserAddonMark.ShowPackage( mark, _rows[row.Key]["external"]?.ToString() );
			name.Text = row.CellAt( 0 );
		};
		view.AddCustomCell( cell, bind );
	}
	static void Fit( SuperuserTable table )
	{
		if ( table is null ) return;
		var height = table.ScrollBody.Box.Rect.Height * table.ScaleFromScreen;
		if ( height >= 32 ) table.FitRows( (int)((height + 0.1f) / 32) );
	}
	public void Filter()
	{
		Fit( _first );
		Fit( _second );
		if ( _query == (_search.Text ?? "") ) return;
		_query = _search.Text ?? "";
		_first.Search( _query );
		if ( _second is not null ) _second.Search( _query );
	}
	static string RowKey( string source, JsonNode item ) => source + ":" + (item["stable"] ?? item["id"] ?? item["name"]).ToString();
	void Append( List<SuperuserTableRow> rows, string source, string fields )
	{
		var columns = fields.Split( ',' );
		foreach ( var item in _page.Snapshot[source] as JsonArray )
		{
			var key = RowKey( source, item );
			if ( _rows.ContainsKey( key ) ) key += ":" + rows.Count;
			_rows[key] = item;
			var row = new SuperuserTableRow { Key = key };
			foreach ( var field in columns )
			{
				var text = item[field]?.ToString() ?? "—";
				var numeric = field != "name" && field != "primary" && field != "players";
				row.SortKeys.Add( numeric && text != "—" ? Math.Round( SUPerfSection.Number( item, field ) * 100000 ).ToString( "F0" ) : text );
				if ( text != "—" && (field == "perSec" || field == "avgMs" || field == "peakMs" || field == "budgetPct") ) text = SUPerfSection.Value( item, field );
				if ( field == "estimatedAwakeSharePct" && text != "—" ) text = "~" + text + "%";
				row.Cells.Add( text );
				row.Tips.Add( field == "deepPairs" ? SuperuserLocale.Format( "Pairs sampled: {0}", item["testedPairs"].ToString(), null, null ) : text );
			}
			rows.Add( row );
		}
	}
	public void Refresh()
	{
		_rows.Clear();
		var sample = _page.Snapshot["now"];
		var first = new List<SuperuserTableRow>();
		var second = new List<SuperuserTableRow>();
		if ( _tab == "modules" )
		{
			Append( first, "modules", "name,perSec,avgMs,peakMs,budgetPct" );
			Append( second, "components", "name,instances" );
			_first.Style.FlexGrow = 0;
			_first.Style.FlexBasis = Sandbox.UI.Length.Pixels( 36 + Math.Clamp( first.Count, 1, 3 ) * 32 + (first.Count > 3 ? 36 : 0) );
		}
		if ( _tab == "entities" )
		{
			_status.DeleteChildren( true );
			SUPerfChart.Chip( _status, 0, _page.Snapshot["owned"].GetValue<bool>() ? "Recorded spawns" : "Network owners (estimate)", "" );
			SUPerfChart.Chip( _status, 0, "Particles", SUPerfSection.Value( sample, "particles" ) );
			SUPerfChart.Chip( _status, 0, "Decals", SUPerfSection.Value( sample, "decals" ) );
			Append( first, "players", "name,total,props,awake,npcs,ragdolls,estimatedAwakeSharePct" );
			Append( second, "models", "name,total,awake,players" );
		}
		if ( _tab == "physics" )
		{
			var sleeping = SUPerfSection.Number( sample, "bodies" ) - SUPerfSection.Number( sample, "awake" );
			_status.DeleteChildren( true );
			SUPerfChart.Chip( _status, 0, "Awake", SUPerfSection.Value( sample, "awake" ) );
			SUPerfChart.Chip( _status, 0, "Sleeping", sample["bodies"] is null ? "—" : sleeping.ToString() );
			SUPerfChart.Chip( _status, 0, "Joint components", SUPerfSection.Value( sample, "joints" ) );
			SUPerfChart.Chip( _status, 0, "Ragdolls (est.)", SUPerfSection.Value( sample, "ragdolls" ) );
			Append( first, "clusters", "name,awake,fast,deepPairs,primary" );
		}
		if ( _tab == "network" )
		{
			Append( first, "network", "name,pingMs,jitterMs,lossEstimatePct,inKBs,outKBs,sentPerSec,receivedPerSec" );
			Append( second, "commands", "name,perSec" );
		}
		_first.SetRows( first );
		if ( _second is not null ) _second.SetRows( second );
		if ( _side is null ) return;
		Details( _selected );
	}
	void Details( string key )
	{
		var current = _rows.ContainsKey( key ) ? _rows[key] : null;
		var shape = current is null ? "none:" + key : key + ":" + current["enabled"] + ":" + current["safe"] + ":" + current["props"] + ":" + current["ragdolls"] + ":" + _page.Snapshot["actions"] + ":" + _page.Snapshot["travel"] + ":" + (current["hooks"] as JsonArray)?.Count;
		_selected = key;
		_first.Select( current is null || key.StartsWith( "models:" ) || key.StartsWith( "components:" ) ? "" : key );
		if ( _second is not null ) _second.Select( current is not null && _first.Selected == "" ? key : "" );
		if ( _shape == shape )
		{
			if ( current is not null )
			{
				_name.Text = current["name"].ToString();
				for ( int i = 0; i < _hookRows.Count; i++ ) _hookRows[i].Text = Hook( current["hooks"][i] );
			}
			return;
		}
		_shape = shape;
		_hookRows.Clear();
		_side.DeleteChildren( true );
		SuperuserSectionHeader.Add( _side, SuperuserLocale.Text( "Details & actions" ) );
		if ( !_rows.ContainsKey( key ) )
		{
			_side.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( key == "" ? "Select a row to inspect it." : "Selection expired. Choose a current row." ), "perf-copy" ) );
			return;
		}
		var item = _rows[key];
		_name = _side.AddChild( new Sandbox.UI.Label( item["name"].ToString(), "perf-copy" ) );
		var kind = key.Substring( 0, key.IndexOf( ':' ) - 1 );
		if ( kind == "component" ) _side.AddChild( new Sandbox.UI.Label( SuperuserLocale.Format( "{0} instances. Timings and allocations are unavailable.", item["instances"].ToString(), null, null ), "perf-copy" ) );
		if ( kind == "module" )
		{
			if ( item["enabled"] is null ) { _side.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Module access required for hook details." ), "perf-copy" ) ); return; }
			var enabled = item["enabled"].GetValue<bool>();
			if ( item["external"] is not null ) SuperuserAddonMark.Line( _side, item["external"].ToString(), SuperuserAddonMark.Package( item["external"].ToString() ) );
			else ActionButton( enabled ? "Pause module" : "Resume module", enabled ? "pause" : "resume", "" );
			if ( enabled && item["external"] is null ) ActionButton( "Reload module", "reload", "" );
			SuperuserSectionHeader.Add( _side, SuperuserLocale.Text( "Hooks · calls / peak ms" ) );
			foreach ( var hook in item["hooks"] as JsonArray ) _hookRows.Add( _side.AddChild( new Sandbox.UI.Label( Hook( hook ), "perf-copy" ) ) );
			if ( item["hooksTotal"] is not null ) _side.AddChild( new Sandbox.UI.Label( SuperuserLocale.Format( "Showing the {0} busiest of {1} hooks.", _hookRows.Count.ToString(), item["hooksTotal"].ToString(), null ), "perf-copy" ) );
		}
		var safe = item["safe"] is not null && item["safe"].GetValue<bool>();
		if ( kind == "player" )
		{
			var id = item["id"].ToString();
			System.Action inspect = () => SuperuserMenuSections.PlayerWindow( _page.Body, id );
			if ( _page.Data.Has( SuperuserPermissions.PlayersView ) ) _side.AddChild( new SuperuserButton( SuperuserLocale.Text( "Inspect player" ), "secondary", inspect ) );
			if ( safe && id != _page.Data.SteamId() )
			{
				if ( SUPerfSection.Number( item, "props" ) > 0 )
				{
					ActionButton( "Freeze props", "freeze", "" );
					ActionButton( "Sleep physics", "sleep", "" );
					ActionButton( "Cleanup props", "cleanup", "" );
				}
				if ( SUPerfSection.Number( item, "ragdolls" ) > 0 ) ActionButton( "Cleanup ragdolls", "ragdolls", "" );
			}
			else _side.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Nothing to clean up for this player." ), "perf-copy" ) );
		}
		if ( kind == "cluster" )
		{
			_name.Tooltip = SuperuserLocale.Format( "Pairs sampled: {0}", item["testedPairs"].ToString(), null, null );
			if ( _page.Snapshot["travel"].GetValue<bool>() ) ActionButton( "Teleport to cluster", "travel", "" );
			else _side.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "No controllable player body for teleport." ), "perf-copy" ) );
			if ( safe ) { ActionButton( "Freeze cluster", "freezeCluster", "" ); ActionButton( "Remove cluster props", "removeCluster", "" ); }
		}
		if ( kind == "model" ) ActionButton( "Highlight for 10s", "highlight", "" );
		if ( kind == "model" && safe ) ActionButton( "Cleanup model", "removeModel", "" );
		foreach ( var offer in _page.Snapshot["actions"] as JsonArray ) if ( offer["kind"].ToString() == kind ) ActionButton( offer["label"].ToString(), "custom", offer["token"].ToString() );
	}
	static string Hook( JsonNode hook ) => hook["name"] + "\n" + hook["calls"] + " / " + SUPerfSection.Value( hook, "peakMs" ) + " ms";
	void ActionButton( string label, string verb, string command )
	{
		if ( !_page.Data.Has( SUPerfPolicy.Permission( verb ) ) ) return;
		var key = _selected;
		System.Action run = () =>
		{
			// While paused the visible ordering is frozen, not the server's authority or the row's lifetime.
			var current = _page.Host.PerfClient.Snapshot;
			var source = key.Substring( 0, key.IndexOf( ':' ) );
			if ( current is not null && current[source] is JsonArray items )
				foreach ( var item in items )
					if ( item["token"] is not null && RowKey( source, item ) == key ) { _page.Send( verb, item["token"].ToString(), command ); return; }
			_rows.Remove( key );
			Details( key );
		};
		_side.AddChild( new SuperuserButton( SuperuserLocale.Text( label ), "secondary", run ) );
	}
}
