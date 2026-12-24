/// <summary>The quick look at another server, beside the list: its numbers, players and modules, read only.</summary>
public sealed class SUNetInspect : Sandbox.UI.Panel
{
	SUNetServers _tab;
	string _id;
	Dictionary<string, Sandbox.UI.Label> _metrics = new Dictionary<string, Sandbox.UI.Label>();
	Sandbox.UI.Label _state;
	Sandbox.UI.Panel _players;
	Sandbox.UI.Panel _modules;
	string _shown = "";
	float _next;

	public SUNetInspect( SUNetServers tab, string id )
	{
		_tab = tab;
		_id = id;
		AddClass( "net-drawer" );
		var server = tab.Section.Network.Server( id );
		System.Action close = () => { _tab.CloseLook(); };
		AddChild<Sandbox.UI.Panel>( "net-drawer-shade" ).AddEventListener( "onclick", close );
		var card = AddChild<Sandbox.UI.Panel>( "net-drawer-card" );
		var head = card.AddChild<Sandbox.UI.Panel>( "net-drawer-head" );
		SuperuserText.Clip( head.AddChild( new Sandbox.UI.Label( server is null ? "" : server.Name, "net-drawer-title" ) ) );
		SuperuserIconButton.Close( head, close );
		_state = SUNetWords.Text( card, "", "net-hint" );
		var strip = card.AddChild<Sandbox.UI.Panel>( "net-metrics" );
		foreach ( var name in new string[] { "Players", "Gamemode", "Map", "Tickrate / Frame", "Uptime" } )
		{
			var cell = strip.AddChild<Sandbox.UI.Panel>( "net-metric" );
			SUNetWords.Text( cell, name, "net-metric-name" );
			_metrics[name] = SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( "…", "net-metric-value" ) ) );
		}
		var body = card.AddChild<Sandbox.UI.Panel>( "net-drawer-body superuser-scroll" );
		SuperuserSectionHeader.Add( body, SuperuserLocale.Text( "Players" ) );
		_players = body.AddChild<Sandbox.UI.Panel>( "net-drawer-list" );
		SuperuserSectionHeader.Add( body, SuperuserLocale.Text( "Modules" ) );
		_modules = body.AddChild<Sandbox.UI.Panel>( "net-drawer-pills" );
		var foot = card.AddChild<Sandbox.UI.Panel>( "net-actions" );
		System.Action manage = () => { _tab.Manage( _id ); };
		SUNetWords.Button( foot, "Manage Full Panel", "primary", manage );
		tab.Section.Network.Look = new SUNetLook( id );
		Refresh();
	}

	public void Leave() => _tab.Section.Network.EndLook();

	public override void Tick()
	{
		base.Tick();
		if ( RealTime.Now < _next ) return;
		_next = RealTime.Now + 0.5f;
		Refresh();
	}

	public void Refresh()
	{
		var server = _tab.Section.Network.Server( _id );
		var look = _tab.Section.Network.Look;
		if ( server is null || look is null || look.Server != _id ) return;
		look.Keep();
		_state.Text = look.Refused != "" ? look.Refused : server.Live && !server.Online ? SuperuserLocale.Text( "Offline. This is what it last reported." )
			: SuperuserLocale.Text( "Last Sync" ) + ": " + SUNetWords.Ago( server.SeenTicks ) + (look.Details is null ? "  ·  " + SuperuserLocale.Text( "Asking for its players and modules" ) : "");
		_metrics["Players"].Text = server.Live ? server.Players + "/" + server.MaxPlayers : "…";
		_metrics["Gamemode"].Text = server.Gamemode == "" ? "…" : SUNetWords.Game( server.Gamemode );
		_metrics["Map"].Text = server.Map == "" ? "…" : server.Map;
		_metrics["Tickrate / Frame"].Text = server.Live ? server.Tickrate.ToString( "0" ) + " / " + server.FrameMs.ToString( "0.0" ) + " ms" : "…";
		_metrics["Uptime"].Text = server.Live ? SUNetWords.Length( server.UptimeSeconds ) : "…";
		var text = look.Details is null ? "" : look.Details.ToJsonString();
		if ( text == _shown ) return;
		_shown = text;
		_players.DeleteChildren( true );
		_modules.DeleteChildren( true );
		if ( look.Details is null ) return;
		var players = SUNetJson.List( look.Details, "players" ) ?? new JsonArray();
		for ( var i = 0; i < players.Count && i < 128; i++ )
		{
			if ( players[i] is not JsonArray row || row.Count != 4 ) continue;
			var line = _players.AddChild<Sandbox.UI.Panel>( "net-drawer-row" );
			SuperuserText.Clip( line.AddChild( new Sandbox.UI.Label( SUNetJson.TextOf( row[1] ), "net-drawer-name" ) ) );
			line.AddChild( new Sandbox.UI.Label( SUNetJson.TextOf( row[3] ), "net-drawer-rank" ) );
			line.AddChild( new Sandbox.UI.Label( SUNetJson.LongOf( row[2] ) + " ms", "net-drawer-ping" ) );
		}
		if ( players.Count == 0 ) SUNetWords.Text( _players, "Nobody is on it.", "net-hint" );
		var modules = SUNetJson.List( look.Details, "modules" ) ?? new JsonArray();
		for ( var i = 0; i < modules.Count && i < 128; i++ )
			if ( modules[i] is JsonArray module && module.Count == 4 )
			{
				var on = SUNetJson.LongOf( module[3] ) == 1;
				SuperuserStatusBadge.Add( _modules, SUNetJson.TextOf( module[1] ) + (on ? "" : " · " + SuperuserLocale.Text( "off" )), on ? "ok" : "muted" );
			}
		if ( modules.Count == 0 ) SUNetWords.Text( _modules, "No modules are installed.", "net-hint" );
	}
}
