public sealed class SUPerfTables
{
	SUPerfSection _page;
	string _tab;
	SuperuserTable _first;
	SuperuserTable _second;
	SuperuserTextField _search;
	string _query = "";
	string _selected = "";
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
			_first = Table( column, "Component / Module,Source,Instances,Avg ms,Peak ms,Budget %", new float[] { 0, 80, 84, 74, 76, 90 } );
		}
		if ( tab == "entities" )
		{
			_status = column.AddChild( new Sandbox.UI.Label( "", "perf-legend" ) );
			_first = Table( column, "Player,Owned,Props,Awake,NPC,Rag est.,Cost est. %", new float[] { 0, 72, 70, 70, 60, 74, 96 } );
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
			_first = Table( column, "Player,Ping ms,Jitter ms,Loss est. %,In KB/s,Out KB/s,Sent,Received", new float[] { 0, 82, 86, 104, 88, 88, 72, 92 } );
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
		for ( int i = 0; i < names.Length; i++ ) table.AddColumn( names[i], sizes[i], true, i > 0 && names[i] != "Source" && !names[i].ToLowerInvariant().Contains( "owner" ) );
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
	}
	void Append( List<SuperuserTableRow> rows, string source, string fields )
	{
		var columns = fields.Split( ',' );
		foreach ( var item in _page.Snapshot[source] as JsonArray )
		{
			var key = source + ":" + (item["id"] ?? item["name"]).ToString();
			if ( _rows.ContainsKey( key ) ) key += ":" + rows.Count;
			_rows[key] = item;
			var row = new SuperuserTableRow { Key = key };
			foreach ( var field in columns )
			{
				var text = field == "source" ? (source == "modules" ? "sBreen" : "C#") : item[field]?.ToString() ?? "—";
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
			Append( first, "modules", "name,source,instances,avgMs,peakMs,budgetPct" );
			Append( first, "components", "name,source,instances,avgMs,peakMs,budgetPct" );
		}
		if ( _tab == "entities" )
		{
			_status.Text = _page.Snapshot["owned"].GetValue<bool>() ? "Player spawns      Particles  " + sample["particles"] + "      Decals  " + sample["decals"] : "Game does not expose spawn ownership · Player totals unavailable";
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
		if ( !_rows.ContainsKey( _selected ) ) _selected = first.Count > 0 ? first[0].Key : second.Count > 0 ? second[0].Key : "";
		Details( _selected );
	}
	void Details( string key )
	{
		_selected = key;
		_side.DeleteChildren( true );
		SectionHeader.Add( _side, "Details & actions" );
		if ( !_rows.ContainsKey( key ) )
		{
			_side.AddChild( new Sandbox.UI.Label( _tab == "physics" ? "Clusters: five awake bodies, two at 750 units/s or a deep overlap." : "Select a row to inspect it.", "perf-copy" ) );
			return;
		}
		var item = _rows[key];
		_side.AddChild( new Sandbox.UI.Label( item["name"].ToString(), "perf-copy" ) );
		var kind = key.Substring( 0, key.IndexOf( ':' ) - 1 );
		if ( kind == "component" ) _side.AddChild( new Sandbox.UI.Label( "C# · " + item["instances"] + " instances. Method timings and allocation data are not exposed to addons.", "perf-copy" ) );
		if ( kind == "module" )
		{
			var enabled = item["enabled"].GetValue<bool>();
			ActionButton( enabled ? "Pause module" : "Resume module", enabled ? "pause" : "resume", "" );
			if ( enabled ) ActionButton( "Reload module", "reload", "" );
			SectionHeader.Add( _side, "Hooks · calls / peak ms" );
			foreach ( var hook in item["hooks"] as JsonArray ) _side.AddChild( new Sandbox.UI.Label( hook["name"] + "  " + hook["calls"] + " / " + SUPerfSection.Value( hook, "peakMs" ), "perf-copy" ) );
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
		if ( kind == "model" && safe ) ActionButton( "Cleanup model", "removeModel", "" );
		foreach ( var offer in _page.Snapshot["actions"] as JsonArray ) if ( offer["kind"].ToString() == kind ) ActionButton( offer["label"].ToString(), "custom", offer["token"].ToString() );
	}
	void ActionButton( string label, string verb, string command )
	{
		if ( !_page.Data.Has( SUPerfPolicy.Permission( verb ) ) ) return;
		var key = _selected;
		System.Action run = () => { if ( _rows.ContainsKey( key ) ) _page.Send( verb, _rows[key]["token"].ToString(), command ); };
		_side.AddChild( new SuperuserButton( label, "secondary", run ) );
	}
}
