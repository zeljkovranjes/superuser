public sealed class SBPublicGroupTests
{
	readonly Guid _lease = Guid.NewGuid();
	SBPublicCache _cache;
	readonly SBPublicRecipient _target = new SBPublicRecipient();
	readonly List<string> _received = new List<string>();
	const string Gate = "track.scores";

	void Receive( string packet )
	{
		if ( !_cache.Receive( _lease, packet ) ) throw new Exception( "Rejected a grouped packet" );
		_received.Add( packet );
	}

	void Join( SBPublicChannel channel )
	{
		_cache ??= new SBPublicCache( _lease );
		_target.Send = Receive;
		_target.Join( channel, _lease );
	}

	string Value( string ticket, string key ) => _cache.Value( ticket, key, true );

	static void Send( SBPublicFrame frame, List<SBPublicChannel> groups )
	{
		for ( int i = 0; i < 64; i++ ) if ( frame.Dispatch( groups, long.MaxValue ) ) return;
		throw new Exception( "Audience stalled" );
	}

	static void Cohorts( List<string> errors )
	{
		var frame = new SBPublicFrame();
		var a = new SBPublicRow { Ticket = Guid.NewGuid().ToString(), Slot = 0 };
		var b = new SBPublicRow { Ticket = Guid.NewGuid().ToString(), Slot = 1 };
		var hidden = new SBPublicRow { Ticket = Guid.NewGuid().ToString(), Slot = 2 };
		frame.Subject( a.Ticket, false );
		frame.Subject( b.Ticket, false );
		frame.Subject( hidden.Ticket, true );
		a.Set( "track:score", "private", Gate );
		a.Number( SBPublicRow.Health, 7 );
		b.Number( SBPublicRow.Health, 9 );
		hidden.Set( "track:score", "staff" );
		hidden.Number( SBPublicRow.Health, 200 );
		var keys = new SBPublicKeys();
		keys.Add( "health" );
		keys.Add( "track:score" );
		var reader = new SBPublicAccess { Keys = keys };
		reader.Gates.Add( Gate );
		var visitor = new SBPublicAccess { Keys = keys };
		var equal = new SBPublicAccess { Keys = keys };
		if ( !visitor.Same( equal ) || reader.Same( visitor ) ) errors.Add( "Cohorts are not keyed by effective grants." );
		equal.Hidden.Add( a.Ticket );
		if ( visitor.Same( equal ) ) errors.Add( "Distance/visibility-only differences shared a packet." );
		var staff = new SBPublicChannel( reader );
		var ordinary = new SBPublicChannel( visitor );
		var nearby = new SBPublicChannel( equal );
		var groups = new List<SBPublicChannel> { staff, ordinary, nearby };
		var vanishedViewer = new SBPublicGroupTests();
		var promoted = new SBPublicGroupTests();
		var guest = new SBPublicGroupTests();
		var distant = new SBPublicGroupTests();
		vanishedViewer.Join( staff );
		promoted.Join( staff );
		guest.Join( ordinary );
		distant.Join( nearby );
		if ( !frame.Due( 1 ) || frame.Due( 1 ) || frame.Due( 1.09 ) || !frame.Due( 1.1 ) ) errors.Add( "Duplicated or starved a shared sampling clock." );
		frame.Begin( keys.Hot );
		frame.Add( a ); frame.Add( b ); frame.Add( hidden );
		frame.Finish();
		Send( frame, groups );
		if ( vanishedViewer._received.Count != 1 || promoted._received[0] != vanishedViewer._received[0] || vanishedViewer.Value( a.Ticket, "track:score" ) != "private" || vanishedViewer._cache.Contains( hidden.Ticket )
			|| guest._received[0].Contains( "private" ) || guest._received[0].Contains( "track:score" ) || distant._cache.Contains( a.Ticket ) ) errors.Add( "A hidden subject, gated key or out-of-range subject crossed the grant." );
		var stable = promoted._cache.Cell( b.Ticket, "health" );
		var blocked = promoted._cache.Cell( a.Ticket, "track:score" );
		a.Set( "track:score", "new secret", Gate );
		a.Number( SBPublicRow.Health, 21 );
		hidden.Number( SBPublicRow.Health, 33 );
		frame.Begin( keys.Hot );
		frame.Add( a ); frame.Add( b ); frame.Add( hidden );
		frame.Finish();
		// Pause inside the old group. The queued bytes must never reach the demoted viewer.
		if ( staff.Step( frame, 0 ) ) errors.Add( "Deadline ignored." );
		promoted.Join( ordinary );
		if ( blocked.Available || promoted._cache.FullWithdrawal != 0 || promoted._cache.Pending.Contains( b.Ticket ) || !promoted._cache.Pending.Contains( a.Ticket ) || !stable.Available ) errors.Add( "Permission loss did not redact exactly the affected subject immediately." );
		var late = new SBPublicGroupTests();
		late.Join( staff );
		Send( frame, groups );
		if ( promoted.Value( a.Ticket, "track:score" ) != "" || promoted._cache.Cell( b.Ticket, "health" ) != stable || promoted.Value( a.Ticket, "health" ) != "21" || late.Value( a.Ticket, "track:score" ) != "new secret"
			|| late.Value( b.Ticket, "health" ) != "9" || late._cache.Missing || distant._cache.Contains( a.Ticket ) ) errors.Add( "A mid-update move, late join or personal visibility filter lost its baseline." );
		var count = guest._received.Count;
		frame.Begin( keys.Hot ); hidden.Number( SBPublicRow.Health, 48 );
		frame.Add( a ); frame.Add( b ); frame.Add( hidden ); frame.Finish(); Send( frame, groups );
		if ( count != guest._received.Count || frame.Pulses.Count != 0 ) errors.Add( "A vanished player's change produced traffic." );
		frame.Subject( hidden.Ticket, false );
		frame.Begin( keys.Hot ); frame.Add( a ); frame.Add( b ); frame.Add( hidden ); frame.Finish(); Send( frame, groups );
		if ( guest.Value( hidden.Ticket, "health" ) != "48" || guest._cache.Missing ) errors.Add( "A new ticket's numbers preceded its header." );
		var before = guest._cache.Cell( hidden.Ticket, "health" );
		guest._cache.Hide( hidden.Ticket, true );
		hidden.Number( SBPublicRow.Health, 61 );
		frame.Begin( keys.Hot ); frame.Add( a ); frame.Add( b ); frame.Add( hidden ); frame.Finish(); Send( frame, groups );
		if ( before.Available || guest.Value( hidden.Ticket, "health" ) != "" ) errors.Add( "Reordered vanish leaked an in-flight reading." );
		guest._cache.Hide( hidden.Ticket, false );
		if ( guest.Value( hidden.Ticket, "health" ) != "61" || before.Available ) errors.Add( "Unvanish dropped the reliable stream or revived an old binding." );
		var lost = new SBPublicGroupTests();
		lost.Join( ordinary );
		if ( lost._cache.Receive( lost._lease, frame.Pulses[0] ) || !lost._cache.Missing ) errors.Add( "Unknown slot didn't signal a missing baseline." );
		lost._target.Leave( true ); lost.Join( ordinary );
		frame.Begin( keys.Hot ); frame.Add( a ); frame.Add( b ); frame.Add( hidden ); frame.Finish(); Send( frame, groups );
		if ( lost._cache.Missing || lost.Value( a.Ticket, "health" ) != "21" || lost.Value( b.Ticket, "health" ) != "9" ) errors.Add( "Fresh baseline didn't repair the missing row." );
		guest._cache.Pending.Clear();
		// A replacement snapshot must not retain a reading missing from the new sample.
		var second = new SBPublicChannel( visitor );
		guest.Join( second );
		groups.Add( second );
		a.Begin(); a.Vitals( 21, -1, -1, -1, -1 ); a.End();
		b.Begin(); b.Vitals( -1, -1, -1, -1, -1 ); b.End();
		frame.Begin( keys.Hot ); frame.Add( a ); frame.Add( b ); frame.Add( hidden ); frame.Finish(); Send( frame, groups );
		if ( guest._cache.Pending.Count != 1 || !guest._cache.Pending.Contains( b.Ticket ) || guest._cache.FullWithdrawal != 0 || guest.Value( a.Ticket, "health" ) != "21" || guest.Value( b.Ticket, "health" ) != "" )
			errors.Add( "An unavailable numeric reading repainted other subjects or turned into zero." );
		second.Withdraw( hidden.Ticket, frame.Withdraw( hidden.Ticket, "" ), "" );
		if ( guest._cache.Contains( hidden.Ticket ) || !guest._cache.Contains( a.Ticket ) ) errors.Add( "Hiding one subject withdrew another." );
	}

	static void Selection( List<string> errors )
	{
		var program = SBCompiler.Compile( "module \"track\" {} gui.surface(\"car\",layer:\"nameplate\") gui.surface(\"edit\",layer:\"panel\") "
			+ "on(\"gui.open\")(s){gui.template(\"car\") gui.schema(\"field:text:32=health\") gui.preset(\"Main\",\"{}\") gui.preset(\"VIP\",\"{\\\"field\\\":\\\"armor\\\"}\") gui.preset(\"Extra\",\"{\\\"field\\\":\\\"ammo\\\"}\")} "
			+ "on(\"gui.render\")(s){if s==\"edit\" {gui.text(gui.value(\"kills\")) return} gui.route(\"roles\",\"vip\",\"VIP\",2,true) gui.follow(\"head\",far:400) gui.text(\"{value} {distance}\") gui.bind(gui.read(\"field\"))}" );
		var demand = new SBPublicDemand( program, 1, program.Gui.Designs.Presets["Main"], null );
		for ( int i = 0; i < 12 && !demand.Ready; i++ ) demand.Build( long.MaxValue );
		var keys = demand.For( program.Gui.Surfaces["car"].Bit );
		if ( !demand.Ready || keys.Dynamic || !keys.Has( "health" ) || !keys.Has( "armor" ) || !keys.Has( "roles" ) || keys.Has( "distance" ) || keys.Has( "ammo" ) || keys.Has( "kills" )
			|| demand.For( program.Gui.Surfaces["edit"].Bit ).Names.Count != 0 ) errors.Add( "Inactive designs or simulator inputs affected live sampling, or a reachable design was skipped." );
		var linked = SBCompiler.Compile( "module \"track\" {} gui.surface(\"car\",layer:\"nameplate\") "
			+ "on(\"gui.open\")(s){gui.template(\"car\") gui.schema(\"size:int:0:20=14;field:text:32=health\") gui.preset(\"Open\",\"{}\") gui.preset(\"Bad\",\"{\\\"size\\\":\\\"1\\\",\\\"field\\\":\\\"ammo\\\"}\") } "
			+ "on(\"gui.render\")(s){gui.route(\"team\",\"crew\",\"Bad\") gui.text(\"{value}\") gui.bind(gui.read(\"field\")) gui.css(\"font-size:{size}px\")}" );
		var route = new SBPublicDemand( linked, 1, null, null );
		for ( int i = 0; i < 12 && !route.Ready; i++ ) route.Build( long.MaxValue );
		var selected = route.For( linked.Gui.Surfaces["car"].Bit );
		if ( !route.Ready || !selected.Has( "health" ) || selected.Has( "ammo" ) ) errors.Add( "A broken link consumed values or withdrew the root." );
		if ( SBPublicLabel.Minutes( 119 ) != 60 || SBPublicLabel.Minutes( 120 ) != 120 ) errors.Add( "Play time changed within the displayed minute." );
		if ( SBPublicLabel.Styled( "[rank]Officer [bold]%name%[/][/]", "[hi]^", false ) != "[rank][bold][[hi]^^[/][/]"
			|| SBPublicLabel.Styled( "[rank]Admin[/]", "Alex", true ) != "[rank]Admin[/] Alex" ) errors.Add( "Lost name effects or interpreted a username as markup." );
		var links = new SuperuserPropProtectionBuddies();
		var user = "76561198000000001";
		var other = "76561198000000002";
		links.Add( user, other );
		var visible = new Dictionary<string, SBPublicRow> { [user] = new SBPublicRow { Ticket = "a", Slot = 0 }, [other] = new SBPublicRow { Ticket = "b", Slot = 1 } };
		var nobody = new HashSet<string>();
		var mark = "1" + (char)257;
		if ( SBPublicMarks.Encode( links, user, visible, nobody ) != mark || SBPublicMarks.Encode( links, other, visible, nobody ) != "1"
			|| SBPublicMarks.Encode( links, user, visible, new HashSet<string> { "b" } ) != "1" || SBPublicMarks.Encode( null, user, visible, nobody ) != "0" ) errors.Add( "Buddy marks were reversed, shown for a hidden player or simulated for an unavailable integration." );
	}

	static void Sharing( List<string> errors )
	{
		var owners = new SuperuserOwners();
		var user = "76561198000000001";
		owners.Add( user );
		var resolver = new SuperuserRankResolver( SuperuserDefaultRanks.Create(), owners, SuperuserPermissions.All(), false );
		if ( !SBPublicPolicy.Owner( resolver, user ) || SBPublicPolicy.Owner( resolver, SuperuserRankResolver.Console ) || SBPublicPolicy.Owner( resolver, "76561198000000002" ) ) errors.Add( "Non-owner can discover game properties." );
		foreach ( var field in new string[] { "String PrivateToken", "String GameAddress", "String IpAddress", "String IPv6", "String LicenseKey", "String SteamId", "Int32 Flags", "String 密码", "Vector3 Position", "String Api_Key" } )
			if ( SBPublicPolicy.Scalar( field ) is not null ) errors.Add( "Unsafe property admitted: " + field );
		var disk = new SuperuserMemoryStore();
		var policy = new SBPublicPolicy();
		var approved = new Dictionary<string, string>();
		var program = new SBProgram { Id = "track" };
		program.Permissions.Add( Gate );
		program.Capabilities.Add( "game.property:Runner.Team" );
		var store = new SBPublicStore( program );
		store.Expose( "Runner", "Team", Gate, false );
		var producers = new List<SBPublicStore> { store };
		policy.Open( disk, "hidden.roles", 100 );
		policy.Resolve( producers, approved );
		if ( approved.Count != 0 || !SBPublicPolicy.Sensitive( "Runner.Team" ) || SBPublicPolicy.Scalar( "Single Stamina" ) != "Stamina" || policy.Save( disk, "Runner.Team", true ) != "" ) errors.Add( "Hidden role leaked by default or owner could not consent." );
		policy.Open( disk, "other.game", 101 );
		if ( policy.Paths.Count != 0 || policy.Save( disk, "Runner.SecretKey", true ) == "" ) errors.Add( "Game isolation or secret rejection failed." );
		policy.Open( disk, "hidden.roles", 102 );
		policy.Resolve( producers, approved );
		if ( !approved.ContainsKey( "Runner.Team" ) || approved["Runner.Team"] != Gate ) errors.Add( "Saving or reloading bypassed the producer's permission." );
		var log = new List<string>();
		System.Func<bool> refuse = () => false;
		System.Func<bool> record = () => { log.Add( policy.Paths.Contains( "Runner.Stamina" ) ? "late" : "intent" ); return true; };
		System.Action<string> outcome = result => log.Add( result );
		if ( policy.Change( disk, "Runner.Stamina", true, refuse, outcome ) == "" || policy.Paths.Contains( "Runner.Stamina" ) || log.Count != 0 ) errors.Add( "A property was shared without an audit entry." );
		if ( policy.Change( disk, "Runner.Stamina", true, record, outcome ) != "" || !policy.Paths.Contains( "Runner.Stamina" ) || string.Join( "|", log ) != "intent|" ) errors.Add( "Sharing did not record its intent before the change." );
		log.Clear();
		disk.CutWrites = true;
		if ( policy.Change( disk, "Runner.Speed", true, record, outcome ) == "" || policy.Paths.Contains( "Runner.Speed" ) || log.Count != 2 || log[1] == "" ) errors.Add( "Failed write enabled a property or was recorded as a success." );
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		Cohorts( failures );
		Selection( failures );
		Sharing( failures );
		return failures;
	}
}
