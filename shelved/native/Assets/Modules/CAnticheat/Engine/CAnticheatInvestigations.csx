/// <summary>Staff actions and the metadata shared with Logs. Recordings themselves only leave via canticheat.clip.</summary>
public sealed class CAnticheatInvestigations
{
	const string Manage = "canticheat.manage";
	const double ManualSeconds = 10;
	// Same bounded four-per-minute policy as flag screenshots, with an independent allowance.
	CAnticheatScreenshotLimiter _manual = new CAnticheatScreenshotLimiter();

	public void Register()
	{
		Superuser.MenuList( "canticheat.clip", "canticheat.view" );
		Superuser.Command( new SuperuserCommandDescriptor( "acclip", Manage, "Save the last ten seconds of an online player's movement and shots in Logs.", SuperuserExecutionPolicy.ChangesState )
			.Argument( SuperuserArgumentDescriptor.Player( "target", "The online player's Steam ID.", SuperuserTargetPolicy.PunitiveOnlinePlayer ) ) );
		Superuser.Command( new SuperuserCommandDescriptor( "acreview", Manage, "Review a CAnticheat entry in Logs without changing strikes or punishments.", SuperuserExecutionPolicy.ChangesState )
			.Argument( SuperuserArgumentDescriptor.Text( "flag", "The retained flag ID." ) )
			.Argument( SuperuserArgumentDescriptor.Choice( "status", "The new review status.", new List<string> { "unreviewed", "reviewed", "falsepositive" } ) )
			.Argument( SuperuserArgumentDescriptor.Remainder( "note", "Staff note (up to 160 characters). Omit to keep, quote an empty string to clear." ).Optional() ) );
	}

	public static bool CanView( Connection caller ) => caller is not null && Superuser.Has( caller, SuperuserPermissions.AuditRead ) && Superuser.Has( caller, "canticheat.view" );

	public void Run( CAnticheatModule module, Connection caller, string command )
	{
		// Only the server console has no connection. Player permissions and target immunity come from the host.
		if ( caller is not null && (!CanView( caller ) || !Superuser.Has( caller, Manage )) )
		{
			Superuser.Refuse( "denied", "You need access to Logs and permission to view and manage CAnticheat." );
			return;
		}

		if ( command == "acclip" ) Manual( module, caller );
		else Review( module, caller );
	}

	// Check exemptions again at capture, including for a hint released after permissions changed.
	public string Capture( CAnticheatModule module, Connection target, string steamId )
	{
		if ( !module.Config.On || !module.Config.CaptureReplays || target is null || target.IsHost || target.IsDedicatedServer || Superuser.Has( target, "canticheat.exempt" ) ) return null;
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host.State.Vanish.IsVanished( steamId ) || module.Config.Exempt( "", steamId, host.State.Resolver.RankGroup( steamId ) ) ) return null;
		var payload = module.Recorder.Freeze( target );
		if ( string.IsNullOrEmpty( payload ) ) return null;
		return module.Store.WriteClip( payload, SuperuserReplayMap.Key( Game.ActiveScene ) );
	}

	void Manual( CAnticheatModule module, Connection caller )
	{
		if ( !module.Config.CaptureReplays )
		{
			Superuser.Refuse( "nochange", "Replay capture is off in CAnticheat options." );
			return;
		}
		var steamId = Superuser.ArgPlayer( "target" );
		var target = Superuser.ArgConnection( "target" );
		if ( target is null )
		{
			Superuser.Refuse( "notfound", "That player isn't online." );
			return;
		}

		var now = RealTime.NowDouble;
		if ( !_manual.CanTake( steamId, now, ManualSeconds ) )
		{
			Superuser.Refuse( "nochange", "Please wait: one manual clip per player every 10 seconds, four per minute across the server." );
			return;
		}

		var id = Capture( module, target, steamId );
		if ( id is null )
		{
			Superuser.Refuse( "failed", "No replay could be saved. CAnticheat must be on and have recent samples for an eligible player." );
			return;
		}

		_manual.Record( steamId, now, ManualSeconds );
		var flag = new CAnticheatFlag();
		flag.Id = "f" + Guid.NewGuid().ToString().Replace( "-", "" ).Substring( 0, 15 );
		flag.Check = "clip";
		flag.SteamId = steamId;
		flag.Name = SuperuserAuditEntry.Brief( target.DisplayName, CAnticheatFlag.MostName );
		flag.At = CAnticheatModule.UnixNow();
		flag.Reason = "Manual replay";
		flag.ActorName = StaffName( caller );
		flag.ActorSteamId = caller is null ? "" : caller.SteamId.ToString();
		module.Append( flag );
		module.Flags.AttachClip( flag, id );
		module.Store.ExpireClips( module.Flags, flag.At );
		Save( module, "Replay saved in Logs." );
	}

	static string StaffName( Connection caller )
	{
		if ( caller is null ) return "Console";
		return string.IsNullOrWhiteSpace( caller.DisplayName ) ? caller.SteamId.ToString() : SuperuserAuditEntry.Brief( caller.DisplayName, CAnticheatFlag.MostName );
	}

	static void Review( CAnticheatModule module, Connection caller )
	{
		var flag = module.Flags.Find( Superuser.ArgText( "flag" ) );
		if ( flag is null )
		{
			Superuser.Refuse( "notfound", "That entry is no longer in the CAnticheat log." );
			return;
		}

		var reviewer = StaffName( caller );
		if ( caller is not null ) reviewer += " (" + caller.SteamId.ToString() + ")";
		var note = Superuser.HasArg( "note" ) ? Superuser.ArgText( "note" ) : null;
		if ( !module.Flags.SetReview( flag, Superuser.ArgText( "status" ), note, reviewer ) )
		{
			Superuser.Refuse( "invalid", "Choose a review status and use at most 160 characters for the note." );
			return;
		}

		Save( module, "Review saved." );
	}

	static void Save( CAnticheatModule module, string message )
	{
		Superuser.MenuChanged( "canticheat.flags" );
		module.Store.Save( module.Flags, true );
		if ( module.Flags.IsDirty ) Superuser.Refuse( "storage", "The log changed in memory but couldn't be saved yet. The server will retry." );
		else Superuser.Reply( message );
	}

	public void AppendRows( CAnticheatFlagLog log, List<SuperuserMenuLogEntry> rows )
	{
		var now = CAnticheatModule.UnixNow();
		for ( int i = 0; i < log.Count; i++ )
		{
			var flag = log.Recent( i );
			var row = new SuperuserMenuLogEntry();
			row.Kind = "anticheat";
			row.Id = flag.Id;
			row.AtTicks = SuperuserMenuJson.Ticks( flag.At );
			row.Arrival = flag.Arrival;
			row.ActorSteamId = flag.ActorSteamId;
			row.ActorName = flag.Manual ? flag.ActorName : "CAnticheat";
			row.TargetSteamId = flag.SteamId;
			row.TargetName = flag.Name;
			row.Command = flag.Check;
			row.Text = flag.Reason;
			row.Outcome = flag.Failed == "" ? "success" : "failed";
			row.Message = flag.Manual ? "Recorded" : flag.Failed != "" ? flag.Failed : flag.DryRun ? "Would " + flag.Action + " (dry run)" : CAnticheatActions.Title( flag.Action );
			row.ClipId = flag.At > now - CAnticheatFlagLog.ClipLifetime ? flag.ClipId : "";
			row.BanId = flag.BanId;
			row.Review = flag.Review;
			row.Note = flag.Note;
			row.Reviewer = flag.Reviewer;
			rows.Add( row );
		}
	}
}
