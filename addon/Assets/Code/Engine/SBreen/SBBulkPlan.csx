/// <summary>One command invocation. Keep immutable dispatcher tokens, not the VM or a live roster index.</summary>
public sealed class SBBulkPlan
{
	public readonly SBInstance Script;
	public readonly SBHandler Handler;
	public readonly Connection Caller;
	public readonly string Actor;
	public readonly List<SBBulkTarget> Targets = new List<SBBulkTarget>();
	public string Code;
	public double Expires;
	public string Problem = "";
	public int Skipped;

	public SBBulkPlan( SBInstance script, SBHandler handler, Connection caller, string actor )
	{
		Script = script;
		Handler = handler;
		Caller = caller;
		Actor = actor;
	}

	public bool Authorized()
	{
		var state = Script.State;
		return state.IsReady && state.FindPlayer( Actor ) == Caller && SuperuserHostState.PlayerId( Caller ) == Actor
			&& Script.Enabled( Handler.Gate ) && state.Modules.Scripts.Active.Contains( Script ) && Handler.Immunity
			&& !Script.Program.Capabilities.Contains( "bans.create" ) && state.Has( Actor, SuperuserPermissions.ScriptBulk ) && state.Has( Actor, Handler.Perm );
	}

	public bool Eligible( SBBulkTarget item )
	{
		var state = Script.State;
		var id = item.Id;
		if ( id == Actor || state.FindPlayer( id ) != item.Client || !SBDataApi.Visible( state, Actor, item.Client, id )
			|| state.Resolver.Immunity( Actor ) <= state.Resolver.TargetImmunity( id )
			|| !state.Resolver.MayAct( Actor, Handler.Perm, id ).IsAllowed || !state.Resolver.MayAct( Actor, SuperuserPermissions.ScriptBulk, id ).IsAllowed ) return false;
		var verb = item.Tokens[0];
		if ( verb == "ban" ) return false;
		// A one-point warning can itself cause a policy ban. Never cross that threshold in a batch.
		if ( verb == "warn" )
		{
			var policy = state.Data.Punishment.Warnings;
			var points = policy.ActivePoints( state.Data.Ledger, id, SuperuserHostState.Now() );
			var next = policy.Crossed( points, points + 1 );
			if ( next is not null && next.Punishment.Kind == SuperuserModerationKind.Ban ) return false;
		}
		var permission = item.Owner == SuperuserDispatcher.SuperuserOwner ? state.Dispatcher.Find( verb )?.Permission : SuperuserCommandRunner.WorldPermission( verb );
		return permission is not null && state.Resolver.MayAct( Actor, permission, id ).IsAllowed;
	}

	public void Add( string owner, string id, List<string> tokens )
	{
		if ( Problem != "" || id == Actor ) return;
		foreach ( var entry in Targets ) if ( entry.Id == id ) return;
		var item = new SBBulkTarget { Id = id, Client = Script.State.FindPlayer( id ), Owner = owner, Tokens = tokens };
		if ( !Eligible( item ) ) { Skipped++; return; }
		if ( Targets.Count == SBBulkPolicy.MaximumTargets ) { Problem = "Select at most 32 players per batch. Nothing was queued."; return; }
		Targets.Add( item );
	}

	public bool SameActions( SBBulkPlan other )
	{
		if ( Script != other.Script || Handler != other.Handler || Caller != other.Caller || Actor != other.Actor || Targets.Count != other.Targets.Count ) return false;
		for ( int i = 0; i < Targets.Count; i++ )
		{
			var a = Targets[i];
			var b = other.Targets[i];
			if ( a.Client != b.Client || a.Id != b.Id || a.Owner != b.Owner || a.Tokens.Count != b.Tokens.Count ) return false;
			for ( int j = 0; j < a.Tokens.Count; j++ ) if ( a.Tokens[j] != b.Tokens[j] ) return false;
		}
		return true;
	}
}
