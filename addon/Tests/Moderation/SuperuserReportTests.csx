/// <summary>
/// Player reports: book limits and prefix lookup, journaled file/close with crash replay, A/B persistence with damaged
/// copy fallback, and host-migration handoff.
/// </summary>
public static class SuperuserReportTests
{
	const long Noon = 1796472000;
	const string Staff = "76561199000000001";
	const string Reporter = "76561199000000002";
	const string TargetA = "76561199000000003";
	const string TargetB = "76561199000000004";
	const string TargetC = "76561199000000005";
	const string TargetD = "76561199000000006";

	public static List<string> Run()
	{
		var failures = new List<string>();
		var all = Viewer( new SuperuserRankResolver( SuperuserDefaultRanks.Create(), new SuperuserOwners(), SuperuserPermissions.All(), false ), SuperuserRankResolver.Console );
		BookRules( failures, all );
		StaffPrivacy( failures, all );
		FilteredPages( failures );
		JournalReplay( failures, all );
		StorageAndFallback( failures, all );
		Handoff( failures, all );
		return failures;
	}

	static SuperuserReportAccess Viewer( SuperuserRankResolver resolver, string actor )
	{
		var keys = SuperuserPermissions.Staff();
		Func<string, bool> staff = id =>
		{
			foreach ( var key in keys )
				if ( resolver.Explain( id, key ).IsAllowed ) return true;
			return false;
		};
		return new SuperuserReportAccess( resolver, actor, staff );
	}

	static bool Blocked( SuperuserReportAccess access, SuperuserReport report )
	{
		return !access.CanHandle( report ) && access.Action( report, "claim", "", Noon ) is null
			&& access.Action( report, "handle", "", Noon ) is null && access.Action( report, "dismiss", "", Noon ) is null;
	}

	static void StaffPrivacy( List<string> failures, SuperuserReportAccess all )
	{
		var ranks = SuperuserDefaultRanks.Create();
		ranks.AddUser( new SuperuserRankUser( Staff ).Join( "moderator" ) );
		ranks.AddUser( new SuperuserRankUser( TargetA ).Join( "admin" ) );
		ranks.AddUser( new SuperuserRankUser( TargetB ).Join( "moderator" ) );
		var senior = "76561199000000007";
		ranks.AddGroup( new SuperuserGroup( "senior", 99 ).Inherit( "admin" ).Allow( SuperuserPermissions.RanksDefine ) );
		ranks.AddUser( new SuperuserRankUser( senior ).Join( "senior" ) );
		var owners = new SuperuserOwners();
		owners.Add( TargetC );
		var resolver = new SuperuserRankResolver( ranks, owners, SuperuserPermissions.All(), false );
		var mod = Viewer( resolver, Staff );
		var admin = Viewer( resolver, TargetA );
		var peer = Viewer( resolver, TargetB );
		var owner = Viewer( resolver, TargetC );
		var high = Viewer( resolver, senior );
		var player = Viewer( resolver, Reporter );

		var data = Load( new SuperuserMemoryStore() );
		var book = data.Reports;
		book.File( "abcdef11-0001", Reporter, TargetA, "admin report", Noon );
		book.File( "abcdef22-0002", Staff, TargetA, "private staff complaint", Noon );
		book.File( "abcdef33-0003", Reporter, TargetB, "mod report", Noon );
		book.File( "12345678-0004", Reporter, TargetC, "owner report", Noon );
		book.File( "23456789-0005", Staff, TargetD, "ordinary report", Noon );
		book.File( "34567890-0006", TargetD, senior, "senior report", Noon );
		var againstAdmin = book.ById( "abcdef11-0001" );
		var confidential = book.ById( "abcdef22-0002" );
		var againstMod = book.ById( "abcdef33-0003" );
		var againstOwner = book.ById( "12345678-0004" );
		var ordinary = book.ById( "23456789-0005" );
		var againstSenior = book.ById( "34567890-0006" );
		Check( failures, "staff subject can't inspect or act even when the reporter is a player",
			!admin.Visible( againstAdmin ) && Blocked( admin, againstAdmin ) && !admin.Visible( confidential ) && Blocked( admin, confidential ) );
		Check( failures, "non-owner with maximum group immunity and a rank-definition grant isn't an owner",
			!high.Visible( againstSenior ) && Blocked( high, againstSenior ) && !high.Visible( confidential ) );
		Check( failures, "issuer and peers cannot see or act on a staff-to-staff complaint",
			!mod.Visible( confidential ) && Blocked( mod, confidential ) && !peer.Visible( confidential ) && Blocked( peer, confidential )
			&& !mod.AuditVisible( "report", Staff, TargetA ) );
		Check( failures, "player complaint about an offline admin is marked and read-only to mods",
			mod.Visible( againstAdmin ) && mod.Staff( againstAdmin.Target ) && Blocked( mod, againstAdmin ) && high.CanHandle( againstAdmin ) );
		Check( failures, "equal rank handling follows the resolver",
			mod.Visible( againstMod ) && Blocked( mod, againstMod )
			&& Viewer( new SuperuserRankResolver( ranks, owners, SuperuserPermissions.All(), true ), Staff ).CanHandle( againstMod ) );
		Check( failures, "ordinary targets stay actionable and are not staff-tinted, regardless of reporter",
			!peer.Staff( ordinary.Target ) && peer.Visible( ordinary ) && peer.CanHandle( ordinary ) && !player.Visible( ordinary ) && Blocked( player, ordinary ) );
		Check( failures, "non-owner cannot manage their own filing against an ordinary player", mod.Visible( ordinary ) && Blocked( mod, ordinary ) );
		Check( failures, "only owners and console can manage their own or another owner's tickets without weakening punishments",
			owner.CanHandle( againstOwner ) && owner.CanHandle( confidential ) && all.CanHandle( againstOwner ) && Blocked( high, againstOwner )
			&& !resolver.MayAct( TargetC, SuperuserPermissions.Kick, TargetC ).IsAllowed );
		Check( failures, "hidden IDs have no exact, prefix or ambiguity side channel",
			book.Find( confidential.Id, peer ) is null && book.LookupProblem( confidential.Id, peer ) == "There is no report " + confidential.Id + "."
			&& book.Find( "#abcdef", peer ) == againstAdmin && book.Find( "abcdef", owner ) is null
			&& book.LookupProblem( "abcdef", owner ).Contains( "Several" ) );
		Func<SuperuserReport, bool> secret = report => report.Text.Contains( "private" );
		var hidden = book.Page( peer, 0, "open", "", secret );
		Check( failures, "search, home count and open badge omit both private and self reports",
			hidden.Total == 0 && hidden.Open == 4 && book.OpenCount( peer ) == 4 && book.OpenCount( owner ) == 6
			&& book.Page( owner, 0, "open", "", secret ).Items[0] == confidential );
		Check( failures, "audit and home activity never expose hidden filings, notes, or historical queue output",
			!admin.AuditVisible( "report", Reporter, TargetA ) && !high.AuditVisible( "report", Staff, TargetA )
			&& !peer.AuditVisible( "reports", TargetC, TargetA ) && !admin.AuditVisible( "reports", TargetC, "" )
			&& owner.AuditVisible( "reports", Staff, "" ) && high.AuditVisible( "report", Reporter, TargetA )
			&& admin.AuditVisible( "reports", TargetB, TargetD ) && admin.AuditVisible( "kick", Reporter, TargetA ) );
		Check( failures, "report commands are private even when the dispatcher is unavailable",
			SBChatText.PrivateCommand( "!RePoRt A secret" ) && SBChatText.PrivateCommand( "/reports\thandle abcdef" ) && !SBChatText.PrivateCommand( "/reporting" ) );

		book.File( "45678901-0007", senior, TargetB, "private senior against lower staff", Noon );
		var downward = book.ById( "45678901-0007" );
		Check( failures, "even higher staff cannot inspect, claim or close their own complaint against lower staff",
			resolver.MayAct( senior, SuperuserPermissions.ReportsHandle, TargetB ).IsAllowed && !high.Visible( downward )
			&& Blocked( high, downward ) && !high.AuditVisible( "report", senior, TargetB ) && owner.CanHandle( downward )
			&& book.Find( downward.Id, high ) is null && book.Page( high, 0, "open", "", secret ).Total == 0 );

		Check( failures, "only ordinary filings get a private result outside the staff queue",
			player.NotifyReporter( againstAdmin ) && !admin.NotifyReporter( againstAdmin ) && !high.NotifyReporter( downward ) && !mod.NotifyReporter( confidential ) );

		var claimed = owner.Action( againstOwner, "claim", "", Noon + 1 );
		var ok = claimed is not null && claimed.Check( data, Noon ) is null && claimed.Apply( data, Noon ) is null && againstOwner.ClaimedBy == TargetC;
		var handled = owner.Action( againstOwner, "handle", "reviewed", Noon + 2 );
		Check( failures, "owner can claim and resolve a report against themself", ok && handled is not null
			&& handled.Check( data, Noon ) is null && handled.Apply( data, Noon ) is null && againstOwner.State == SuperuserReportState.Handled
			&& againstOwner.ClosedBy == TargetC && againstOwner.Resolution == "reviewed" );
		var dismissed = admin.Action( againstMod, "dismiss", "no evidence", Noon + 2 );
		Check( failures, "higher staff can dismiss; subject cannot find the closed ticket or note", dismissed is not null
			&& dismissed.Check( data, Noon ) is null && dismissed.Apply( data, Noon ) is null && againstMod.State == SuperuserReportState.Dismissed
			&& book.Find( againstMod.Id, peer ) is null && book.Page( peer, 0, "resolved", "", null ).Total == 1 );
		var privateClaim = owner.Action( confidential, "claim", "", Noon + 3 );
		Check( failures, "claimed tab keeps staff-to-staff complaints private", privateClaim.Apply( data, Noon ) is null
			&& book.Page( peer, 0, "claimed", "", null ).Total == 0 && book.Page( owner, 0, "claimed", "", null ).Total == 1 );

		book.File( "56789012-0008", TargetD, "76561199000000008", "player against ordinary player", Noon );
		var publicTicket = book.ById( "56789012-0008" );
		Check( failures, "ordinary ticket accepts actions before permissions change",
			mod.Action( publicTicket, "handle", "", Noon ) is not null && peer.Action( publicTicket, "claim", "", Noon ) is not null );
		ranks.User( Staff ).Permissions.Set( SuperuserPermissions.ReportsHandle, SuperuserPermissionEffect.Deny );
		ranks.User( TargetB ).Permissions.Set( SuperuserPermissions.ReportsRead, SuperuserPermissionEffect.Deny );
		var direct = new SuperuserRankUser( TargetD );
		direct.Permissions.Set( SuperuserPermissions.PlayersView, SuperuserPermissionEffect.Allow );
		ranks.AddUser( direct );
		var updated = new SuperuserRankResolver( ranks, owners, SuperuserPermissions.All(), false );
		var readOnly = Viewer( updated, Staff );
		var noRead = Viewer( updated, TargetB );
		Check( failures, "fresh grants protect earlier reports for offline staff and deny revoked command access",
			!Viewer( updated, TargetA ).Visible( ordinary ) && !readOnly.Visible( ordinary ) && Blocked( readOnly, ordinary )
			&& !noRead.Visible( againstAdmin ) && Blocked( noRead, againstAdmin ) );
		Check( failures, "revoking either read or handle removes every action even on a previously actionable ticket",
			readOnly.Visible( publicTicket ) && Blocked( readOnly, publicTicket ) && !noRead.Visible( publicTicket ) && Blocked( noRead, publicTicket ) );
		Check( failures, "testing a rank drops owner privileges but keeps the owner protected",
			updated.TestRank( TargetC, "moderator" ) && !Viewer( updated, TargetC ).Visible( againstOwner )
			&& Blocked( Viewer( updated, senior ), againstOwner ) );
	}

	static void FilteredPages( List<string> failures )
	{
		var ranks = SuperuserDefaultRanks.Create();
		ranks.AddUser( new SuperuserRankUser( Staff ).Join( "moderator" ) );
		var access = Viewer( new SuperuserRankResolver( ranks, new SuperuserOwners(), SuperuserPermissions.All(), false ), Staff );
		var book = new SuperuserReportBook();
		for ( var i = 0; i < SuperuserModerationLedger.PageSize + 1; i++ )
		{
			var reporter = (76561199000000100L + i).ToString();
			book.File( "abcde111-" + i, reporter, TargetA, "visible", Noon + i );
			book.File( "abcde222-" + i, reporter, Staff, "hidden", Noon + i );
		}
		var first = book.Page( access, 0, "open", "", null );
		var last = book.Page( access, 100, "open", "", null );
		Check( failures, "hidden rows never use page slots and overflowing page clamps to the last visible match",
			first.Items.Count == SuperuserModerationLedger.PageSize && first.Pages == 2 && first.Items[0].Text == "visible"
			&& last.Page == 1 && last.Items.Count == 1 && last.Items[0].Id == "abcde111-0" && last.Total == SuperuserModerationLedger.PageSize + 1 );
	}

	static void BookRules( List<string> failures, SuperuserReportAccess all )
	{
		var book = new SuperuserReportBook();
		Check( failures, "self-report is refused", book.File( "aaaaaaaa-0001", Reporter, Reporter, "self", Noon ) is not null );
		Check( failures, "empty reason is refused", book.File( "aaaaaaaa-0001", Reporter, TargetA, "", Noon ) is not null );
		Check( failures, "first report files", book.File( "abcdef11-0001", Reporter, TargetA, "RDM in spawn", Noon ) is null );
		Check( failures, "duplicate open target is refused", book.File( "abcdef12-0002", Reporter, TargetA, "again", Noon + 1 ) is not null );
		Check( failures, "second and third targets file", book.File( "abcdef22-0003", Reporter, TargetB, "prop spam", Noon + 2 ) is null
			&& book.File( "12345678-0004", Reporter, TargetC, "mic spam", Noon + 3 ) is null );
		Check( failures, "fourth open report is refused", book.File( "99999999-0005", Reporter, TargetD, "fourth", Noon + 4 ) is not null );

		var byShort = book.Find( "#abcdef11", all );
		Check( failures, "Find resolves unique short id with #", byShort is not null && byShort.Target == TargetA && byShort.ShortId == "abcdef11" );
		Check( failures, "ambiguous prefix is refused", book.Find( "abcdef", all ) is null && book.LookupProblem( "abcdef", all ).Contains( "Several" ) );
		Check( failures, "short prefix is refused", book.Find( "abc", all ) is null && book.LookupProblem( "abc", all ).Contains( "at least" ) );

		var open = book.Page( all, 0, "open", "", null ).Items;
		Check( failures, "open reports are newest first", open.Count == 3 && open[0].Id == "12345678-0004" && open[2].Id == "abcdef11-0001" );
		Check( failures, "new reports can be triaged without changing the original reason", byShort.Matches( "unclaimed", "RDM" ) && byShort.Text == "RDM in spawn"
			&& open[0].Matches( "open", "Harassment" ) && open[1].Matches( "open", "Prop Abuse" ) && !open[0].Matches( "claimed", "" ) );
		Check( failures, "closing frees a reporter slot", book.Close( "abcdef11-0001", Staff, SuperuserReportState.Handled, Noon + 10, "" ) is null
			&& book.OpenCount( all ) == 2 && book.File( "99999999-0005", Reporter, TargetD, "fourth", Noon + 11 ) is null );
	}

	static void JournalReplay( List<string> failures, SuperuserReportAccess all )
	{
		var store = new SuperuserMemoryStore();
		var data = Load( store );
		var journal = new SuperuserJournal();
		journal.Open( store, Noon );

		var file = SuperuserJournalChange.Report( SuperuserReportChanges.File( "11112222-0001", Reporter, TargetA, "blocking doors", Noon ) );
		var claim = SuperuserJournalChange.Report( SuperuserReportChanges.Claim( "11112222-0001", Staff, Noon + 15 ) );
		var close = SuperuserJournalChange.Report( SuperuserReportChanges.Close( "11112222-0001", Staff, SuperuserReportState.Dismissed, Noon + 30, "Reviewed replay" ) );
		var ok = file.Check( data, Noon ) is null && journal.Commit( store, file ) is null && file.Apply( data, Noon ) is null
			&& claim.Check( data, Noon + 15 ) is null && journal.Commit( store, claim ) is null && claim.Apply( data, Noon + 15 ) is null;
		var other = SuperuserJournalChange.Report( SuperuserReportChanges.Claim( "11112222-0001", TargetB, Noon + 16 ) );
		var pending = Replay( store ).Reports.ById( "11112222-0001" );
		Check( failures, "a simultaneous second claim is refused; claimed reports still count as open", ok && other.Check( data, Noon ) is not null
			&& pending is not null && pending.ClaimedBy == Staff && pending.Claimed == Noon + 15 && pending.Matches( "claimed", "" )
			&& pending.Matches( "open", "" ) && !pending.Matches( "unclaimed", "" ) && data.Reports.OpenCount( all ) == 1 );
		Check( failures, "unsafe notes never enter the journal", data.Reports.CheckClose( "11112222-0001", Staff, SuperuserReportState.Handled, Noon, "unsafe\nline" ) is not null );
		ok = ok && close.Check( data, Noon + 30 ) is null && journal.Commit( store, close ) is null && close.Apply( data, Noon + 30 ) is null;
		Check( failures, "closing an already-closed report fails Check", close.Check( data, Noon + 31 ) is not null );
		var tooLong = SuperuserJournalChange.Report( SuperuserReportChanges.File( "11113333-0002", Reporter, TargetB, new string( 'x', SuperuserModerationRecord.MaximumReasonLength + 1 ), Noon ) );
		Check( failures, "over-length report reason fails Check cleanly", tooLong.Check( data, Noon ) is not null );
		var recovered = Replay( store );
		var report = recovered.Reports.ById( "11112222-0001" );
		Check( failures, "journaled report and close survive crash before save", ok && report is not null && !report.IsOpen
			&& report.State == SuperuserReportState.Dismissed && report.ClosedBy == Staff && report.Resolution == "Reviewed replay"
			&& report.Matches( "resolved", "" ) && !report.Matches( "claimed", "" ) && claim.Check( recovered, Noon ) is not null );
		SaveAll( recovered, store );
		var reload = Load( store ).Reports.ById( "11112222-0001" );
		Check( failures, "saved resolution keeps both staff attribution and note", reload is not null && reload.ClaimedBy == Staff
			&& reload.Resolution == "Reviewed replay" && reload.Closed == Noon + 30 );

		var twice = Replay( store );
		Check( failures, "second replay is idempotent", twice.Reports.Count == 1 && twice.Reports.OpenCount( all ) == 0 );
	}

	static void StorageAndFallback( List<string> failures, SuperuserReportAccess all )
	{
		var store = new SuperuserMemoryStore();
		var data = Load( store );
		data.Reports.File( "22223333-0001", Reporter, TargetA, "first", Noon );
		data.MarkReports();
		SaveAll( data, store );
		Check( failures, "first save writes reports.a.json", store.Read( "superuser/reports.a.json" ) is not null );

		data.Reports.File( "22224444-0002", Reporter, TargetB, "second", Noon + 5 );
		data.MarkReports();
		SaveAll( data, store );
		Check( failures, "second save writes reports.b.json", store.Read( "superuser/reports.b.json" ) is not null );

		var reloaded = Load( store );
		Check( failures, "reports reload cleanly from A/B storage", reloaded.Reports.Count == 2 && reloaded.Reports.OpenCount( all ) == 2 );

		// Corrupt the newest copy (b): loads copy a with a staff warning
		store.Write( "superuser/reports.b.json", "{damaged" );
		var fallback = Load( store );
		Check( failures, "damaged newest copy falls back with a warning", fallback.Reports.Count == 1 && fallback.HasWarnings );

		// Valid envelope with an invalid report payload in copy b also falls back to copy a
		var badData = new JsonObject();
		badData["reports"] = new JsonArray { new JsonObject() };
		store.Write( "superuser/reports.b.json", SuperuserDocumentFormat.Write( new SuperuserDocument( SuperuserReportsFormat.Kind, SuperuserReportsFormat.Schema, 9, badData ) ) );
		var rejected = Load( store );
		Check( failures, "invalid report body in newest copy falls back to copy a", rejected.Reports.Count == 1 && rejected.HasWarnings );
	}

	static void Handoff( List<string> failures, SuperuserReportAccess all )
	{
		Check( failures, "handoff allow-list carries reports copies", SuperuserHandoffFiles.IsCarried( "superuser/reports.a.json" )
			&& SuperuserHandoffFiles.IsCarried( "superuser/reports.b.json" ) );
		var host = new SuperuserHandoffStore( new SuperuserMemoryStore(), true );
		var data = Load( host );
		var journal = new SuperuserJournal();
		journal.Open( host, Noon );
		var saved = SuperuserJournalChange.Report( SuperuserReportChanges.File( "33334444-0001", Reporter, TargetA, "saved report", Noon ) );
		var committed = journal.Commit( host, saved ) is null && saved.Apply( data, Noon ) is null;
		SaveAll( data, host );
		journal.Drain( host, Noon );

		var pending = SuperuserJournalChange.Report( SuperuserReportChanges.File( "33335555-0002", Reporter, TargetB, "journaled report", Noon + 5 ) );
		var journaled = journal.Commit( host, pending ) is null && pending.Apply( data, Noon + 5 ) is null;

		var session = new SuperuserSessionStore();
		var hosts = new List<string>();
		var problem = SuperuserHandoffFiles.Receive( SuperuserHandoffFiles.Schema, true, Staff, 0, host.Carried, session, hosts );
		var taken = Replay( session );
		Check( failures, "saved and journaled reports survive host migration", committed && journaled && problem is null
			&& taken.Reports.OpenCount( all ) == 2 && taken.Reports.ById( "33334444-0001" ) is not null && taken.Reports.ById( "33335555-0002" ) is not null );
	}

	static SuperuserData Load( SuperuserStore store )
	{
		var data = new SuperuserData();
		for ( var frame = 0; frame < 60 && !data.Step( store, Noon ); frame++ ) { }
		return data;
	}

	static SuperuserData Replay( SuperuserStore store )
	{
		var data = Load( store );
		var journal = new SuperuserJournal();
		journal.Open( store, Noon );
		for ( var call = 0; call < 20 && !journal.Replay( store, data, Noon ); call++ ) { }
		return data;
	}

	static void SaveAll( SuperuserData data, SuperuserStore store )
	{
		for ( var call = 0; call < 30 && data.IsDirty; call++ ) data.SaveNext( store, Noon );
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "Reports: " + what );
	}
}
