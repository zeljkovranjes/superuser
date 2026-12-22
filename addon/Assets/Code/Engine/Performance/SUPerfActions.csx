public sealed class SUPerfJob
{
	public string Id;
	public string Actor;
	public Connection Caller;
	public SUPerfTarget Target;
	public string Verb;
	public List<GameObject> Candidates;
	public int Cursor;
	public int Changed;
}
/// <summary>A report being written. Its rows follow the vanish list it started with.</summary>
public sealed class SUPerfExport
{
	public string Id;
	public SUPerfLease Lease;
	public string Format;
	public string Hidden;
	public SUPerfSource Source;
	public SUPerfReportWriter Writer;
	public int Section;
	public bool Open;
}
public static class SUPerfActions
{
	public static void Run( SuperuserHost host, Connection caller, string actor, SUPerfLease lease, string verb, string token, string action )
	{
		var state = host.State;
		var now = RealTime.NowDouble;
		var permission = SUPerfPolicy.Permission( verb );
		var allowed = lease is not null && lease.Viewer == caller && lease.Actor == actor && lease.Until > now && now - lease.LastAction >= 0.25 && permission != "" && state.Has( actor, permission );
		var target = allowed ? lease.Resolve( token, now ) : null;
		var emergency = permission == SuperuserPermissions.PerformanceEmergency;
		if ( allowed && emergency && action != "" )
		{
			target = action == lease.Confirm && lease.ConfirmUntil > now && lease.ConfirmVerb == verb ? lease.ConfirmTarget : null;
			lease.Confirm = null;
			lease.ConfirmTarget = null;
		}
		if ( target is null || target.Hidden( state ) || state.IsMigrated || host.Scene.IsLoading || !Current( host, actor, target, permission ) )
		{
			// A vanished player has to read like one who left.
			var reason = permission == "" || !state.Has( actor, permission ) ? "Permission denied." :
				lease is not null && now - lease.LastAction < 0.25 ? "Please wait before trying again." :
				target is not null && target.Kind == "player" && !target.Hidden( state ) && state.FindPlayer( target.Key ) == target.Player ? "Protected by rank immunity." : "Selection expired. Select a current row.";
			state.AuditRefusal( SUPerfPolicy.Refusal( actor, verb ), actor, caller.DisplayName, "performance", SBChatText.Clean( verb, 24 ), null, reason );
			state.Notify( host, caller, "Performance: " + reason );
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
		var group = target.Kind;
		if ( host.Adapter is not null && host.Adapter.ProfileSpawnRecords() && (group == "player" && (verb == "freeze" || verb == "sleep" || verb == "cleanup" || verb == "ragdolls") ||
			group == "cluster" && (verb == "freezeCluster" || verb == "removeCluster") || group == "model" && verb == "removeModel" ||
			group == "global" && action != "" && (verb == "freezeAll" || verb == "clearEffects")) )
		{
			Queue( host, lease, target, verb );
			return;
		}
		var targets = new List<string>();
		if ( target.Kind == "player" ) targets.Add( target.Key );
		var id = Guid.NewGuid().ToString();
		var label = verb + " " + target.Key;
		if ( target.Kind == "global" && (verb == "json" || verb == "csv") )
		{
			state.Audit( id, SuperuserAuditStage.Intent, actor, caller.DisplayName, "performance", label, targets, "", "" );
			var refused = Export( host, lease, id, verb );
			if ( refused is null ) return;
			state.Audit( id, SuperuserAuditStage.Outcome, actor, caller.DisplayName, "performance", label, targets, refused.Outcome, refused.Message );
			state.Notify( host, caller, "Performance: " + refused.Message );
			return;
		}
		state.Journal.Begin( state.Audit( id, SuperuserAuditStage.Intent, actor, caller.DisplayName, "performance", label, targets, "", "" ) );
		SuperuserCommandResult result;
		try { result = Execute( host, lease, verb, target, action ); }
		catch ( Exception e )
		{
			Log.Warning( "Superuser: performance " + verb + " failed: " + e.Message );
			result = SuperuserCommandResult.Refused( "failed", "It failed. The server console says why." );
		}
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
		var seen = 0;
		foreach ( var body in host.Scene.PhysicsWorld.Bodies )
		{
			if ( ++seen > SUPerfSurvey.ScanLimit ) break;
			if ( !body.IsValid() || !body.Enabled || !body.MotionEnabled ) continue;
			var root = body.GameObject?.Root;
			if ( root.IsValid() && root.Active && !root.IsDestroyed && target.Members.ContainsKey( root.Id ) ) return true;
		}
		return false;
	}

	static void Queue( SuperuserHost host, SUPerfLease lease, SUPerfTarget target, string verb )
	{
		var state = host.State;
		if ( state.Performance.Job is not null )
		{
			state.AuditRefusal( SUPerfPolicy.Refusal( lease.Actor, verb ), lease.Actor, lease.Viewer.DisplayName, "performance", verb, null, "Another cleanup is in progress." );
			state.Notify( host, lease.Viewer, "Another cleanup is in progress." );
			return;
		}
		var job = new SUPerfJob { Caller = lease.Viewer, Actor = lease.Actor, Id = Guid.NewGuid().ToString(), Target = target, Verb = verb };
		var targets = target.Kind == "player" ? new List<string> { target.Key } : new List<string>();
		state.Audit( job.Id, SuperuserAuditStage.Intent, job.Actor, job.Caller.DisplayName, "performance", verb + " " + target.Key, targets, "", "" );
		state.Performance.Job = job;
	}

	public static void Cancel( SuperuserHostState state )
	{
		var report = state.Performance.Report;
		if ( report is not null )
		{
			state.Performance.Report = null;
			state.Audit( report.Id, SuperuserAuditStage.Outcome, report.Lease.Actor, report.Lease.Viewer.DisplayName, "performance", report.Format + " all", new List<string>(), "cancelled", "Scene changed." );
		}
		var job = state.Performance.Job;
		if ( job is null ) return;
		state.Performance.Job = null;
		var targets = job.Target.Kind == "player" ? new List<string> { job.Target.Key } : new List<string>();
		state.Audit( job.Id, SuperuserAuditStage.Outcome, job.Actor, job.Caller.DisplayName, "performance", job.Verb + " " + job.Target.Key, targets, "cancelled", $"Scene changed after {job.Changed} player spawns." );
	}

	public static void Advance( SuperuserHost host )
	{
		var state = host.State;
		var job = state.Performance.Job;
		var caller = job.Caller;
		var permission = SUPerfPolicy.Permission( job.Verb );
		var active = caller.IsActive && state.FindPlayer( job.Actor ) == caller;
		var allowed = active && !state.IsMigrated && !host.Scene.IsLoading && host.Adapter is not null && state.Has( job.Actor, SuperuserPermissions.PerformanceView ) && state.Has( job.Actor, permission );
		var result = allowed ? host.Adapter.ProfileChange( state, job ) : SuperuserCommandResult.Refused( "cancelled", "Access changed." );
		if ( result is null ) return;
		state.Performance.Job = null;
		var targets = job.Target.Kind == "player" ? new List<string> { job.Target.Key } : new List<string>();
		var label = job.Verb + " " + job.Target.Key;
		var message = $"Changed {job.Changed} player spawns. " + result.Message;
		state.Audit( job.Id, SuperuserAuditStage.Outcome, job.Actor, caller.DisplayName, "performance", label, targets, result.Outcome, message );
		state.Activity.Write( state, "performance", caller, label + " · " + message, job.Target.Player, "" );
		if ( active ) state.Notify( host, caller, "Performance: " + message );
	}

	public static bool ReviewCurrent( SuperuserHost host, SBGuiPending review )
	{
		var lease = review.ProfileLease;
		var target = review.ProfileTarget;
		var action = review.ProfileAction;
		var state = host.State;
		return !host.Scene.IsLoading && state.Performance.Watching( lease ) && lease.Actor == review.Actor &&
			lease.Actions.Contains( action.Token ) && state.Has( review.Actor, SuperuserPermissions.PerformanceView ) &&
			review.Script.Enabled( action.Gate ) && review.Script.Enabled( action.Handler.Gate ) && !target.Hidden( state ) &&
			Current( host, review.Actor, target, SUPerfPolicy.Permission( "custom" ) );
	}

	static void BeginCommand( SUPerfServer server, SBInstance script, SBPerfAction action, SUPerfLease lease, SUPerfTarget target )
	{
		server.CommandModule = script;
		server.CommandTarget = target;
		server.CommandLease = lease;
		server.CommandAction = action;
	}

	static void EndCommand( SUPerfServer server )
	{
		server.CommandModule = null;
		server.CommandTarget = null;
		server.CommandLease = null;
		server.CommandAction = null;
		server.FreezeRequested = false;
	}

	// A reviewed command resumes on a different RPC. Only the original server-owned selection may follow it.
	public static void BeginReview( SuperuserHost host, SBGuiPending review ) =>
		BeginCommand( host.State.Performance, review.Script, review.ProfileAction, review.ProfileLease, review.ProfileTarget );

	public static void EndReview( SuperuserHost host, SBGuiPending review, bool success )
	{
		var server = host.State.Performance;
		var freeze = success && server.FreezeRequested;
		EndCommand( server );
		if ( freeze ) Queue( host, review.ProfileLease, review.ProfileTarget, "freezeCluster" );
	}

	public static bool Freeze( SBInstance script, string key )
	{
		var server = script.State.Performance;
		if ( server.CommandModule != script || server.CommandTarget?.Kind != "cluster" || server.CommandTarget.Key != key || server.CommandLease.Viewer != script.Caller || server.Job is not null ) return false;
		if ( !script.State.Has( server.CommandLease.Actor, SuperuserPermissions.PerformanceAct ) ) return false;
		server.FreezeRequested = true;
		return true;
	}

	static SuperuserCommandResult Execute( SuperuserHost host, SUPerfLease lease, string verb, SUPerfTarget target, string action )
	{
		var state = host.State;
		if ( verb == "custom" && lease.Actions.Contains( action ) )
		{
			foreach ( var script in state.Modules.Scripts.Active )
			{
				if ( script.Profiler is null || script.Failed ) continue;
				foreach ( var offer in script.Profiler.Actions.Values )
				{
					if ( offer.Kind != target.Kind || offer.Token != action || !script.Enabled( offer.Gate ) || !script.Enabled( offer.Handler.Gate ) ) continue;
					var server = state.Performance;
					BeginCommand( server, script, offer, lease, target );
					try
					{
						var result = SuperuserCommandRunner.RunModule( state, lease.Viewer, script.Program.Id, offer.Command, new List<string> { target.Key } );
						if ( result.Outcome == "success" && server.FreezeRequested ) Queue( host, lease, target, "freezeCluster" );
						return result;
					}
					finally
					{
						EndCommand( server );
					}
				}
			}
		}
		if ( target.Kind == "module" && (verb == "pause" || verb == "resume" || verb == "reload") )
		{
			if ( verb != "reload" ) return state.Modules.Toggle( state, host, lease.Actor, target.Key, verb == "resume" );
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
		if ( verb == "highlight" && target.Kind == "model" && target.Locations is not null )
		{
			var message = new JsonObject();
			message["highlight"] = JsonValue.Create( Json.Serialize( target.Locations ) );
			host.SendProfile( lease.Viewer, message.ToJsonString() );
			return SuperuserCommandResult.Success( $"Marked {target.Locations.Count} sampled locations for 10 seconds." );
		}
		return SuperuserCommandResult.Refused( "unsupported", "Action unavailable for this selection." );
	}

	static SuperuserCommandResult Travel( SuperuserHost host, Connection viewer, Vector3 center )
	{
		var adapter = host.Adapter is not null && host.Adapter.ProfileTravel() ? host.Adapter : null;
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

	public static void Transfer( SuperuserHost host, SUPerfLease lease )
	{
		var now = RealTime.NowDouble;
		if ( now < lease.SendAt ) return;
		if ( lease.Until <= now || !MayExport( host.State, lease ) ) { lease.Report = null; return; }
		var size = Math.Min( 8192, lease.Report.Length - lease.Cursor );
		if ( char.IsHighSurrogate( lease.Report[lease.Cursor + size - 1] ) ) size--;
		var message = new JsonObject();
		message["format"] = JsonValue.Create( lease.Format );
		message["offset"] = JsonValue.Create( lease.Cursor );
		message["part"] = JsonValue.Create( lease.Report.Substring( lease.Cursor, size ) );
		lease.Cursor += size;
		message["end"] = JsonValue.Create( lease.Cursor == lease.Report.Length );
		if ( lease.Cursor == lease.Report.Length ) lease.Report = null;
		lease.SendAt = now + 0.1;
		host.SendProfile( lease.Viewer, message.ToJsonString() );
	}

	// A quarter of an hour of samples is half a megabyte: read a slice a frame, not the whole window at once.
	static SuperuserCommandResult Export( SuperuserHost host, SUPerfLease lease, string id, string format )
	{
		var server = host.State.Performance;
		if ( server.Report is not null || server.Transfer is not null ) return SuperuserCommandResult.Refused( "conflict", "A report is still downloading." );
		if ( RealTime.NowDouble - server.LastExport < 2 ) return SuperuserCommandResult.Refused( "conflict", "Wait two seconds between exports." );
		server.LastExport = RealTime.NowDouble;
		var details = host.State.Has( lease.Actor, SuperuserPermissions.ModulesView ) || host.State.Has( lease.Actor, SuperuserPermissions.ModulesManage );
		server.Report = new SUPerfExport { Id = id, Lease = lease, Format = format, Hidden = host.Vanished, Source = new SUPerfSource( host.State, null, lease.Seconds, details ), Writer = new SUPerfReportWriter( format == "csv", SUPerfReport.Maximum ) };
		return null;
	}

	static bool MayExport( SuperuserHostState state, SUPerfLease lease ) => lease.Viewer.IsActive && state.FindPlayer( lease.Actor ) == lease.Viewer &&
		state.Has( lease.Actor, SuperuserPermissions.PerformanceExport ) && state.Has( lease.Actor, SuperuserPermissions.PerformanceView );

	public static void AdvanceReport( SuperuserHost host, double stop )
	{
		var server = host.State.Performance;
		var report = server.Report;
		if ( !MayExport( host.State, report.Lease ) ) { Close( host, report, SuperuserCommandResult.Refused( "cancelled", "Access changed." ) ); return; }
		if ( host.Vanished != report.Hidden ) { Close( host, report, SuperuserCommandResult.Refused( "cancelled", "The player list changed. Export again." ) ); return; }
		while ( RealTime.NowDouble < stop )
		{
			if ( report.Open )
			{
				report.Open = report.Source.Next();
				if ( report.Source.Row is not null ) report.Writer.Row( report.Source.Row );
				if ( report.Writer.Full ) { Close( host, report, SuperuserCommandResult.Refused( "invalid", "This report is too large. Choose a shorter window." ) ); return; }
				continue;
			}
			if ( report.Section == SUPerfReportWriter.Sections.Length ) { Close( host, report, Save( host, report ) ); return; }
			var section = SUPerfReportWriter.Sections[report.Section++];
			report.Writer.Begin( section );
			report.Source.Begin( section.Substring( 0, section.IndexOf( ',' ) ) );
			report.Open = true;
		}
	}

	static SuperuserCommandResult Save( SuperuserHost host, SUPerfExport report )
	{
		var text = report.Writer.Finish();
		if ( text is null ) return SuperuserCommandResult.Refused( "invalid", "This report is too large. Choose a shorter window." );
		// Reports belong on the original host, never in store.db, cloud mirroring or a migration handoff.
		var path = "superuser/exports/performance-" + SuperuserHostState.Now() + "." + report.Format;
		try
		{
			FileSystem.Data.CreateDirectory( "superuser/exports" );
			FileSystem.Data.WriteAllText( path, text );
			var files = FileSystem.Data.FindFile( "superuser/exports", "performance-*", false ).OrderByDescending( x => x ).ToList();
			for ( int i = 20; i < files.Count; i++ ) FileSystem.Data.DeleteFile( "superuser/exports/" + files[i] );
		}
		catch ( Exception error ) { return SuperuserCommandResult.Refused( "storage", error.Message ); }
		var lease = report.Lease;
		if ( lease.Viewer != Connection.Local )
		{
			host.State.Performance.Transfer = lease;
			lease.Report = text;
			lease.Format = report.Format;
			lease.Cursor = 0;
		}
		return SuperuserCommandResult.Success( "Saved on server: " + path );
	}

	static void Close( SuperuserHost host, SUPerfExport report, SuperuserCommandResult result )
	{
		var state = host.State;
		var viewer = report.Lease.Viewer;
		state.Performance.Report = null;
		state.Audit( report.Id, SuperuserAuditStage.Outcome, report.Lease.Actor, viewer.DisplayName, "performance", report.Format + " all", new List<string>(), result.Outcome, result.Message );
		state.Activity.Write( state, "performance", viewer, report.Format + " all · " + result.Message, null, "" );
		if ( viewer.IsActive ) state.Notify( host, viewer, "Performance: " + result.Message );
	}
}
