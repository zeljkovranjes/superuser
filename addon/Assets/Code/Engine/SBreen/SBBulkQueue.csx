/// <summary>Review codes are caller-only, short-lived and never passed to the module. One serial queue
/// per host preserves Sandbox movement and cleanup cooldowns and bounds work per tick.</summary>
public sealed class SBBulkQueue
{
	readonly List<SBBulkPlan> _reviews = new List<SBBulkPlan>();
	SBBulkPlan _current;
	int _index;
	int _completed;
	double _next;
	string _failure;

	public void Submit( SBBulkPlan plan, string code )
	{
		var now = RealTime.NowDouble;
		SBBulkPlan previous = null;
		for ( int i = _reviews.Count - 1; i >= 0; i-- )
		{
			if ( _reviews[i].Caller != plan.Caller ) continue;
			previous = _reviews[i];
			_reviews.RemoveAt( i );
			break;
		}
		if ( plan.Problem != "" ) { Superuser.Refuse( "invalid", plan.Problem ); return; }
		if ( plan.Targets.Count == 0 ) { Superuser.Refuse( "denied", "No eligible players. Check the selection, permission and immunity." ); return; }
		if ( _current is not null ) { Superuser.Refuse( "conflict", "A bulk command is still running." ); return; }
		var label = plan.Handler.BulkAction + " × " + plan.Targets.Count;
		var state = plan.Script.State;
		if ( code == "" && state.Settings.Registry.ValueFor( SuperuserCoreSettings.InstantBulk, state.Resolver.SettingRanks( plan.Actor ) ) != "true" )
		{
			if ( _reviews.Count >= 8 ) { Superuser.Refuse( "conflict", "Too many pending bulk previews. Try again in 30 seconds." ); return; }
			plan.Code = Guid.NewGuid().ToString().Substring( 0, 8 );
			plan.Expires = now + SBBulkPolicy.Lifetime;
			_reviews.Add( plan );
			state.Invocation.Listing = new JsonObject { ["bulkCode"] = JsonValue.Create( plan.Code ) };
			Superuser.Reply( "Preview: " + label + " (" + plan.Skipped + " ineligible)" );
			foreach ( var target in plan.Targets )
			{
				var details = "";
				foreach ( var token in target.Tokens ) if ( token != target.Id ) details += " " + SBChatText.Clean( token, 90 );
				Superuser.Reply( SBChatText.Clean( target.Client.DisplayName, 40 ) + " (" + target.Id + "):" + details );
			}
			// Chat shows the newest lines. Keep the code out of the scrolling target list.
			Superuser.Reply( SBBulkPolicy.Prompt( plan.Code ) );
			return;
		}
		// An explicit confirmation always refers to a specific preview, even if the owner changed the setting.
		if ( code != "" && (previous is null || previous.Expires <= now || previous.Code != code || !previous.SameActions( plan )) )
		{
			Superuser.Refuse( "denied", "Expired, incorrect or changed bulk preview. Run without a code to review it again." );
			return;
		}
		_current = plan;
		_index = 0;
		_completed = 0;
		_failure = "";
		Superuser.Reply( "Queued " + label + ". Each target will be checked again." );
	}

	public void Tick( SuperuserHostState state, SuperuserHost host )
	{
		var now = RealTime.NowDouble;
		for ( int i = _reviews.Count - 1; i >= 0; i-- ) if ( _reviews[i].Expires <= now ) _reviews.RemoveAt( i );
		var plan = _current;
		if ( plan is null || now < _next ) return;
		if ( !plan.Authorized() )
		{
			_failure = "Caller, permission or module changed.";
		}
		else
		{
			var item = plan.Targets[_index++];
			_next = now + (plan.Handler.BulkAction.StartsWith( "props." ) ? 1.1 : 0.2);
			if ( !plan.Eligible( item ) ) _failure = "Player left or became protected.";
			else
			{
				var result = SuperuserCommandRunner.ScriptAction( state, plan.Caller, plan.Script.Program.Id, item.Owner, item.Id, item.Tokens );
				if ( result.Outcome == "success" ) _completed++;
				else _failure = result.Message;
			}
			if ( _index < plan.Targets.Count ) return;
		}
		_current = null;
		if ( state.FindPlayer( plan.Actor ) == plan.Caller )
			state.Notify( host, plan.Caller, plan.Handler.BulkAction + ": " + _completed + "/" + plan.Targets.Count + " applied. " + SBChatText.Clean( _failure, 160 ) );
	}
}
