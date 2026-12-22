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
	Sandbox.UI.Label _status;

	public SUPerfTables( SUPerfSection page, Sandbox.UI.Panel canvas, string tab )
	{
		_page = page;
		_tab = tab;
		var column = canvas.AddChild<Sandbox.UI.Panel>( "perf-main-column" );
		if ( tab == "modules" )
		{
			_search = SearchInput.Plain( column, "Search modules and components", "", 64 );
			_first = Table( column, "sBreen module,Calls/s,ms/tick,Peak ms,Budget %", new float[] { 0, 74, 82, 84, 88 } );
			_first.Empty = SuperuserLocale.Text( "No installed modules" );
			_second = Table( column, "C# component,Instances", new float[] { 0, 100 } );
		}
		if ( tab == "entities" )
		{
			_status = column.AddChild( new Sandbox.UI.Label( "", "perf-legend" ) );
			_first = Table( column, "Player,Owned,Props,Awake,NPC,Rag ~,Cost ~%", new float[] { 0, 64, 60, 64, 52, 60, 74 } );
			SectionHeader.Add( column, "Heavy models & prefabs" );
			_second = Table( column, "Path,Count,Awake,Owners", new float[] { 0, 72, 76, 140 } );
		}
		if ( tab == "physics" )
		{
			_status = column.AddChild( new Sandbox.UI.Label( "", "perf-legend" ) );
			_first = Table( column, "Location,Awake,Fast,Deep pairs,Primary owner", new float[] { 0, 80, 64, 104, 140 } );
			_first.Empty = "No dense or fast-moving groups detected";
		}
		if ( tab == "network" )
		{
			SectionHeader.Add( column, "Connections · rates per second" );
			_first = Table( column, "Player,Ping ms,Jitter ms,Loss ~%,In KB/s,Out KB/s,Sent,Received", new float[] { 0, 76, 80, 76, 74, 84, 66, 86 } );
			SectionHeader.Add( column, "Superuser · top requests and commands" );
			_second = Table( column, "Request,Calls / second", new float[] { 0, 150 } );
			_second.Empty = "No measured requests this second";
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
	public void Filter()
	{
		if ( _search is null || _query == (_search.Text ?? "") ) return;
		_query = _search.Text ?? "";
		_first.Search( _query );
		_second.Search( _query );
	}
	void Append( List<SuperuserTableRow> rows, string source, string fields )
	{
		var columns = fields.Split( ',' );
		foreach ( var item in _page.Snapshot[source] as JsonArray )
		{
			var key = source + ":" + (item["stable"] ?? item["id"] ?? item["name"]).ToString();
			if ( _rows.ContainsKey( key ) ) key += ":" + rows.Count;
			_rows[key] = item;
			var row = new SuperuserTableRow { Key = key };
			foreach ( var field in columns )
			{
				var text = item[field]?.ToString() ?? "—";
				var numeric = field != "name" && field != "primary" && field != "players";
				row.SortKeys.Add( numeric && text != "—" ? Math.Round( SUPerfSection.Number( item, field ) * 100000 ).ToString( "F0" ) : text );
				row.Cells.Add( text );
				row.Tips.Add( text );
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
		}
		if ( _tab == "entities" )
		{
			_status.Text = SuperuserLocale.Text( _page.Snapshot["owned"].GetValue<bool>() ? "Recorded spawns" : "Network owners (estimate)" ) + "    " + SuperuserLocale.Text( "Particles" ) + "  " + sample["particles"] + "    " + SuperuserLocale.Text( "Decals" ) + "  " + sample["decals"];
			Append( first, "players", "name,total,props,awake,npcs,ragdolls,estimatedAwakeSharePct" );
			Append( second, "models", "name,total,awake,players" );
		}
		if ( _tab == "physics" )
		{
			var sleeping = SUPerfSection.Number( sample, "bodies" ) - SUPerfSection.Number( sample, "awake" );
			_status.Text = "Awake  " + sample["awake"] + "     Sleeping  " + sleeping + "     Joint components  " + sample["joints"] + "     Ragdolls (est.)  " + sample["ragdolls"];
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
		SectionHeader.Add( _side, "Details & actions" );
		if ( !_rows.ContainsKey( key ) )
		{
			_side.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( key == "" ? "Select a row to inspect it." : "Selection expired. Choose a current row." ), "perf-copy" ) );
			return;
		}
		var item = _rows[key];
		_name = _side.AddChild( new Sandbox.UI.Label( item["name"].ToString(), "perf-copy" ) );
		var kind = key.Substring( 0, key.IndexOf( ':' ) - 1 );
		if ( kind == "component" ) _side.AddChild( new Sandbox.UI.Label( "C# · " + item["instances"] + " instances. Method timings and allocation data are not exposed to addons.", "perf-copy" ) );
		if ( kind == "module" )
		{
			if ( item["enabled"] is null ) { _side.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Module access required for hook details." ), "perf-copy" ) ); return; }
			var enabled = item["enabled"].GetValue<bool>();
			ActionButton( enabled ? "Pause module" : "Resume module", enabled ? "pause" : "resume", "" );
			if ( enabled ) ActionButton( "Reload module", "reload", "" );
			SectionHeader.Add( _side, "Hooks · calls / peak ms" );
			foreach ( var hook in item["hooks"] as JsonArray ) _hookRows.Add( _side.AddChild( new Sandbox.UI.Label( Hook( hook ), "perf-copy" ) ) );
		}
		var safe = item["safe"] is not null && item["safe"].GetValue<bool>();
		if ( kind == "player" )
		{
			var id = item["id"].ToString();
			System.Action inspect = () => SuperuserMenuSections.PlayerWindow( _page.Body, id );
			if ( _page.Data.Has( SuperuserPermissions.PlayersView ) ) _side.AddChild( new SuperuserButton( "Inspect player", "secondary", inspect ) );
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
			else _side.AddChild( new Sandbox.UI.Label( "No eligible spawns from another player.", "perf-copy" ) );
		}
		if ( kind == "cluster" )
		{
			_side.AddChild( new Sandbox.UI.Label( "Pairs sampled: " + item["testedPairs"], "perf-copy" ) );
			if ( _page.Snapshot["travel"].GetValue<bool>() ) ActionButton( "Teleport to cluster", "travel", "" );
			else _side.AddChild( new Sandbox.UI.Label( "No controllable player body for teleport.", "perf-copy" ) );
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
		System.Action run = () => { if ( _rows.ContainsKey( key ) ) _page.Send( verb, _rows[key]["token"].ToString(), command ); };
		_side.AddChild( new SuperuserButton( SuperuserLocale.Text( label ), "secondary", run ) );
	}
}
