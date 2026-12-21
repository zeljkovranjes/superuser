public static class SBChatTests
{
	const string Player = "76561198000000001";

	public static List<string> Run()
	{
		var failures = new List<string>();
		if ( !SBChatText.Available( true, true, false ) || !SBChatText.Public( "raw chat", "", "" )
			|| SBChatText.Available( true, true, true ) || SBChatText.Available( false, true, false )
			|| SBChatText.Public( "@private", "", "" ) || SBChatText.Public( "$staff", "staff", "module.staff" )
			|| SBChatText.Public( "!pm Alex test", "", "" ) || SBChatText.Public( "/secret argument", "", "" ) )
			failures.Add( "Audit must retain held public chat, but never a command, a private route or a late game filter." );
		if ( !SBChatText.PrivateCommand( "/ PM Alex secret" ) || !SBChatText.PrivateCommand( "!asay\ttext" )
			|| SBChatText.PrivateCommand( "!aspect" ) || SBChatText.PrivateCommand( "ordinary conversation" ) )
			failures.Add( "Private command arguments must not be published when the provider is absent." );
		if ( SBChatText.Prefix( "/" ) || SBChatText.Prefix( "!" ) || SBChatText.Prefix( "@x" ) || !SBChatText.Prefix( "@" )
			|| SBChatText.Channel( "all" ) || SBChatText.Channel( "system" ) || !SBChatText.Channel( "admin" ) )
			failures.Add( "A custom route may not take over commands or built-in channel identities." );
		var typed = "#33bb88 <b>VIP</b>\n\u202e";
		var untrusted = SBChatText.Typed( typed, false ).Items[0];
		var allowed = SBChatText.Typed( typed, true ).Items[0];
		if ( untrusted.Text != "#33bb88 <b>VIP</b>" || SBChatText.Field( untrusted, "color" ) != "" || SBChatText.Field( untrusted, "type" ) != "span" )
			failures.Add( "Typed input must be a single literal span, without spacing or direction overrides." );
		if ( allowed.Text != "<b>VIP</b>" || SBChatText.Field( allowed, "color" ) != "#33bb88" ) failures.Add( "Explicit color permission enables only the swatch." );
		if ( SBChatText.Clean( "A\ud801\udc00z", 2 ) != "A" || SBChatText.Clean( "A\ud801\udc00z", 3 ) != "A\ud801\udc00" ) failures.Add( "Text was split inside a surrogate pair." );

		var spec = new SBView();
		spec.Args["font"] = "url(file://unsafe)";
		spec.Args["fontSize"] = "10000";
		spec.Args["width"] = "999999";
		spec.Args["maxHeight"] = "999999";
		spec.Args["fade"] = "settings.delay";
		spec.Args["background"] = "rgba(0,0,0,1); width: 5000px";
		spec.Args["border"] = "settings.private";
		spec.Args["z-index"] = "100000";
		var settings = new Dictionary<string, string>();
		settings["settings.delay"] = "3.5";
		settings["settings.unrelated"] = "secret";
		var wire = SBChatLayout.Project( spec, settings );
		var layout = new SBChatLayout( SBChatLayout.Read( wire ) );
		if ( layout.Width > SBChatLayout.MaxPanelWidth || layout.Height > SBChatLayout.MaxPanelHeight || layout.Size > 22 || layout.Background != "matte"
			|| layout.Font.Contains( "url" ) || layout.Fade != 3.5f || wire.ContainsKey( "border" ) || wire.ContainsKey( "z-index" ) || wire.ToJsonString().Contains( "secret" ) )
			failures.Add( "A chatbox must project declared bindings and enforce dimensions, font and chrome limits on receipt." );
		var args = new Dictionary<string, SBValue>();
		args["color"] = new SBValue( "string", "#123456" );
		args["bold"] = new SBValue( "bool", "true" );
		args["clickCopy"] = new SBValue( "string", "hello\nworld" );
		args["style"] = new SBValue( "string", "position:absolute" );
		var segments = SBChatText.Plain( "a player message" );
		segments.Items.Insert( 0, SBChatText.Segment( "span", "[rank]", args ) );
		segments.Items.Insert( 0, SBChatText.Segment( "avatar", Player, null ) );
		var message = new JsonObject();
		message["segments"] = SBChatText.Pack( segments );
		var received = SBChatText.Read( SuperuserJson.Parse( message.ToJsonString() ), Player );
		if ( received.Items[0].Text != Player || received.Items[2].Text != "a player message" || SBChatText.Field( received.Items[1], "bold" ) != "true"
			|| SBChatText.Field( received.Items[1], "clickCopy" ) != "helloworld" || message.ToJsonString().Contains( "position" ) )
			failures.Add( "Formatting and original text must compose without serializing arbitrary styles or multiline copy payloads." );
		if ( !Rejected( segments, "76561198000000002" ) ) failures.Add( "Another player's avatar must not be accepted as a sender." );
		var many = SBChatText.Plain( "x" );
		for ( int i = 0; i < 32; i++ ) many.Items.Add( many.Items[0] );
		if ( !Rejected( many, Player ) ) failures.Add( "A line with more than 32 segments reached the renderer." );
		args["from"] = new SBValue( "string", "#123" );
		args["to"] = new SBValue( "string", "#345" );
		var gradients = SBChatText.Plain( "title" );
		var gradient = SBChatText.Segment( "gradient", "123456789012345678901234567890123456789012345", args );
		for ( int i = 0; i < 3; i++ ) gradients.Items.Add( gradient );
		if ( !Rejected( gradients, Player ) ) failures.Add( "Splitting gradients must not bypass the total glyph budget." );
		var multiline = "first **bold**\n> quote\n`x_y` and \\n";
		var relay = SBChatText.ForRelay( multiline );
		if ( relay.Contains( '\n' ) || SBChatText.FromRelay( relay ) != multiline || SBChatText.Message( "1\r\n2\r3\n4\n5\n6\n7", 64 ) != "1\n2\n3\n4\n5\n6 7"
			|| SBChatText.ForRelay( "/tell X \\n" ) != "/tell X \\n" ) failures.Add( "Chat relay changed a literal, command or newline." );
		var wireBody = new JsonObject();
		wireBody["segments"] = SBChatText.Pack( SBChatText.Plain( multiline ) );
		if ( SBChatText.Read( SuperuserJson.Parse( wireBody.ToJsonString() ), Player ).Items[0].Text != multiline )
			failures.Add( "Structured chat delivery lost a line break." );
		var parts = SBChatMarkdown.Parse( "**bold _and italic_** ~~old~~ __underlined__ `**raw**` [Go](https://sbox.game/docs)" );
		if ( parts is null || parts.Count != 10 || !parts[0].Bold || !parts[1].Bold || !parts[1].Italic || !parts[3].Strike
			|| !parts[5].Underline || !parts[7].Code || parts[7].Text != "**raw**" || parts[9].Url != "https://sbox.game/docs" )
			failures.Add( "Inline markup, code or HTTPS link did not render as intended." );
		var book = new SBChatQuotes();
		var receiver = Guid.NewGuid();
		var original = book.Record( "Alex", SBChatText.Plain( "> Sam: previous\nfirst\nsecond" ) );
		book.Include( receiver );
		var reply = SBChatQuotes.Marker + original + " Thanks";
		if ( book.Resolve( receiver, reply ) != "Alex: > Sam: previous first second" || book.Resolve( Guid.NewGuid(), reply ) != ""
			|| book.Resolve( receiver, "> Alex: forged\nThanks" ) != "" || book.Resolve( receiver, SBChatQuotes.Marker + original ) != ""
			|| book.Resolve( receiver, SBChatQuotes.Marker + original + ": forged" ) != "" )
			failures.Add( "A reply must use the host's original text and only be available to the original audience." );
		for ( int i = 0; i < SBChatQuotes.Capacity; i++ ) book.Record( "Other", SBChatText.Plain( "new" ) );
		if ( book.Resolve( receiver, reply ) != "" ) failures.Add( "An expired quote was resolved against a newer message." );
		if ( !SBChatText.CanQuote( "yes" ) || SBChatText.CanQuote( " !pm Alex secret" ) || SBChatText.CanQuote( "/dm Alex private" )
			|| SBChatText.CanQuote( "@staff only" ) || SBChatText.CanQuote( "$private" ) || SBChatText.CanQuote( " " ) )
			failures.Add( "Quoting a message must not reroute a command or a private channel into public chat." );
		var quote = SBChatMarkdown.Parse( "> quoted\nnormal" );
		if ( quote is null || !quote[0].Quote || quote[1].Quote || SBChatMarkdown.Parse( "\\*escaped\\*" )[0].Text != "*"
			|| SBChatMarkdown.Parse( "https://host.org/some_long_path" ) is not null || SBChatMarkdown.Parse( "**broken" ) is not null
			|| SBChatMarkdown.Parse( "[open](javascript:alert(1))" ) is not null || SBChatMarkdown.Parse( "[open](https://127.0.0.1/)" ) is not null )
			failures.Add( "An invalid link or Markdown marker changed the message." );
		if ( SBChatText.Muted( null ) != "You have been muted" || SBChatText.Muted( "No reason given." ) != "You have been muted"
			|| SBChatText.Muted( "  Spam\n " ) != "You have been muted. Reason: Spam" )
			failures.Add( "The mute notice must include only an optional reason." );
		var direct = "module \"postbox\" {} command \"tell\"(target:player, body:string) { perm:\"postbox.tell\"; if (!chat.muted(caller)) { chat.private(target, body); } }";
		if ( !SBCompiler.Compile( direct ).Commands[0].SendsPrivate || SBChatText.Channel( "private" ) || !SBChatText.PrivateCommand( "!postbox.tell Alex hello" ) )
			failures.Add( "Private arguments or channel were exposed." );
		foreach ( var invalid in new string[] { "chat.private(caller, body);", "chat.private(target, body); chat.private(target, body);", "while (true) { chat.private(target, body); }" } )
			if ( SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", direct.Replace( "chat.private(target, body);", invalid ) } } ).Program is not null )
				failures.Add( "Invalid private recipient or repeat accepted: " + invalid );
		var policy = new SBChatLayout( new SBView() ) { Media = true };
		var url = "https://i.imgur.com/abc.gif?test=1&mb=10";
		if ( SBMediaPolicy.Path( url, policy, new SuperuserRemoteText() ) != "/media/v1/image?url=https%3A%2F%2Fi.imgur.com%2Fabc.gif%3Ftest%3D1%26mb%3D10&mb=5"
			|| SBMediaPolicy.Link( "see (" + url + ").", 5 ) != url || !SBMediaPolicy.HasMedia( SBChatText.Plain( "link: " + url ), policy )
			|| SBMediaPolicy.HasMedia( SBChatText.Plain( "https://example.org/article" ), policy ) )
			failures.Add( "Media recognition or safe query encoding changed." );
		foreach ( var bad in new string[] { "http://i.imgur.com/a.gif", "https://i.imgur.com.evil.org/a.gif", "https://127.0.0.1/a.gif", "https://i.imgur.com@evil.org/a.gif", "https://i.imgur.com:8080/a.gif", "https://i.imgur.com/a#b" } )
			if ( SBMediaPolicy.Allowed( bad, policy ) ) failures.Add( "Unsafe media URL accepted: " + bad );
		var cdn = "https://media2.giphy.com/media/v1.Y2lkPT/a1B29/giphy.gif?cid=abcd";
		var small = "https://media.giphy.com/media/a1B29/200w.gif";
		var transport = new SuperuserRemoteText();
		if ( !SBMediaPolicy.HasMedia( SBChatText.Plain( "caption " + cdn ), policy )
			|| SBMediaPolicy.Path( cdn, policy, transport ) != SBMediaPolicy.Path( small, policy, transport )
			|| SBMediaPolicy.Path( small, policy, transport ) == "" )
			failures.Add( "Pasted GIFs must count toward cooldown and use the bounded preview without tracking parameters." );
		foreach ( var bad in new string[] { cdn.Replace( "giphy.com/", "giphy.com.attacker.org/" ), cdn.Replace( "a1B29", ".." ),
			cdn.Replace( "/media/", "/other/" ), cdn.Replace( "a1B29", "abc%2fdef" ), cdn.Replace( "giphy.com/", "giphy.com:443/" ) } )
			if ( SBMediaPolicy.Path( bad, policy, transport ) != "" ) failures.Add( "Unsafe CDN alias became a preview: " + bad );
		policy.MediaHosts = "custom.media.org";
		if ( SBMediaPolicy.Allowed( cdn, policy ) ) failures.Add( "GIF aliases must respect the server media host list." );
		if ( SBMediaPolicy.Allowed( url, policy ) || !SBMediaPolicy.Allowed( "https://custom.media.org/image.jpg", policy ) ) failures.Add( "Media allowlist changes were not honored." );
		policy.Media = false;
		if ( SBMediaPolicy.Allowed( "https://custom.media.org/image.jpg", policy ) ) failures.Add( "Media was enabled when disabled." );
		return failures;
	}

	static bool Rejected( SBValue value, string player )
	{
		try { SBChatText.Validate( value, player ); }
		catch ( Exception ) { return true; }
		return false;
	}
}
