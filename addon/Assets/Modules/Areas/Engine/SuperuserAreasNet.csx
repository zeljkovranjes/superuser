/// <summary>
/// The Areas module on the network: an object the host spawns while the module runs. The host keeps the areas and
/// shows their enter messages (<see cref="Areas"/>); a staff member drawing an area gets their draft through
/// <see cref="AreaView"/> (only them) and sends their builder keys with <see cref="AreaAction"/>.
/// </summary>
public sealed class SuperuserAreasNet : Component
{
	public SuperuserAreas Areas { get; private set; } = new SuperuserAreas();
	public SuperuserAreasEditor Editor { get; private set; } = new SuperuserAreasEditor();

	protected override void OnUpdate()
	{
		if ( GameObject.IsDestroyed || !SuperuserHost.IsHostMachine() ) return;
		if ( Networking.IsActive && !GameObject.Network.Active ) GameObject.NetworkSpawn( true, null );
		// Cheap while there are no areas: a map check every two seconds
		if ( Areas.Idle() || !Superuser.IsReady() ) return;
		Areas.Tick( Scene );
	}

	protected override void OnPreRender()
	{
		Editor.Draw( Scene );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void AreaView( string json )
	{
		if ( Rpc.Caller is not null && !Rpc.Caller.IsHost ) return;
		Editor.Show( json );
	}

	[Rpc.Host]
	public void AreaAction( string action, Vector3 point )
	{
		if ( !SuperuserHost.IsHostMachine() || !Superuser.IsReady() ) return;
		Areas.InputAction( Rpc.Caller ?? Connection.Local, action, point );
	}

	protected override void OnDestroy()
	{
		Editor.Show( "" );
	}

	public void Leave( Connection player )
	{
		Areas.Left( player );
	}

	public void Halt()
	{
		Areas.Halt();
	}

	public static SuperuserAreasNet Find( Scene scene )
	{
		if ( scene is null ) return null;
		foreach ( var net in scene.GetAllComponents<SuperuserAreasNet>() )
			if ( !net.GameObject.IsDestroyed ) return net;
		return null;
	}

	/// <summary>The host, in the module's Start: makes the object (once), unowned so it outlives a host change.</summary>
	public static void Ensure( Scene scene )
	{
		var existing = Find( scene );
		if ( existing is not null && existing.GameObject.NetworkMode != NetworkMode.Never ) return;
		// Made by an older version (host only): the builder needs an object every machine has
		if ( existing is not null ) existing.GameObject.Destroy();
		var holder = scene.CreateObject( true );
		holder.Name = "Superuser areas";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved;
		// Superuser's own: Sandbox's map cleanup leaves it
		Superuser.Own( holder );
		holder.Components.Create<SuperuserAreasNet>();
		if ( Networking.IsActive ) holder.NetworkSpawn( true, null );
	}
}
