/// <summary>A game which already starts Superuser wins. Otherwise give the first connection and
/// game initialization time to settle, then start the normal host, without granting any owner role.</summary>
public sealed class SuperuserGameBoot : GameObjectSystem, Component.ISceneStage
{
	SuperuserHost _host;
	SuperuserHostState _migrated;
	double _next;
	bool _waiting;
	bool _wasClient;

	public SuperuserGameBoot( Scene scene ) : base( scene ) { }

	public void Start()
	{
		// A takeover can precede replication of the host object, particularly during scene loading.
		_wasClient = SBMenuGuard.Inherited( Networking.IsActive, Networking.IsHost, _wasClient );
		if ( !Networking.IsActive ) _migrated = null;
		if ( !SBMenuGuard.CanHost( Networking.IsActive, Networking.IsHost ) || Scene.IsEditor || !Game.IsPlaying || !Scene.WantsSystemScene || Game.ActiveScene != Scene || Scene.IsLoading ) return;
		if ( _host.IsValid() && !_host.GameObject.IsDestroyed )
		{
			if ( _host.State is not null && _host.State.IsMigrated ) _migrated = _host.State;
			_host.State?.Performance.BeginFrame();
			return;
		}
		if ( RealTime.NowDouble < _next ) return;
		_next = RealTime.NowDouble + 1.0;
		_host = SuperuserHost.Find( Scene );
		if ( _host is not null ) { _waiting = false; return; }
		var joined = false;
		foreach ( var player in Connection.All )
		{
			if ( player.IsDedicatedServer || !player.IsActive && !player.IsHost ) continue;
			joined = true;
			break;
		}
		if ( !joined || !_waiting ) { _waiting = joined; return; }
		_waiting = false;
		var holder = Scene.CreateObject( true );
		holder.Name = "Superuser";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.Hidden;
		_host = holder.Components.Create<SuperuserHost>();
		if ( _wasClient || _migrated is not null ) _host.ResumeMigrated( _migrated );
		if ( Networking.IsActive ) holder.NetworkSpawn( true, null );
	}

	public void End()
	{
		if ( _host.IsValid() ) _host.State?.Performance.EndFrame( _host );
	}
}
