/// <summary>
/// Sandbox: spawns Superuser's networked object, with <see cref="SuperuserHost"/> and the Sandbox adapter, on the host
/// when the first player arrives (the listen host's own join, or the first to connect to a dedicated server) and again
/// after a save load replaces the scene while players stay connected.
/// </summary>
public sealed class SuperuserSandboxBoot : GameObjectSystem, Global.IConnectionEvents, Global.ISaveEvents, Component.ISceneStage
{
	SuperuserHostState _migrated;
	bool _wasClient;

	public SuperuserSandboxBoot( Scene scene ) : base( scene )
	{
	}

	public void Start()
	{
		if ( Game.IsPlaying ) Spawn();
	}

	public void End()
	{
	}

	public void OnConnecting( ConnectingEvent e ) => Spawn();

	public void OnPlayerJoined( PlayerData playerData ) => Spawn();

	public void BeforeSave( string filename )
	{
	}

	public void AfterSave( string filename )
	{
	}

	public void BeforeLoad( string filename )
	{
		_migrated = null;
		var host = SuperuserHost.Find( Scene );
		if ( host is null || host.State is null || !host.State.IsMigrated ) return;
		host.State.Flush();
		_migrated = host.State;
	}

	public void AfterLoad( string filename )
	{
		Spawn();
		_migrated = null;
	}

	void Spawn()
	{
		_wasClient = SBMenuGuard.Inherited( Networking.IsActive, Networking.IsHost, _wasClient );
		if ( !Networking.IsActive ) _migrated = null;
		if ( !SBMenuGuard.CanHost( Networking.IsActive, Networking.IsHost ) || !Scene.WantsSystemScene || SuperuserHost.IsEditing( Scene ) || SuperuserHost.Find( Scene ) is not null ) return;
		var migrated = _migrated;
		_migrated = null;
		var holder = Scene.CreateObject( true );
		holder.Name = "Superuser";
		// Hidden: Sandbox's whole-map cleanup skips hidden objects, so the cleanup leaves Superuser running
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.Hidden;
		var host = holder.Components.Create<SuperuserHost>();
		if ( _wasClient || migrated is not null ) host.ResumeMigrated( migrated );
		holder.Components.Create<SuperuserSandboxAdapter>();
		if ( Networking.IsActive ) holder.NetworkSpawn( true, null );
	}
}
