/// <summary>One host map change. Only the active server's update can start a load, never a late package lookup.</summary>
public sealed class SuperuserPlayerCommandsMap
{
	const float CheckSeconds = 20f;
	string _map;
	Connection _caller;
	SuperuserPlayerCommandsTask _scheduled;
	float _started;
	Task _check;
	bool _verified;
	Task _load;
	bool _loaded;

	public bool Loading => _load is not null;

	public SuperuserPlayerCommandsMap( string map, bool restart, Connection caller, SuperuserPlayerCommandsTask scheduled )
	{
		_map = map;
		_caller = caller;
		_scheduled = scheduled;
		_started = RealTime.Now;
		if ( !restart ) _check = Check();
	}

	/// <summary>A previously saved request, or an immediate host request from another module.</summary>
	public static void LoadNow( SuperuserPlayerCommandsServer server, string map )
	{
		if ( server is null || !SuperuserHost.IsHostMachine() ) return;
		var problem = server.RequestMap( map, string.IsNullOrWhiteSpace( map ), null, null );
		if ( problem is not null ) Log.Warning( "Superuser player commands: " + problem );
	}

	async Task Check()
	{
		var package = await Package.FetchAsync( _map, true );
		_verified = package is not null && package.TypeName == "map";
	}

	async Task Load( SceneFile scene )
	{
		_loaded = await Game.ChangeSceneAsync( scene );
	}

	/// <summary>True when finished. Save the return list only after validation and undo it if the load fails.</summary>
	public bool Step( SuperuserPlayerCommandsServer server )
	{
		if ( !SuperuserHost.IsHostMachine() || !Superuser.IsReady() ) return true;
		if ( _load is not null )
		{
			if ( !_load.IsCompleted ) return false;
			if ( _loaded ) return true;
			var unsaved = server.Reload.Drop();
			if ( unsaved is not null ) Log.Warning( "Superuser player commands: couldn't restore the previous return list: " + unsaved );
			return Failed( "Sandbox couldn't load the map." );
		}

		if ( _check is not null && !_check.IsCompleted )
		{
			if ( RealTime.Now - _started > CheckSeconds ) return Failed( "sbox.game didn't answer in time." );
			return false;
		}
		if ( _check is not null && !_verified ) return Failed( "The package couldn't be verified as a map on sbox.game." );
		if ( _caller is not null && (!Connection.All.Contains( _caller ) || !Superuser.Has( _caller, SuperuserMapsModule.ChangePermission )) )
			return Failed( "The admin left or lost permission to change maps." );
		if ( _scheduled is not null && !SuperuserPlayerCommandsServer.MayStillRun( _scheduled ) ) return Failed( "The scheduler lost permission to change maps." );

		try
		{
			SceneFile scene;
			if ( SuperuserPlayerCommandsMapTarget.MapScene( _map ) )
			{
				// Scene-backed Workshop maps have no MapInstance. Only reload the host's actual source.
				scene = Game.ActiveScene.Source as SceneFile;
				if ( scene is null || scene.IsError || SuperuserPlayerCommandsMapTarget.Current( scene.ResourcePath ) != _map )
					return Failed( "The active map scene changed." );
			}
			else
			{
				// The string overload takes a scene path, not an org.ident. Patch a private copy of Sandbox's loader.
				var source = SceneFile.Load( "scenes/sandbox.scene" );
				if ( source is null || source.IsError ) return Failed( "The Sandbox scene is unavailable." );
				scene = new SceneFile();
				scene.CopyFrom( source );
				if ( !SuperuserPlayerCommandsMapTarget.SetMap( scene.GameObjects, _map ) ) return Failed( "No Sandbox map loader was found." );
			}
			var unsaved = server.Reload.Leaving( SuperuserUtc.Seconds( DateTime.UtcNow ) );
			if ( unsaved is not null ) return Failed( "Returning players couldn't be saved: " + unsaved );
			_load = Load( scene );
			return false;
		}
		catch ( Exception e )
		{
			return Failed( e.Message );
		}
	}

	bool Failed( string reason )
	{
		var message = $"Map change to {_map} cancelled: {reason}";
		Log.Warning( "Superuser player commands: " + message );
		if ( _caller is not null && Connection.All.Contains( _caller ) ) Superuser.Notify( _caller, message );
		return true;
	}
}
