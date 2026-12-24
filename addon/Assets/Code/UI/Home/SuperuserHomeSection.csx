/// <summary>Overview uses only the menu feed for this staff member. The shader and clock run while visible.</summary>
public sealed class SuperuserHomeSection : SuperuserMenuSection
{
	Sandbox.UI.Panel _body;
	SuperuserHomeAurora _aurora;
	Sandbox.UI.Label _game;
	Sandbox.UI.Label _server;
	Sandbox.UI.Label _map;
	SuperuserButton _mapId;
	SuperuserChip _version;
	SuperuserLiveNumber _players;
	Sandbox.UI.Panel _capacity;
	SuperuserMetricTrend _trend;
	Sandbox.UI.Label _staff;
	Sandbox.UI.Label _uptime;
	SuperuserHomeAttention _attention;
	SuperuserHomeNotice _notice;
	SuperuserHomeActivity _activity;
	SuperuserHomeReports _reports;
	SuperuserHomeUtilities _utilities;
	Sandbox.UI.Panel _scroll;
	int _shownVersion = -1;
	float _tickedAt = -100f;
	bool _focusReports;

	public override string Id() => "home";
	public override string Title() => SuperuserLocale.Text( "Home" );
	public override string Icon() => "home";
	public override int Order() => 0;
	public override float PopWidth() => 760f;
	public override float PopHeight() => 520f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.AddClass( "home" );
		_scroll = body.AddChild<Sandbox.UI.Panel>( "home-scroll superuser-scroll" );
		var banner = _scroll.AddChild<Sandbox.UI.Panel>( "home-banner" );
		_aurora = banner.AddChild( new SuperuserHomeAurora() );
		banner.AddChild<Sandbox.UI.Panel>( "home-scrim" );
		var identity = banner.AddChild<Sandbox.UI.Panel>( "home-identity" );
		var headline = identity.AddChild<Sandbox.UI.Panel>( "home-line" );
		_game = SuperuserText.Clip( headline.AddChild( new Sandbox.UI.Label( "", "home-name" ) ) );
		_server = SuperuserText.Clip( headline.AddChild( new Sandbox.UI.Label( "", "home-server" ) ) );
		var location = identity.AddChild<Sandbox.UI.Panel>( "home-line home-location" );
		SuperuserIcons.Add( location, "globe" );
		_map = SuperuserText.Clip( location.AddChild( new Sandbox.UI.Label( "", "home-map" ) ) );
		System.Action copy = CopyMap;
		_mapId = SuperuserTagPill.Add( location, "", "", copy );
		_mapId.AddClass( "home-map-id" );
		SuperuserIcons.Add( _mapId, "copy" );
		_version = SuperuserStatusBadge.Add( banner, "", "muted" );
		_version.AddClass( "home-version" );

		var metrics = _scroll.AddChild( new SuperuserMetricStrip() );
		_players = new SuperuserLiveNumber( 0f );
		var population = metrics.AddMetric( SuperuserLocale.Text( "Players" ), _players );
		population.AddClass( "home-population" );
		_capacity = population.AddChild<Sandbox.UI.Panel>( "home-meter" ).AddChild<Sandbox.UI.Panel>( "home-fill" );
		_trend = population.AddChild( new SuperuserMetricTrend() );
		_staff = new Sandbox.UI.Label( "" );
		metrics.AddMetric( SuperuserLocale.Text( "Staff online" ), _staff );
		_uptime = new Sandbox.UI.Label( "" );
		metrics.AddMetric( SuperuserLocale.Text( "Uptime" ), _uptime );
		_attention = new SuperuserHomeAttention( _scroll, metrics );
		_notice = _scroll.AddChild( new SuperuserHomeNotice() );

		var columns = _scroll.AddChild<Sandbox.UI.Panel>( "home-columns" );
		var main = columns.AddChild<Sandbox.UI.Panel>( "home-main" );
		_activity = main.AddChild( new SuperuserHomeActivity() );
		_reports = main.AddChild( new SuperuserHomeReports() );
		_reports.Preview();
		_utilities = columns.AddChild( new SuperuserHomeUtilities() );
		_scroll.AddChild( new SBExtensionTabs( "home", null ) );
	}

	public override void Shown()
	{
		_shownVersion = -1;
		_tickedAt = -100f;
	}

	public override void Update()
	{
		if ( _body is null ) return;
		_aurora.Illuminate();
		var data = SuperuserMenuSections.Data( _body );
		var version = data.Version();
		if ( version != _shownVersion )
		{
			_shownVersion = version;
			ShowServer( data );
			_attention.Refresh( data );
			_notice.Refresh( data );
			_activity.Refresh( data );
			_reports.Refresh( data );
			_utilities.Refresh( data );
		}
		if ( _focusReports && _reports.IsVisible && _reports.Box.Rect.Height > 0f )
		{
			_scroll.ScrollOffset = new Vector2( 0f, _scroll.ScrollOffset.y + _reports.Box.Rect.Top - _scroll.Box.Rect.Top );
			_focusReports = false;
		}
		if ( RealTime.Now - _tickedAt < 1f ) return;
		_tickedAt = RealTime.Now;
		var server = data.Server();
		_uptime.Text = SuperuserMenuTime.Since( server.StartedTicks );
		if ( server.StartedTicks > 0 ) _trend.Sample( server.Players, server.StartedTicks );
		_reports.TickTimes();
	}

	void ShowServer( SuperuserMenuData data )
	{
		var server = data.Server();
		var name = server.Name != "" ? server.Name : SuperuserLocale.Text( server.Dedicated ? "Dedicated server" : "Listen server" );
		var game = TitleOf( data.Remote is null ? Game.Ident : server.Gamemode );
		_game.Text = game == "" ? name : game;
		_server.Text = name;
		_server.SetClass( "hidden", name == _game.Text );
		var id = data.Remote is null ? MapId( server.Map ) : server.Map;
		if ( id != _mapId.Text || _map.Text == "" )
		{
			_map.Text = id == "" ? SuperuserLocale.Text( "Unknown" ) : TitleOf( id );
			_mapId.Text = id;
			_mapId.Tooltip = SuperuserLocale.Text( "Copy map ID" ) + ": " + id;
			_mapId.SetClass( "hidden", id == "" );
		}
		_version.Set( "Superuser " + (server.Version != "" ? server.Version : SuperuserLocale.Text( "Unknown" )), "muted" );
		_players.Suffix = server.MaxPlayers > 0 ? " / " + server.MaxPlayers : "";
		_players.GlideTo( server.Players );
		_capacity.Parent.SetClass( "hidden", server.MaxPlayers <= 0 );
		if ( server.MaxPlayers > 0 ) _capacity.Style.Width = Sandbox.UI.Length.Percent( Math.Clamp( 100f * server.Players / server.MaxPlayers, 0f, 100f ) );
		var players = data.Players();
		var names = "";
		var count = 0;
		for ( int i = 0; i < players.Count && i < SuperuserArgumentParser.MaximumOnlinePlayers; i++ )
		{
			if ( !players[i].IsStaff ) continue;
			count++;
			if ( count <= 3 ) names += (names == "" ? "" : ", ") + players[i].Name;
		}
		_staff.Text = count.ToString();
		_staff.Parent.Tooltip = count > 3 ? SuperuserLocale.Format( "{0} and {1} more", names, (count - 3).ToString(), null ) : names;
	}

	static string TitleOf( string id )
	{
		if ( string.IsNullOrEmpty( id ) ) return "";
		var title = Package.GetCachedTitle( id );
		if ( !string.IsNullOrEmpty( title ) && title != id ) return title;
		if ( ulong.TryParse( id, out var number ) ) return SuperuserLocale.Text( "Workshop map" );
		var source = id.EndsWith( ".scene" ) ? id.Substring( 0, id.Length - ".scene".Length ) : id;
		source = source.Substring( source.LastIndexOf( '/' ) + 1 );
		var name = source.Substring( source.LastIndexOf( '.' ) + 1 ).Replace( '_', ' ' ).Replace( '-', ' ' );
		return name == "" ? id : name.Substring( 0, 1 ).ToUpperInvariant() + name.Substring( 1 );
	}

	static string MapId( string map )
	{
		if ( !string.IsNullOrEmpty( map ) ) return map;
		var scene = Game.ActiveScene;
		if ( scene is null ) return "";
		foreach ( var instance in scene.GetAllComponents<MapInstance>() )
		{
			if ( string.IsNullOrEmpty( instance.MapName ) ) continue;
			if ( instance.UseMapFromLaunch ) return instance.MapName;
			if ( string.IsNullOrEmpty( map ) ) map = instance.MapName;
		}
		return string.IsNullOrEmpty( map ) ? scene.Name : map;
	}

	void CopyMap()
	{
		if ( _mapId.Text == "" ) return;
		SuperuserPlayerMenu.Copy( _mapId, SuperuserLocale.Text( "Copy map ID" ), _mapId.Text );
	}

	public override void Open( string key )
	{
		if ( key == "reports" && _reports is not null )
		{
			_reports.FocusQueue();
			_focusReports = true;
		}
		_shownVersion = -1;
	}
}
