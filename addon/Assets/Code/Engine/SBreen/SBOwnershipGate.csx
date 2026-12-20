/// <summary>Script permissions may narrow, but never replace, the caller's native ownership authority.</summary>
public static class SBOwnershipGate
{
	public static void Authorize( SBInstance instance, string name, List<SBValue> args, List<SBValue> explicitArgs )
	{
		var invocation = instance.State.Invocation;
		if ( !instance.IsCommand || instance.Caller is null || invocation is null || invocation.Caller != instance.Caller )
			throw new Exception( "Ownership operations require the original command caller." );
		if ( !Has( instance.Caller, SBPropContract.Permission( name ) ) )
			invocation.Refuse( "denied", "Prop protection permission required." );
		else if ( !SBPropContract.Explicit( name, args, explicitArgs ) )
			invocation.Refuse( "invalid", "Use the exact arguments supplied by the caller." );
	}

	// Without registered ownership permissions the resolver denies even owners. Only the actual
	// owner rank can exercise these operations in that case; this never grants an access bypass.
	public static bool Has( Connection caller, string permission )
	{
		if ( permission != SBPropContract.Owner && permission != SBPropContract.Clean && permission != SBPropContract.Buddies ) return false;
		if ( Superuser.Has( caller, permission ) ) return true;
		var id = SuperuserHostState.PlayerId( caller );
		if ( id is null ) return false;
		var state = SuperuserHost.Find( Game.ActiveScene ).State;
		return UnregisteredOwner( state, id, permission );
	}

	public static bool MayClean( Connection caller, string target )
	{
		var id = SuperuserHostState.PlayerId( caller );
		if ( id is null ) return false;
		var state = SuperuserHost.Find( Game.ActiveScene ).State;
		if ( state.Resolver is null ) return false;
		if ( state.Resolver.MayAct( id, SBPropContract.Clean, target ).IsAllowed ) return true;
		return UnregisteredOwner( state, id, SBPropContract.Clean ) && state.Resolver.ExplainImmunity( id, target ).IsAllowed;
	}

	static bool UnregisteredOwner( SuperuserHostState state, string id, string permission ) =>
		state.Resolver is not null && state.Resolver.RankGroup( id ) == SuperuserGroup.OwnerId && !state.IsPermission( permission );
}
