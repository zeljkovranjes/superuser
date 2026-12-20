public static class SBTrustedListTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var setting = SBTrustedList.Definition();
		var csv = " Rules.Example.COM ,example.org, rules.example.com ";
		if ( setting.Refusal( csv ) is not null || setting.Canonical( csv ) != "rules.example.com,example.org"
			|| !SBTrustedList.Trusted( "https://RULES.Example.com:443/rules?q=1#more", csv ) )
			failures.Add( "Trusted domains must normalize, deduplicate and match an exact HTTPS host." );
		foreach ( var url in new List<string> { "http://example.org", "https://example.com", "https://more.rules.example.com", "https://example.org.evil.com",
			"https://notexample.org", "https://user@example.org", "https://example.org@other.org", "https://example.org:444", "https://example.org/%0a" } )
			if ( SBTrustedList.Trusted( url, csv ) ) failures.Add( "Untrusted URL matched: " + url );
		foreach ( var name in new List<string> { "localhost", "dev.localhost", "server.lan", "printer.local", "api.internal", "127.0.0.1", "192.168.1.1", "[::1]",
			"10.0.0.1.nip.io", "0x7f.0x1", "*.example.org", "-one.org", "one-.org", "a..org", "example.org.", "example_org", "ex\u212Aample.org",
			"example.org:443", "example.org:81", "user@example.org", "https://example.org", "example.org/", "example.org?x", "example.org#x",
			"example.org\n", "example.org;other.org", new string( 'a', 64 ) + ".org" } )
		{
			var bad = "rules.example.com," + name;
			if ( setting.Refusal( bad ) is null || SBTrustedList.Trusted( "https://rules.example.com", bad ) )
				failures.Add( "Invalid domain did not reject the entire policy: " + name );
		}
		var many = new List<string>();
		for ( int i = 0; i < SBTrustedList.MaximumDomains; i++ ) many.Add( "host" + i + ".org" );
		var full = string.Join( ",", many );
		if ( setting.Refusal( full ) is not null || setting.Refusal( full + ",more.org" ) is null ) failures.Add( "Wrong trusted domain count limit." );
		var label = new string( 'a', 63 ) + ".";
		var longName = label + label + label + new string( 'b', 61 );
		var limit = longName + "," + "c" + longName.Substring( 1 ) + ",z.io";
		if ( setting.Refusal( limit ) is not null || setting.Refusal( limit + "o" ) is null ) failures.Add( "Trusted domain CSV must fit in the Undo command token." );
		Access( failures );
		Stored( failures, setting );
		return failures;
	}

	static void Access( List<string> failures )
	{
		const string owner = "76561199000000001";
		const string admin = "76561199000000002";
		const string imitator = "76561199000000003";
		var permission = SuperuserPermissions.Setting( SBTrustedList.Key );
		var ranks = SuperuserDefaultRanks.Create();
		ranks.AddGroup( new SuperuserGroup( "console", 90 ).Allow( permission ) );
		ranks.AddUser( new SuperuserRankUser( imitator ).Join( "console" ) );
		ranks.AddUser( new SuperuserRankUser( admin ).Join( "admin" ) );
		var owners = new SuperuserOwners();
		owners.Add( owner );
		var known = SuperuserPermissions.All();
		known.Add( permission );
		var resolver = new SuperuserRankResolver( ranks, owners, known, false );
		if ( !SBTrustedList.CanManage( resolver, owner ) || SBTrustedList.CanManage( resolver, admin ) || SBTrustedList.CanManage( resolver, imitator )
			|| SBTrustedList.CanManage( resolver, SuperuserRankResolver.Console ) || SBTrustedList.CanManage( null, owner ) )
			failures.Add( "Only actual owner IDs may manage domain trust, regardless of rank names or grants." );
		if ( !resolver.TestRank( owner, "admin" ) || SBTrustedList.CanManage( resolver, owner ) ) failures.Add( "Testing a lower rank must suspend web trust management." );
	}

	static void Stored( List<string> failures, SuperuserSettingDefinition setting )
	{
		var key = setting.Key;
		var files = new SuperuserSettingsFiles();
		var saved = files.Module( setting.Module );
		saved.Set( key, "", "Example.ORG,*.example.com" );
		saved.Set( key, "admin", "other.org" );
		var registry = new SuperuserSettingRegistry();
		registry.Declare( setting, files );
		if ( registry.Value( key ) != "" || registry.ValueFor( key, new List<string> { "admin" } ) != "" || registry.Overrides( key ).Count > 0
			|| registry.PresetRefusal( setting.Module, false ) is null ) failures.Add( "Malformed stored trust, a rank override or a delegated preset could grant web access." );
		var edit = new SuperuserSettingListEdit( registry, setting, "Example.ORG", true );
		saved.Set( key, "", edit.Value );
		files.Mark( setting.Module );
		var disk = new SuperuserMemoryStore();
		const long now = 1796472000;
		if ( files.Save( disk, now, new List<string>() ) is not null ) failures.Add( "Saving trusted domains failed." );
		var restored = new SuperuserSettingsFiles();
		restored.Begin( disk );
		restored.Step( disk, now );
		registry.Refresh( restored, setting.Module );
		var duplicate = new SuperuserSettingListEdit( registry, setting, "EXAMPLE.ORG", true );
		if ( registry.Value( key ) != "example.org" || !duplicate.NoChange
			|| new SuperuserSettingListEdit( registry, setting, "example.org:443", true ).Problem is null
			|| new SuperuserSettingListEdit( registry, setting, "EXAMPLE.org", false ).Value != "" ) failures.Add( "List edits did not survive a restart with exact, case-insensitive host semantics." );
		restored.Module( setting.Module ).Set( key, "", null );
		registry.Refresh( restored, key );
		if ( SBTrustedList.Trusted( "https://example.org", registry.Value( key ) ) ) failures.Add( "Reset left a page trusted." );
	}
}
