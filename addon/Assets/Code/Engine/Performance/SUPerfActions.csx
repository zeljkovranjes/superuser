public static class SUPerfActions
{
	public static void Run( SuperuserHost host, Connection caller, string actor, SUPerfLease lease, string verb, string token, string action )
	{
		var state = host.State;
		var now = RealTime.NowDouble;
		var permission = SUPerfPolicy.Permission( verb );
		var allowed = lease is not null && lease.Viewer == caller && lease.Actor == actor && lease.Until > now && now - lease.LastAction >= 0.25 && permission != "" && state.Has( actor, permission );
		var target = allowed && lease.Targets.ContainsKey( token ) ? lease.Targets[token] : null;
		var emergency = permission == SuperuserPermissions.PerformanceEmergency;
		if ( allowed && emergency && action != "" )
		{
			target = action == lease.Confirm && lease.ConfirmUntil > now && lease.ConfirmVerb == verb ? lease.ConfirmTarget : null;
			lease.Confirm = null;
			lease.ConfirmTarget = null;
		}
		if ( target is null || state.IsMigrated || host.Scene.IsLoading || !Current( host, actor, target, permission ) )
		{
			state.AuditRefusal( SUPerfPolicy.Refusal( actor, verb ), actor, caller.DisplayName, "performance", SBChatText.Clean( verb, 24 ), null, "Permission denied or the selection expired." );
			state.Notify( host, caller, "Performance: permission denied or the selection expired." );
			return;
		}
		lease.LastAction = now;
		if ( emergency && action == "" && target.Kind == "global" )
		{
			lease.Confirm = Guid.NewGuid().ToString();
			lease.ConfirmTarget = target;
			lease.ConfirmVerb = verb;
			lease.ConfirmUntil = now + 15;
			var prompt = new JsonObject();
			prompt["confirm"] = JsonValue.Create( lease.Confirm );
			prompt["verb"] = JsonValue.Create( verb );
			host.SendProfile( caller, prompt.ToJsonString() );
			return;
		}
		var targets = new List<string>();
		if ( target.Kind == "player" ) targets.Add( target.Key );
		var id = Guid.NewGuid().ToString();
		var label = verb + " " + target.Key;
		state.Journal.Begin( state.Audit( id, SuperuserAuditStage.Intent, actor, caller.DisplayName, "performance", label, targets, "", "" ) );
		var result = Execute( host, lease, verb, target, action );
		state.Journal.End( state.Store, state.Audit( id, SuperuserAuditStage.Outcome, actor, caller.DisplayName, "performance", label, targets, result.Outcome, result.Message ) );
		state.Activity.Write( state, "performance", caller, label + " · " + result.Message, target.Player, "" );
		state.Notify( host, caller, "Performance: " + result.Message );
	}

	static bool Current( SuperuserHost host, string actor, SUPerfTarget target, string permission )
	{
		var state = host.State;
		if ( target.Kind == "player" ) return state.FindPlayer( target.Key ) == target.Player && !state.Vanish.IsVanished( target.Key ) && state.Resolver.MayAct( actor, permission, target.Key ).IsAllowed;
		if ( target.Kind == "module" )
		{
			var scripts = state.Modules.Scripts;
			if ( !scripts.Projects.ContainsKey( target.Key ) || scripts.Projects[target.Key] != target.Project ) return false;
			foreach ( var script in scripts.Active ) if ( script.Program.Id == target.Key ) return target.Module == script;
			return target.Module is null;
		}
		if ( target.Kind != "cluster" ) return true;
		var key = SUPerfGrid.Key( target.Position );
		var seen = 0;
		var cell = new SUPerfCell();
		PhysicsBody previous = null;
		foreach ( var body in host.Scene.PhysicsWorld.Bodies )
		{
			if ( ++seen > SUPerfSurvey.ScanLimit ) break;
			if ( !body.IsValid() || !body.Enabled || !body.MotionEnabled || body.Sleeping || SUPerfGrid.Key( body.Position ) != key ) continue;
			cell.Include( body.Position, body.Velocity.Length, null );
			if ( cell.Hot || previous is not null && SUPerfSurvey.DeepOverlap( previous, body ) ) return true;
			previous = body;
		}
		return false;
	}

	static SuperuserCommandResult Execute( SuperuserHost host, SUPerfLease lease, string verb, SUPerfTarget target, string action )
	{
		var state = host.State;
		if ( verb == "custom" && lease.Actions.Contains( action ) )
		{
			foreach ( var script in state.Modules.Scripts.Active )
			{
				if ( script.Profiler is null || !script.Profiler.Actions.ContainsKey( target.Kind ) ) continue;
				var offer = script.Profiler.Actions[target.Kind];
				if ( offer.Token != action || !script.Enabled( offer.Gate ) || !script.Enabled( offer.Handler.Gate ) ) continue;
				return SuperuserCommandRunner.RunModule( state, lease.Viewer, script.Program.Id, offer.Command, new List<string> { target.Key } );
			}
		}
		if ( target.Kind == "global" && (verb == "json" || verb == "csv") ) return Export( host, lease.Seconds, verb );
		if ( target.Kind == "module" && (verb == "pause" || verb == "resume" || verb == "reload") )
		{
			if ( verb != "reload" ) return state.Modules.Toggle( state, host, target.Key, verb == "resume" );
			if ( !state.Data.Modules.IsEnabled( target.Key ) ) return SuperuserCommandResult.Refused( "nochange", "Resume this module before reloading." );
			try
			{
				var scripts = state.Modules.Scripts;
				System.Action validate = () =>
				{
					if ( !scripts.Projects.ContainsKey( target.Key ) || scripts.Projects[target.Key] != target.Project ) throw new Exception( "Module changed during reload." );
				};
				state.Modules.Switch( state, host, new List<string> { target.Key }, validate );
				return SuperuserCommandResult.Success( "Reloaded " + target.Key + "." );
			}
			catch ( Exception error ) { return SuperuserCommandResult.Refused( "failed", error.Message ); }
		}
		if ( target.Kind == "cluster" && verb == "travel" ) return Travel( host, lease.Viewer, target.Position );
		var group = target.Kind;
		if ( host.Adapter is not null && (group == "player" && (verb == "freeze" || verb == "sleep" || verb == "cleanup" || verb == "ragdolls") ||
			group == "cluster" && (verb == "freezeCluster" || verb == "removeCluster") || group == "model" && verb == "removeModel" ||
			group == "global" && action != "" && (verb == "freezeAll" || verb == "clearEffects")) ) return host.Adapter.ProfileChange( state, lease.Actor, verb, target );
		return SuperuserCommandResult.Refused( "unsupported", "Action unavailable for this selection." );
	}

	static SuperuserCommandResult Travel( SuperuserHost host, Connection viewer, Vector3 center )
	{
		var adapter = host.Adapter;
		PlayerController pawn = null;
		if ( adapter is null )
		{
			foreach ( var controller in host.Scene.GetAllComponents<PlayerController>() )
				if ( controller.Active && controller.Network.Owner == viewer && controller.GameObject.IsRoot ) { pawn = controller; break; }
		}
		for ( int i = 0; i < 8; i++ )
		{
			var point = center + Rotation.FromYaw( i * 45f ).Forward * 144f + Vector3.Up * 64f;
			if ( adapter is not null )
			{
				if ( adapter.ScriptTravel( viewer, SBGeometry.Point( point.x, point.y, point.z ) ) ) return SuperuserCommandResult.Success( "Teleported beside the cluster." );
				continue;
			}
			if ( pawn is null ) break;
			var r = pawn.BodyRadius;
			var hull = new BBox( new Vector3( -r, -r, 0 ), new Vector3( r, r, pawn.BodyHeight ) );
			var floor = host.Scene.Trace.Box( hull, point, point + Vector3.Down * 512f ).IgnoreGameObjectHierarchy( pawn.GameObject ).WithoutTags( "trigger" ).Run();
			if ( !floor.Hit || floor.StartedSolid || floor.Normal.z < 0.7f || !floor.EndPosition.IsFinite ) continue;
			using ( Rpc.FilterInclude( viewer ) ) host.ProfileMove( pawn.GameObject.Id, floor.EndPosition + Vector3.Up );
			return SuperuserCommandResult.Success( "Teleported beside the cluster." );
		}
		return SuperuserCommandResult.Refused( "unsupported", "No safe landing or controllable player body." );
	}

	static SuperuserCommandResult Export( SuperuserHost host, int seconds, string format )
	{
		var server = host.State.Performance;
		if ( RealTime.NowDouble - server.LastExport < 2 ) return SuperuserCommandResult.Refused( "conflict", "Wait two seconds between exports." );
		server.LastExport = RealTime.NowDouble;
		var report = SUPerfSnapshot.Build( host, null, seconds );
		var text = SUPerfReport.Encode( report, format == "csv", SUPerfReport.MaximumBytes );
		if ( text is null ) return SuperuserCommandResult.Refused( "invalid", "Report exceeds 2 MiB. Choose a shorter window." );
		// Reports belong on the original host, never in store.db, cloud mirroring or a migration handoff.
		var path = "superuser/exports/performance-" + SuperuserHostState.Now() + "." + format;
		try
		{
			FileSystem.Data.CreateDirectory( "superuser/exports" );
			FileSystem.Data.WriteAllText( path, text );
			return SuperuserCommandResult.Success( "Saved on server: " + path );
		}
		catch ( Exception error ) { return SuperuserCommandResult.Refused( "storage", error.Message ); }
	}
}
