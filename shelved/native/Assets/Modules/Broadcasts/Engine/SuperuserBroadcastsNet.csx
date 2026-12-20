/// <summary>Rotates saved advert lines on the host.</summary>
public sealed class SuperuserBroadcastsNet : Component
{
	List<string> _lines = new List<string>();
	int _next;
	float _at;
	bool _loaded;
	SuperuserPlayerCommandsBanner _banner;

	/// <summary>The saved lines, one per row, for the Broadcasts page.</summary>
	[Sync( SyncFlags.FromHost )] public string Body { get; set; } = "";

	protected override void OnUpdate()
	{
		if ( !SuperuserHost.IsHostMachine() || !Superuser.IsReady() ) return;
		if ( !_loaded ) Load();
		if ( _lines.Count == 0 || RealTime.Now < _at ) return;
		_at = RealTime.Now + (float)Superuser.SettingNumber( "broadcasts.interval" );
		var template = _lines[_next % _lines.Count];
		_next = (_next + 1) % _lines.Count;
		var map = SuperuserPlayerCommandsServer.MapTitle();
		var host = Networking.ServerName ?? "";
		foreach ( var player in Connection.All )
			Superuser.Notify( player, SuperuserBroadcastsText.Fill( template, player.DisplayName, map, host ) );
		var seconds = (int)Superuser.SettingNumber( "broadcasts.center" );
		if ( seconds > 0 ) ShowBanner( template, map, host, seconds );
	}

	[Rpc.Host]
	public void AskSave( string json )
	{
		var caller = Rpc.Caller ?? Connection.Local;
		if ( caller is null || !Superuser.Has( caller, SuperuserBroadcastsModule.Manage ) ) return;
		if ( (json ?? "").Length > 8000 ) return;
		try
		{
			var root = SuperuserJson.Parse( json );
			var lines = SuperuserJson.Texts( root, "lines", 32, 240, "broadcasts" );
			var problem = Superuser.ModuleWrite( SuperuserBroadcastsModule.File, json );
			if ( problem is not null ) Log.Warning( "Broadcasts: " + problem );
			else Apply( lines );
		}
		catch ( Exception e )
		{
			Log.Warning( "Broadcasts: save refused: " + e.Message );
		}
	}

	void Apply( List<string> lines )
	{
		_lines.Clear();
		foreach ( var line in lines )
			if ( line != "" ) _lines.Add( line );
		Body = string.Join( "\n", _lines );
		_loaded = true;
	}

	void Load()
	{
		// A missing or empty rotation is a valid idle state, not a reason to read every frame.
		_loaded = true;
		try
		{
			var text = Superuser.ModuleRead( SuperuserBroadcastsModule.File );
			if ( text is null ) return;
			var root = SuperuserJson.Parse( text );
			Apply( SuperuserJson.Texts( root, "lines", 32, 240, "broadcasts" ) );
		}
		catch ( Exception e )
		{
			Log.Warning( "Broadcasts: couldn't read lines: " + e.Message );
		}
	}

	// Chat has already been delivered. Show only the local banner, with this player's name.
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ShowBanner( string template, string map, string hostname, int seconds )
	{
		if ( Rpc.Caller is not null && !Rpc.Caller.IsHost ) return;
		var local = Connection.Local;
		if ( local is null || local.IsDedicatedServer || seconds < 1 || seconds > 30 ) return;
		if ( _banner is null || !_banner.IsValid() ) _banner = SuperuserPlayerCommandsBanner.Create( Scene );
		_banner.Show( SuperuserBroadcastsText.Fill( template, local.DisplayName, map, hostname ), seconds );
	}

	protected override void OnDestroy()
	{
		if ( _banner is not null && _banner.IsValid() ) _banner.GameObject.Destroy();
	}

	public void Halt() => _lines.Clear();

	public static SuperuserBroadcastsNet Find( Scene scene )
	{
		if ( scene is null ) return null;
		foreach ( var net in scene.GetAllComponents<SuperuserBroadcastsNet>() )
			if ( !net.GameObject.IsDestroyed ) return net;
		return null;
	}

	public static void Ensure( Scene scene )
	{
		if ( Find( scene ) is not null ) return;
		var holder = scene.CreateObject( true );
		holder.Name = "Superuser broadcasts";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved;
		Superuser.Own( holder );
		holder.Components.Create<SuperuserBroadcastsNet>();
		if ( Networking.IsActive ) holder.NetworkSpawn( true, null );
	}
}
