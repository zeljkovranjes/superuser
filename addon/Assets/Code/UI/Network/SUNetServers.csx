/// <summary>Tab 1: every linked server with its state, a quick look, its full panel and, for the owner, removing it.</summary>
public sealed class SUNetServers : Sandbox.UI.Panel
{
	SUNetSection _section;
	Sandbox.UI.Panel _list;
	Sandbox.UI.Panel _owner;
	Dictionary<string, SUNetServerRow> _rows = new Dictionary<string, SUNetServerRow>();
	SUNetInspect _look;
	string _ownerText = "";

	public SUNetServers( SUNetSection section )
	{
		_section = section;
		AddClass( "net-tab superuser-scroll" );
		var head = AddChild<Sandbox.UI.Panel>( "net-row net-head" );
		foreach ( var title in new string[] { "Server", "Players", "Last Sync", "Punishments" } ) SUNetWords.Text( head, title, "net-cell net-" + title.ToLowerInvariant().Replace( " ", "-" ) );
		SUNetWords.Text( head, "", "net-cell net-tools" );
		_list = AddChild<Sandbox.UI.Panel>( "net-rows" );
		_owner = AddChild<Sandbox.UI.Panel>( "net-owner hidden" );
	}

	public SUNetSection Section => _section;

	public override void Tick()
	{
		base.Tick();
		if ( IsVisible ) SUNetAsk.List( this );
	}

	public void Refresh()
	{
		var network = _section.Network;
		var seen = new HashSet<string>();
		foreach ( var server in network.Servers )
		{
			seen.Add( server.Id );
			if ( !_rows.ContainsKey( server.Id ) ) _rows[server.Id] = _list.AddChild( new SUNetServerRow( this, server.Id ) );
			_rows[server.Id].Show( server );
		}
		foreach ( var id in _rows.Keys.ToList() )
		{
			if ( seen.Contains( id ) ) continue;
			_rows[id].Delete( true );
			_rows.Remove( id );
		}
		if ( _look is not null ) _look.Refresh();
		Overview( network );
	}

	// For the network owner: who has a remote session open, and commands that haven't ended
	void Overview( SUNetClient network )
	{
		var text = "";
		foreach ( var session in network.Sessions ) text += session.ToJsonString();
		foreach ( var command in network.Commands ) text += command.ToJsonString();
		if ( text == _ownerText ) return;
		_ownerText = text;
		_owner.DeleteChildren( true );
		_owner.SetClass( "hidden", text == "" );
		if ( network.Sessions.Count > 0 ) SuperuserSectionHeader.Add( _owner, SuperuserLocale.Text( "Open remote sessions" ) );
		foreach ( var session in network.Sessions )
		{
			var id = SUNetJson.Text( session, "id" );
			var row = _owner.AddChild<Sandbox.UI.Panel>( "net-owner-row" );
			SUNetWords.Text( row, "", "net-owner-text" ).Text = $"{SUNetJson.Text( session, "name" )}  ·  {SUNetJson.Text( session, "from" )} → {SUNetJson.Text( session, "to" )}";
			System.Action end = () => { SUNetAsk.Stop( "end", id ); };
			SUNetWords.Button( row, "End", "secondary", end );
		}
		if ( network.Commands.Count > 0 ) SuperuserSectionHeader.Add( _owner, SuperuserLocale.Text( "Commands on their way" ) );
		foreach ( var command in network.Commands )
		{
			var id = SUNetJson.Text( command, "id" );
			var state = SUNetJson.Text( command, "state" );
			var row = _owner.AddChild<Sandbox.UI.Panel>( "net-owner-row" );
			SuperuserStatusBadge.Add( row, SuperuserLocale.Text( SUNetWords.Order( state, SUNetJson.Text( command, "to" ) ) ), SUNetWords.OrderTone( state ) );
			SUNetWords.Text( row, "", "net-owner-text" ).Text = $"{SUNetJson.Text( command, "text" )}  ·  {SUNetJson.Text( command, "to" )}  ·  {SUNetJson.Text( command, "name" )}";
			if ( state == "running" || !SUNetJson.Flag( command, "here" ) ) continue;
			System.Action cancel = () => { SUNetAsk.Stop( "cancel", id ); };
			SUNetWords.Button( row, "Cancel", "secondary", cancel );
		}
	}

	public void Look( string id )
	{
		CloseLook();
		_look = _section.Body.AddChild( new SUNetInspect( this, id ) );
	}

	public void CloseLook()
	{
		if ( _look is null ) return;
		_look.Leave();
		_look.Delete( true );
		_look = null;
	}

	public void Manage( string id )
	{
		CloseLook();
		var root = SuperuserMenuSections.Root( this );
		if ( root is not null ) root.ShowServer( id );
	}

	public void Revoke( string id )
	{
		var server = _section.Network.Server( id );
		if ( server is null ) return;
		var modal = SuperuserModal.Open( _section.Body, "md", SuperuserLocale.Text( "Revoke & Remove" ) + " " + server.Name + "?", "" );
		modal.StyleSheet.Load( "/Code/UI/Network/SUNet.scss" );
		SUNetWords.Text( modal.Body, "Its key stops working at once, on every server. Use this when a server was taken over or isn't yours any more.", "modal-text" );
		SUNetWords.Text( modal.Body, "Undo the bans, gags and warnings it made in", "net-label" );
		var window = modal.Body.AddChild( new SuperuserSegmented() );
		window.Add( "none", SuperuserLocale.Text( "None" ), "", SuperuserLocale.Text( "Keep all of them" ) );
		window.Add( "1h", SuperuserLocale.Text( "Last 1 Hour" ), "", "" );
		window.Add( "24h", SuperuserLocale.Text( "Last 24 Hours" ), "", "" );
		window.Add( "7d", SuperuserLocale.Text( "Last 7 Days" ), "", "" );
		window.Add( "all", SuperuserLocale.Text( "All Time" ), "", "" );
		window.Set( "none", false );
		SUNetWords.Text( modal.Body, "Counted from when a punishment reached the network, not from the time the server wrote on it.", "net-hint" );
		if ( id == _section.Network.Main ) SUNetWords.Text( modal.Body, "This is the main server. Choose another one under Sync & Settings afterwards, or nobody can change network ranks.", "net-hint warn" );
		System.Func<string> line = () => "network revoke " + id + " " + window.Value;
		_section.AskOwner( modal, SuperuserLocale.Text( "Revoke & Remove" ), "destructive danger", line );
	}
}

/// <summary>One linked server.</summary>
public sealed class SUNetServerRow : Sandbox.UI.Panel
{
	SUNetServers _tab;
	string _id;
	Sandbox.UI.Label _dot;
	Sandbox.UI.Label _name;
	Sandbox.UI.Label _note;
	Sandbox.UI.Label _players;
	Sandbox.UI.Label _sync;
	Sandbox.UI.Label _count;
	SuperuserButton _look;
	SuperuserButton _manage;
	SuperuserButton _revoke;

	public SUNetServerRow( SUNetServers tab, string id )
	{
		_tab = tab;
		_id = id;
		AddClass( "net-row" );
		var name = AddChild<Sandbox.UI.Panel>( "net-cell net-server" );
		_dot = name.AddChild( new Sandbox.UI.Label( "○", "net-dot" ) );
		_dot.TooltipClass = "superuser-tooltip";
		var words = name.AddChild<Sandbox.UI.Panel>( "net-server-words" );
		_name = SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( "", "net-server-name" ) ) );
		_note = SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( "", "net-server-note" ) ) );
		_players = AddChild( new Sandbox.UI.Label( "", "net-cell net-players" ) );
		_sync = AddChild( new Sandbox.UI.Label( "", "net-cell net-last-sync" ) );
		_count = AddChild( new Sandbox.UI.Label( "", "net-cell net-punishments" ) );
		var tools = AddChild<Sandbox.UI.Panel>( "net-cell net-tools ui-compact-actions" );
		System.Action look = () => { _tab.Look( _id ); };
		_look = SUNetWords.Button( tools, "Inspect", "ghost", look );
		System.Action manage = () => { _tab.Manage( _id ); };
		_manage = SUNetWords.Button( tools, "Manage Full Panel", "secondary", manage );
		System.Action revoke = () => { _tab.Revoke( _id ); };
		_revoke = SUNetWords.Button( tools, "Revoke & Remove", "destructive", revoke );
	}

	public void Show( SUNetClientServer server )
	{
		var network = _tab.Section.Network;
		var here = server.Id == network.Here;
		var online = here || server.Online;
		_dot.Text = online ? "●" : "○";
		_dot.SetClass( "online", online );
		_dot.Tooltip = SuperuserLocale.Text( !server.Live && !here ? "Checking" : online ? "Online" : "Offline" );
		_name.Text = server.Name;
		var note = new List<string>();
		if ( here ) note.Add( SuperuserLocale.Text( "This server" ) );
		if ( server.Id == network.Main ) note.Add( SuperuserLocale.Text( "Main server" ) );
		if ( server.Gamemode != "" ) note.Add( SUNetWords.Game( server.Gamemode ) );
		if ( !server.Remote ) note.Add( SuperuserLocale.Text( "Remote management is off" ) );
		else if ( server.Live && server.Map != "" ) note.Add( server.Map );
		_note.Text = string.Join( "  ·  ", note );
		_players.Text = !server.Live ? "…" : server.Online ? server.Players + "/" + server.MaxPlayers : SuperuserLocale.Text( "Offline" );
		_sync.Text = !server.Live ? "…" : SUNetWords.Ago( here ? network.SyncedTicks : server.SeenTicks );
		_count.Text = !server.Live ? "…" : server.Punishments.ToString( "N0" );
		var why = server.WhyNotView();
		_look.SetClass( "hidden", here );
		_look.SetEnabled( why == "", SuperuserLocale.Text( why ) );
		_manage.SetClass( "hidden", here );
		_manage.SetEnabled( why == "", SuperuserLocale.Text( why ) );
		_revoke.SetClass( "hidden", !network.IsNetworkOwner );
		_revoke.SetEnabled( network.Online, SuperuserLocale.Text( "The network can't be reached." ) );
	}
}
