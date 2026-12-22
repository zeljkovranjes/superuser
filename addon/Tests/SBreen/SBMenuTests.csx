public static class SBMenuTests
{
	const string Header = "module \"massprobe\" {} ";
	const string Command = "command \"run\"(){perm:\"massprobe.listen\";print(1)} ";
	const string Bind = "bind.key(\"radio\",\"k\",\"Show radio\") ";
	const string Player = "76561198000000001";
	const string Other = "76561198000000002";
	const string Layers = "gui.surface(\"radio\",layer:\"panel\",key:\"radio\") gui.surface(\"above\",layer:\"nameplate\") gui.surface(\"pin\",layer:\"world\") on(\"gui.render\")(surface){gui.text(surface)} ";

	static void Deny( List<string> failures, string body )
	{
		try { SBCompiler.Compile( Header + body ); }
		catch ( Exception ) { return; }
		failures.Add( "Accepted unsafe game declaration: " + body );
	}

	public static List<string> Entries()
	{
		var failures = new List<string>();
		var program = SBCompiler.Compile( Header + Command + "command \"see\"(p:player){perm:\"massprobe.see\",immunity:true;print(1)} "
			+ Bind + "menu.context(\"Show owner\",\"run\") menu.bar(\"Team\",\"Check\",\"run\") menu.tab(\"Radio\",\"radio\") "
			+ "menu.context(\"Inspect\",\"see\",\"person\",\"player\") " + Layers );
		var list = program.GameEntries;
		if ( list.Count != 5 || list[0].Group != "k" || list[0].Id != "radio" || list[1].Group != "prop" || list[1].Command.Name != "run"
			|| list[2].Perm != "massprobe.listen" || list[2].Group != "Team" || list[3].Id != "radio" || list[4].Command.Args[0].Type != "player" )
			failures.Add( "Wrong actor, game target, binding, command permission or panel." );
		if ( program.GuiSource.Contains( "massprobe.listen" ) || program.GuiSource.Contains( "Show owner" ) ) failures.Add( "Host-only options leaked to GUI source." );
		if ( !program.Capabilities.Contains( "bind:k" ) ) failures.Add( "Key not disclosed to the installer." );
		foreach ( var key in new string[] { "escape", "ins", "tab", "mouse1", "ctrl", "w", "a", "s", "d", "f1", "enter", "/", "k+l" } )
			Deny( failures, "bind.key(\"bad\",\"" + key + "\",\"Blocked\")" );
		Deny( failures, Bind + "bind.key(\"duplicate\",\"k\",\"Other\")" );
		Deny( failures, Bind + "bind.key(\"radio\",\"l\",\"Duplicate\")" );
		Deny( failures, "menu.bar(\"Server\",\"Entry\",\"other.command\")" );
		Deny( failures, Command + "menu.bar(\"Server\",\"#spoof\",\"run\")" );
		Deny( failures, Command + "menu.context(\"<unsafe>\",\"run\")" );
		Deny( failures, Command + "menu.context(\"Test\",\"run\",\"info\",\"map\")" );
		Deny( failures, "command \"ask\"(a:string){perm:\"massprobe.ask\";} menu.context(\"Test\",\"ask\")" );
		Deny( failures, "menu.tab(\"Claim\",\"missing\")" );
		Deny( failures, Layers + "menu.tab(\"Readout\",\"above\")" );
		var tooMany = Command;
		for ( var i = 0; i < 17; i++ ) tooMany += "menu.bar(\"Team\",\"Check " + i + "\",\"run\") ";
		Deny( failures, tooMany );
		return failures;
	}

	public static List<string> Authorization()
	{
		var failures = Entries();
		var token = Guid.NewGuid();
		var inherited = SBMenuGuard.Inherited( true, false, false );
		if ( SBMenuGuard.CanHost( true, false ) || !SBMenuGuard.CanHost( true, true ) || !SBMenuGuard.CanHost( false, false )
			|| !SBMenuGuard.Inherited( true, true, inherited ) || SBMenuGuard.Inherited( false, false, inherited ) || SBMenuGuard.Inherited( true, true, false ) )
			failures.Add( "A client may not boot authority, open its own ranks after takeover, or carry ownership into another session." );
		if ( !SBMenuGuard.KeyInput( false, false, false ) || SBMenuGuard.KeyInput( false, false, true ) || SBMenuGuard.KeyInput( false, true, false )
			|| SBMenuGuard.KeyInput( true, false, false ) ) failures.Add( "Key activation must respect cursor, typing, and suspended gameplay." );
		if ( !SBMenuGuard.Offered( token, token, 5, 2, 3 ) || SBMenuGuard.Offered( token, Guid.Empty, 5, 0, 3 ) || SBMenuGuard.Offered( token, token, 5, 1, 3 )
			|| SBMenuGuard.Offered( token, token, 5, -1, 3 ) || SBMenuGuard.Offered( token, token, 5, 2, 2 ) || SBMenuGuard.Offered( token, token, 5, 32, 3 ) ) failures.Add( "Accepted stale, hidden or overflowing slot." );
		if ( !SBMenuGuard.Target( "prop", Player, Player, false, false ) || !SBMenuGuard.Target( "player", Player, Other, true, true )
			|| SBMenuGuard.Target( "prop", Player, Other, false, false ) || SBMenuGuard.Target( "prop", Player, null, false, false )
			|| SBMenuGuard.Target( "player", Player, null, true, true ) || SBMenuGuard.Target( "player", Player, Other, false, true )
			|| SBMenuGuard.Target( "player", Player, Other, true, false ) || SBMenuGuard.Target( "world", Player, Player, true, true ) ) failures.Add( "Bypassed ownership, live player body or immunity." );
		if ( !SBMenuGuard.InReach( 512f, 511f, 1f, false ) || SBMenuGuard.InReach( 513f, 0f, 1f, false ) || SBMenuGuard.InReach( 20f, 513f, 1f, false )
			|| SBMenuGuard.InReach( 20f, 20f, 1f, true ) || SBMenuGuard.InReach( 20f, 20f, -1f, false ) || SBMenuGuard.InReach( float.NaN, 20f, 1f, false ) ) failures.Add( "Accepted distant, occluded or invalid target." );
		return failures;
	}

	public static List<string> Tags()
	{
		var failures = new List<string>();
		var prop = SBCompiler.Compile( Header + Layers + "on(\"spawnInfo.placed\")(who,n){ tag.prop(\"wheel\",\"pin\",scene.created(0)); }" );
		if ( !prop.Capabilities.Contains( "tag:prop" ) || SBRequirements.Feature( "tag:prop" ) != "props" )
			failures.Add( "The actual tag.prop capability must require a prop adapter." );
		var program = SBCompiler.Compile( Header + Layers );
		var args = new List<SBValue> { SBDataValue.Text( "badge" ), SBDataValue.Text( "above" ), new SBValue( "player", Player ) };
		var tag = SBTagSpec.Project( program, "tag.player", args, Player );
		if ( tag is null || SBTagSpec.Read( SuperuserJson.Parse( tag.Packet( 8.5 ).Substring( 1 ) ) ).Subject != Player
			|| SBTagSpec.Project( program, "tag.player", args, Other ) is not null ) failures.Add( "Nameplate subject was replaced." );
		args[1] = SBDataValue.Text( "pin" );
		if ( SBTagSpec.Project( program, "tag.player", args, Player ) is not null ) failures.Add( "Player tag accepted world surface." );
		args[2] = SBDataValue.Text( "private-object-key" );
		tag = SBTagSpec.Project( program, "tag.prop", args, Player );
		if ( tag is null || tag.Packet( 8 ).Contains( "private-object-key" ) ) failures.Add( "Prop observation key leaked." );
		if ( SBTagSpec.Project( program, "tag.world", args, "" ) is not null ) failures.Add( "Invalid world coordinates accepted." );
		args[2] = SBDataValue.Text( "0,1,-23.45" );
		args.Add( SBDataValue.Number( 0.25 ) ); args.Add( SBDataValue.Int( 8192 ) ); args.Add( SBDataValue.Int( -128 ) );
		tag = SBTagSpec.Project( program, "tag.world", args, "" );
		if ( tag is null || SBTagSpec.Read( SuperuserJson.Parse( tag.Packet( 0.25 ).Substring( 1 ) ) ).Point != args[2].Text ) failures.Add( "Lost bounded world point." );
		for ( int i = 0; i < 6; i++ )
		{
			var index = 3 + i / 2;
			var before = args[index];
			args[index] = SBDataValue.Int( new int[] { 0, 301, 31, 8193, -129, 257 }[i] );
			if ( SBTagSpec.Project( program, "tag.world", args, "" ) is not null ) failures.Add( "Accepted out-of-range duration, distance or elevation." );
			args[index] = before;
		}
		return failures;
	}

	public static List<string> Fields()
	{
		var failures = new List<string>();
		var read = "on(\"join\")(p){print(game.property(p,\"YardHealth\",\"Signal\"))}";
		if ( !SBCompiler.Compile( Header + read ).Capabilities.Contains( "game.property:YardHealth.Signal" ) ) failures.Add( "Undisclosed component read." );
		Deny( failures, "on(\"join\")(p){let field=\"Name\";print(game.property(p,\"Health\",field))}" );
		foreach ( var key in new string[] { "__guid", "HomeAddress", "ip", "SteamId", "Connection", "Session", "SuperuserHost", "SecretToken", "Config/Key",
			"PinCode", "Rcon", "Passphrase", "AccessPIN", "LocalIP", "HostName", "Server_Port", "APIKey", "Key2", "apikey", "serverip", "rest_apikey" } ) Deny( failures, read.Replace( "Signal", key ) );
		foreach ( var key in new string[] { "Equipment", "Multiplier", "Ghost", "Monkey", "Transport", "Clip" } )
			if ( !SBMenuField.Allowed( key ) ) failures.Add( "Public gameplay source incorrectly filtered: " + key );
		if ( SBMenuField.Scalar( JsonValue.Create( 17 ) ) != "17" || SBMenuField.Scalar( JsonValue.Create( true ) ) != "true" || SBMenuField.Scalar( JsonValue.Create( "Amber" ) ) != "Amber"
			|| SBMenuField.Scalar( JsonValue.Create( "10.1.2.3" ) ) is not null || SBMenuField.Scalar( JsonValue.Create( "::1" ) ) is not null
			|| SBMenuField.Scalar( new JsonObject() ) is not null || SBMenuField.Scalar( new JsonArray() ) is not null ) failures.Add( "Unexpected scalar projection." );
		foreach ( var bad in new string[] { "panel:root", "panel:ConfirmPurchase", "panel:SuperuserMenu", "panel:admin", "panel:modal", "panel:permission", "panel:menu", "panel:.selector", "panel:zone > div" } )
			if ( SBHudSelector.Valid( bad ) ) failures.Add( "Unsafe panel: " + bad );
		if ( !SBHudSelector.Valid( "panel:YardVitals" ) || !SBHudSelector.Valid( "panel:game-health" ) ) failures.Add( "Blocked safe HUD name." );
		return failures;
	}

	public static List<string> Run()
	{
		var failures = Authorization();
		failures.AddRange( Tags() );
		failures.AddRange( Fields() );
		return failures;
	}
}
