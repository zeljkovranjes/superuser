/// <summary>One verified package change. Only the owning host's update may advance from lookup to countdown to load.</summary>
public sealed class SBGameMap
{
	public string Module;
	Guid _caller;
	int _seconds;
	public string Ident { get; private set; }
	public bool Loading => _load is not null;
	public int Remaining => _deadline > RealTime.Now && !Loading ? (int)MathF.Ceiling( _deadline - RealTime.Now ) : 0;
	Task _lookup;
	bool _verified;
	float _timeout;
	float _deadline;
	Task _load;
	CancellationTokenSource _cancel;
	bool _loaded;

	// Without a script: who asked, by Steam ID or the console. They may be on another server
	string _staff = "";
	public string Problem { get; private set; } = "";
	public bool IsStaff => _staff != "";

	public static SBGameMap ForStaff( string actor, string ident, int seconds )
	{
		var map = new SBGameMap( "superuser", default, ident, seconds );
		map._staff = actor;
		return map;
	}

	public SBGameMap( string module, Guid caller, string ident, int seconds )
	{
		Module = module;
		_caller = caller;
		Ident = ident;
		_seconds = seconds;
		_timeout = RealTime.Now + 20f;
		_lookup = Check();
	}

	async Task Check()
	{
		var package = await Package.FetchAsync( Ident, true );
		_verified = package is not null && package.IsRemote && package.FullIdent == Ident && package.TypeName == "map";
	}

	async Task Load()
	{
		// The string overload expects a scene path, not org.map. Never modify the cached scene resource.
		var source = SceneFile.Load( "scenes/sandbox.scene" );
		if ( source is null || source.IsError ) return;
		var scene = new SceneFile();
		scene.CopyFrom( source );
		if ( !SBGameMapTarget.Configure( scene.GameObjects, Ident ) ) return;
		_loaded = await Game.ChangeSceneAsync( scene, _cancel.Token );
	}

	public bool Step( SuperuserHost host )
	{
		if ( _load is not null )
		{
			if ( !_load.IsCompleted ) return false;
			_cancel.Dispose();
			return (_load.IsCompletedSuccessfully && _loaded) || Failed( host, "Sandbox could not load the map." );
		}
		if ( host.Scene.IsLoading ) return Failed( host, "Another scene is loading." );
		var caller = Connection.Find( _caller );
		if ( caller is null && !IsStaff ) return Failed( host, "The requesting player left." );
		if ( _deadline == 0f )
		{
			if ( RealTime.Now >= _timeout ) return Failed( host, "The package lookup timed out." );
			if ( !_lookup.IsCompleted ) return false;
			if ( !_lookup.IsCompletedSuccessfully || !_verified ) return Failed( host, "No matching published map was found." );
		}
		else if ( RealTime.Now < _deadline ) return false;

		// A script may still be running after its caller loses access.
		var actor = IsStaff ? _staff : SuperuserHostState.PlayerId( caller );
		if ( actor is null || !host.State.Has( actor, SuperuserPermissions.ScriptMap ) ) return Failed( host, "Map permission revoked." );
		if ( _deadline == 0f )
		{
			_deadline = RealTime.Now + _seconds;
			host.Notice( $"Changing map to {Ident} in {_seconds} seconds." );
		}
		else
		{
			_cancel = new CancellationTokenSource();
			_load = Load();
		}
		return false;
	}

	public void Cancel( SuperuserSandboxAdapter adapter, string reason )
	{
		// A scene change also tears down the old host. Don't cancel a successful transition from its own teardown.
		if ( adapter.GameObject.IsDestroyed || adapter.Scene.IsDestroyed ) return;
		if ( _cancel is not null )
		{
			_cancel.Cancel();
			_cancel.Dispose();
		}
		var host = SuperuserHost.Find( adapter.Scene );
		if ( host is not null && SuperuserHost.IsHostMachine() ) Failed( host, reason );
	}

	bool Failed( SuperuserHost host, string reason )
	{
		var text = $"Map change to {Ident} cancelled. " + reason;
		Problem = reason;
		Log.Warning( IsStaff ? "Superuser: " + text : "[sBreen: " + Module + "] " + text );
		if ( _deadline > 0f ) host.Notice( text );
		else host.SendNotice( Connection.Find( _caller ), text );
		return true;
	}
}
