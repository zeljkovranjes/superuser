/// <summary>Only the original dedicated host requests native permissions. A stale file grants nothing.</summary>
public sealed class SuperuserNativePublisher : Component
{
	const string Path = "superuser/private/native.json";
	public List<string> Names { get; set; }
	float _next;
	bool _failed;

	protected override void OnUpdate()
	{
		if ( Names is null || RealTime.Now < _next || !Networking.IsHost || !Networking.IsDedicatedServer ) return;
		_next = RealTime.Now + 3f;
		var host = SuperuserHost.Find( Scene );
		var state = host is null ? null : host.State;
		if ( state is null || !state.IsReady || state.IsMigrated ) return;
		var wanted = new JsonObject();
		foreach ( var player in state.Players() )
		{
			var id = SuperuserHostState.PlayerId( player );
			if ( id is null || state.IsRuntimeOwner( host.Adapter, player ) ) continue;
			var claims = SuperuserNativeGrants.ForPlayer( state.Resolver, id, Names );
			if ( claims.Count > 0 ) wanted[id] = claims;
		}
		var problem = SuperuserRemoteDisk.Put( Path, wanted.ToJsonString() );
		if ( problem is not null && !_failed ) Log.Warning( "Superuser: native permission requests not saved: " + problem );
		_failed = problem is not null;
	}

	protected override void OnDestroy()
	{
		if ( Networking.IsHost && Networking.IsDedicatedServer ) SuperuserRemoteDisk.Put( Path, "{}" );
	}
}
