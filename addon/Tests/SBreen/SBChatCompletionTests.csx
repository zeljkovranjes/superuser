public static class SBChatCompletionTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var catalog = new List<SuperuserCommandDescriptor>();
		var players = new SBChatCompletionPlayers();
		players.Add( "123", "Alice" );
		players.Add( "124", "Alice Brown" );
		players.Add( "125", "Alex" );
		players.Add( "126", "alex" );
		players.Add( "127", "42" );
		var ban = new SuperuserCommandDescriptor( "ban", "admin.ban", "Ban a player.", SuperuserExecutionPolicy.ChangesState )
			.Argument( SuperuserArgumentDescriptor.Player( "target", "Who", SuperuserTargetPolicy.PunitiveAnyPlayer ) )
			.Argument( SuperuserArgumentDescriptor.Duration( "time", "Length" ) )
			.Argument( SuperuserArgumentDescriptor.Remainder( "reason", "Reason" ).Optional() );
		var module = new SuperuserCommandDescriptor( "team.set", "team.manage", "Set team.", SuperuserExecutionPolicy.ChangesState )
			.Argument( SuperuserArgumentDescriptor.Choice( "team", "Team", new List<string> { "red", "blue" } ) )
			.Argument( SuperuserArgumentDescriptor.Boolean( "locked", "Locked" ) )
			.Argument( SuperuserArgumentDescriptor.Text( "rank", "Rank" ) );
		catalog.Add( module );
		Check( failures, "no unavailable command or argument leaks", Plan( "!b", catalog ).Values.Count == 0 && Plan( "/ban ", catalog ).Kind == "" );
		catalog.Add( ban );
		var command = new SBChatCompletionPlan( "  !bxx Alice", 4, catalog );
		Check( failures, "replace only the verb and retain prefix", string.Join( ",", command.Values ) == "ban" && command.Replace( "ban" ) == "  !ban Alice" && command.After == 7 );
		Check( failures, "ordinary words don't open commands", Plan( "ban", catalog ).Kind == "" );
		Check( failures, "module command and choice", string.Join( ",", Plan( "/se", catalog ).Values ) == "team.set" && string.Join( ",", Plan( "!team.set B", catalog ).Values ) == "blue" );
		Check( failures, "bool then rank", string.Join( ",", Plan( "/team.set blue f", catalog ).Values ) == "false" && Plan( "/team.set red true mo", catalog ).Kind == "rank" );
		var target = new SBChatCompletionPlan( "/ban \"Alice B\" 15m", 13, catalog );
		target.Players( players );
		Check( failures, "player arguments filter inside quotes", target.Kind == "player" && string.Join( ",", target.Values ) == "124" && target.Replace( "\"Alice Brown\"" ) == "/ban \"Alice Brown\" 15m" );
		var before = new SBChatCompletionPlan( "/ban \"Alice Brown\" 15m", 5, catalog );
		Check( failures, "caret at token start replaces rather than shifting arguments", before.Replace( "Alex" ) == "/ban Alex 15m" && before.After == 10 );
		var ranks = module.Arguments[2];
		ranks.SuggestText( new List<string> { "admin", "moderator", "player" } );
		Check( failures, "module-provided rank choices", string.Join( ",", Plan( "/team.set red true mo", catalog ).Values ) == "moderator" );
		var lengths = Plan( "!ban \"Alice Brown\" ", catalog );
		Check( failures, "duration presets", lengths.Kind == "duration" && string.Join( ",", lengths.Values ) == "30s,1m,5m,15m,1h,1d,7d,30d,permanent" );
		var dynamic = new SBChatCompletionPlan( "/ban Alice 22  spam", 13, catalog );
		Check( failures, "number units and trailing spacing", string.Join( ",", dynamic.Values ) == "22s,22m,22h,22d,22w" && dynamic.Replace( "22h" ) == "/ban Alice 22h  spam" && dynamic.After == 15 );
		Check( failures, "invalid durations never offered", Plan( "!ban Alice 0", catalog ).Values.Count == 0 && Plan( "!ban Alice 9999999999999999999", catalog ).Values.Count == 0 );
		var mention = new SBChatCompletionPlan( "hello @Alice Brown, there", 10, catalog );
		mention.Players( players );
		Check( failures, "longest mention and trailing punctuation", players.Mention( "hello @Alice Brown, there", 6 ) == "124" && mention.Replace( "@Alice" ) == "hello @Alice, there" && mention.After == 12 );
		Check( failures, "mentions aren't emails or partial words", Plan( "a@alice", catalog ).Kind == "" && players.Mention( "@Alice2", 0 ) == "" );
		Check( failures, "ambiguous targets use IDs", players.Target( "125" ) == "125" && players.Target( "126" ) == "126" && players.Target( "127" ) == "127" && players.Mention( "@Alex", 0 ) == "" && players.MentionLength( "@126!", 0 ) == 4 );
		var emotes = new Dictionary<string, string> { { "wave_hi", "hi" }, { "wave", "hello" } };
		var code = new SBChatCompletionPlan( "hi :wave:!", 8, catalog );
		code.Emotes( emotes );
		Check( failures, "exact emote first, closing colon consumed once", string.Join( ",", code.Values ) == "wave,wave_hi" && code.Replace( "hello" ) == "hi hello!" && code.After == 8 );
		var tail = Plan( "hello :wave:", catalog );
		Check( failures, "emote at end, not a URL or time", tail.Kind == "emote" && tail.Replace( "hello" ) == "hello hello " && tail.After == 12 && Plan( "time 12:30", catalog ).Kind == "" && Plan( "https://server", catalog ).Kind == "" );
		return failures;
	}

	static SBChatCompletionPlan Plan( string text, List<SuperuserCommandDescriptor> catalog ) => new SBChatCompletionPlan( text, text.Length, catalog );
	static void Check( List<string> failures, string name, bool ok )
	{
		if ( !ok ) failures.Add( "Chat completion: " + name );
	}
}
