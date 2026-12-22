public static class SBStudioInventoryTests
{
	public static List<string> Run()
	{
		var errors = new List<string>();
		var owner = SuperuserGroup.OwnerId;
		var request = SuperuserJson.Parse( "{\"page\":1,\"module\":\"draft\",\"query\":\"  rEaD  \"}" );
		foreach ( var source in new List<string> { "game.settings", "game.permissions", "game.ranks", "game.commands", "hooks", "game.exports.other" } )
		{
			request["source"] = JsonValue.Create( source );
			if ( SBStudioInventoryPage.Read( owner, request ) is null || SBStudioInventoryPage.Read( "admin", request ) is not null
				|| SBStudioInventoryPage.Read( null, request ) is not null ) errors.Add( "Studio edit access mismatch: " + source );
		}
		foreach ( var source in new List<string> { "game.players", "game.exports.", "game.exports../private", "game.settings.values", "files" } )
		{
			request["source"] = JsonValue.Create( source );
			if ( SBStudioInventoryPage.Read( owner, request ) is not null ) errors.Add( "Unexpected inventory source: " + source );
		}

		request["source"] = JsonValue.Create( "game.permissions" );
		var page = SBStudioInventoryPage.Read( owner, request );
		for ( int i = 0; i < SBStudioInventoryPage.Size + 3; i++ )
		{
			page.Add( "other.write" + i, true );
			page.Add( "secret.read" + i, false );
			page.Add( "public.read" + i, true );
		}
		if ( page.Total != SBStudioInventoryPage.Size + 3 || page.Values.Count != 3
			|| page.Values[0] != "public.read" + SBStudioInventoryPage.Size || page.Values[2] != "public.read" + (SBStudioInventoryPage.Size + 2) )
			errors.Add( "Filtering or authorization changed the page boundary or disclosed hidden counts." );
		var first = new SBStudioInventoryPage( "hooks", "mod@1.2.0+/", 0 );
		var next = new SBStudioInventoryPage( "hooks", "mod@1.2.0+/", 1 );
		for ( int i = 0; i < 24; i++ )
		{
			first.Add( "mod@1.2.0/item" + i, true );
			next.Add( "mod@1.2.0/item" + i, true );
		}
		if ( first.Total != 24 || first.Values.Count * 2 != SBStudioInventoryPage.Size || next.Values.Count == 0
			|| next.Values[0] != "mod@1.2.0/item" + first.Values.Count ) errors.Add( "Range and exact choices did not fit adjacent pages." );
		if ( !Refused( "", -1 ) || !Refused( "", 2147483647 ) || !Refused( new string( 'a', SBStudioInventoryPage.MaxQuery + 1 ), 0 ) )
			errors.Add( "An invalid search or page escaped the host bounds." );
		var events = new SBStudioInventoryPage( "game.events", "", 0 );
		foreach ( var spec in SBCatalog.All() ) if ( spec.Context == "event" ) events.Add( spec.Name, true );
		if ( events.Pages( "game.events" ) != 1 || events.Pages( "game.all" ) <= 1 )
			errors.Add( "The merged event catalogue repeats or browsing raw live events omits pages." );
		var hooks = new SBStudioInventoryPage( "hooks", "", 0 );
		for ( int i = 0; i < 14; i++ ) hooks.Add( "other@1.0.0/signal" + i, true );
		if ( hooks.Pages( "game.events" ) != 2 ) errors.Add( "Hook events lost the next page of compatible pins." );
		Unicode( errors );
		return errors;
	}

	static void Unicode( List<string> errors )
	{
		var prefix = "module \"demo\" {}\n// " + char.ConvertFromUtf32( 128640 ) + " e" + (char)769 + " 中文\n"
			+ "data player { coins:int=0 }\non(\"join\")(p){ print(data.get(p,";
		var tail = ")); }";
		var assist = new SBStudioAssist();
		var history = new SuperuserCodeHistory();
		var files = new Dictionary<string, string>();
		foreach ( var typed in new List<string> { "", "co" } )
		{
			var text = prefix + "\"" + typed + "\"" + tail;
			var at = prefix.Length + 1 + typed.Length;
			files["main.sbreen"] = text;
			if ( typed == "" ) assist.Pick( files, "main.sbreen", text, at, "coins" );
			else assist.Find( files, "main.sbreen", text, at );
			if ( assist.Rows.Count == 0 ) { errors.Add( "Missing data field after Unicode." ); continue; }
			history.Load( text );
			history.Edit( assist.Start, assist.End, assist.Rows[0].Key, SuperuserCodeHistory.EditSingle, 1f );
			if ( history.Text != prefix + "\"coins\"" + tail || history.Undo() != at || history.Text != text )
				errors.Add( "Completion or undo lost the original Unicode string boundary." );
		}
	}

	static bool Refused( string query, int page )
	{
		try { var search = new SBStudioInventoryPage( "game.commands", query, page ); }
		catch ( Exception ) { return true; }
		return false;
	}
}
