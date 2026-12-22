/// <summary>One script's effect on one spawn. A replacement body never inherits a lease or a return point.</summary>
public sealed class SBGameHold
{
	public string Module;
	public string Kind;
	public Guid Caller;
	public Guid Owner;
	public Guid BodyId;
	public Player Body;
	public Vector3 Anchor;
	public float Radius;
	public SBGameMovement Movement;
	string _permission;
	float _renewAt;

	public SBGameHold( string module, string kind, Connection caller, Connection owner, Player body )
	{
		Module = module;
		Kind = kind;
		_permission = "admin.players." + kind;
		Caller = caller.Id;
		Owner = owner.Id;
		Body = body;
		BodyId = body.GameObject.Id;
		Anchor = body.WorldPosition;
	}

	public bool Current( SuperuserSandboxAdapter adapter, SuperuserHostState state, Connection target )
	{
		if ( target is null || !Body.IsValid() || Body.GameObject.IsDestroyed || Body.Health < 1f || Body.Network.Owner != target ) return false;
		if ( Kind == "return" ) return true;
		if ( Kind != "god" && !SBGameActions.Movable( Body, target ) ) return false;
		var actor = SuperuserHostState.PlayerId( Connection.Find( Caller ) );
		var subject = SuperuserHostState.PlayerId( target );
		if ( actor is not null && actor == subject ) return SBSelfPolicy.Allows( Kind ) && state.Has( actor, _permission );
		if ( SBGameActions.Protected( adapter, state, target ) ) return false;
		return actor is not null && state.Resolver.Immunity( actor ) > state.Resolver.Immunity( subject )
			&& state.Resolver.MayAct( actor, _permission, subject ).IsAllowed;
	}

	public void Renew( SuperuserSandboxAdapter adapter, Connection player, bool changed )
	{
		if ( Kind == "god" || Kind == "return" ) return;
		if ( Kind != "movement" && Body.WorldPosition.Distance( Anchor ) > MathF.Max( Radius, 2f ) )
		{
			Body.WorldPosition = Anchor;
			Body.Transform.ClearInterpolation();
		}
		if ( !changed && RealTime.Now < _renewAt ) return;
		_renewAt = RealTime.Now + 1f;
		if ( Kind == "movement" ) Movement.Send( adapter, player, BodyId );
		else adapter.SendMotion( player, BodyId, Kind, Anchor, Radius );
	}

	public void Release( SuperuserSandboxAdapter adapter )
	{
		if ( Kind == "god" || Kind == "return" || !SuperuserHost.IsHostMachine() || adapter.GameObject.IsDestroyed ) return;
		var player = Connection.Find( Owner );
		if ( player is null ) return;
		adapter.SendMotion( player, BodyId, Kind == "movement" ? "resetmovement" : "unfreeze", Anchor, 0f );
	}
}
