public static class SBServicesTests
{
	static void Deny( List<string> errors, string code )
	{
		try { SBCompiler.Compile( code ); }
		catch ( Exception ) { return; }
		errors.Add( "Should not compile: " + code );
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		var header = "module \"reader\" { permissions:[\"ui.web_view\",\"http.read\"] } ";
		var web = "on(\"join\")(p){ ui.web_view(\"https://rules.example.com/news\",\"Read me\"); pages.show(); }";
		var get = "on(\"start\")(){ http.get(\"https://rules.example.com/news\", \"news\"); }";
		var p = SBCompiler.Compile( header + web + get );
		if ( !p.Capabilities.Contains( "ui.web_view" ) || !p.Capabilities.Contains( "domain:rules.example.com" ) || !p.Capabilities.Contains( "http.read" ) ) failures.Add( "Missing preinstall capabilities" );
		Deny( failures, "module \"reader\" {} " + web );
		Deny( failures, "module \"reader\" {} " + get );
		Deny( failures, "module \"reader\" {} settings {url:string=\"https://rules.example.com/\"} on(\"join\")(p){ui.web_view(settings.url);}" );
		foreach ( var path in new List<string> { "news?q=1", "news%3fx", "news#anchor", "news%23anchor", new string( 'x', 512 ) } )
		{
			Deny( failures, header + web.Replace( "/news", "/" + path ) );
			if ( SBPageBundle.Allowed( "https://rules.example.com/" + path, "rules.example.com" ) ) failures.Add( "Document allowed an unsupported path." );
		}
		Deny( failures, header + "on(\"join\")(p){ui.web_view(\"https://rules.example.com/\"+p.name);}" );
		Deny( failures, header + "on(\"start\")(){http.head(\"https://rules.example.com/\"+server.map(),\"ping\");}" );
		Deny( failures, header + "on(\"timer\")(k){ui.html_view(k); pages.show();}" );
		Deny( failures, header + "on(\"timer\")(k){http.get(\"https://rules.example.com/\",k);}" );
		Deny( failures, header + "on(\"http.response\")(k,s,f,t){players.kick(k, t);}" );
		foreach ( var address in new List<string> { "http://rules.example.com", "file:///etc", "javascript:alert(1)", "https://localhost", "https://[::1]/", "https://127.0.0.1/", "https://192.168.1.1", "https://10.10.0.1", "https://169.254.169.254", "https://172.28.10.10" } )
		{
			Deny( failures, header + web.Replace( "https://rules.example.com/news", address ) );
			if ( SBPageBundle.Allowed( address, "rules.example.com" ) ) failures.Add( "Unsafe public address" );
		}
		foreach ( var address in new List<string> { "https://rules.example.com", "https://RULES.example.com/a?b=1#c", "https://www.rules.example.com/a", "https://rules.example.com?x" } )
			if ( !SBWebPolicy.Stays( address, "rules.example.com" ) ) failures.Add( "A website closed on its own site: " + address );
		foreach ( var address in new List<string> { "", "about:blank", "http://rules.example.com/", "https://example.com/", "https://rules.example.com.evil.org/", "https://rules.example.com@evil.org/",
			"https://evil.org/rules.example.com", "https://more.rules.example.com/", "https://rules.example.com:444/" } )
			if ( SBWebPolicy.Stays( address, "rules.example.com" ) ) failures.Add( "A website stayed open on another site: " + address );
		Deny( failures, header + "on(\"start\")(){hasPerm(\"other.secret\");}" );
		Deny( failures, header + get.Replace( "rules.example.com", new string( 'a', 60 ) + "." + new string( 'b', 60 ) + "." + new string( 'c', 60 ) + ".org" ) );
		var configured = SBCompiler.Compile( header + "settings {url:string=\"https://rules.example.com/\"} on(\"join\")(p){ui.web_view(settings.url);}" );
		if ( !configured.Capabilities.Contains( "domain:configured" ) ) failures.Add( "Missing configured destination notice" );
		var page = new SBPageBundle();
		page.Start( "Welcome", 99, "rules.example.com,unrelated.example.com" );
		page.Tab( "Home" ); page.Add( null, "# Hello\nthere", "markdown" );
		page.Tab( "News" ); page.Add( "https://rules.example.com/news", "<p>Local</p>", "html" );
		page.Tab( "Other" ); page.Add( "https://private.example.com/", "fallback", "markdown" );
		var packet = page.Encode();
		if ( packet.Contains( "unrelated.example.com" ) ) failures.Add( "Unrelated trusted domain sent to client" );
		var read = SBPageBundle.Decode( packet );
		if ( read.Delay != 5 || read.Contents[0] != "# Hello\nthere" || read.Urls[0] != "" || read.Urls[1] != "https://rules.example.com/news" || read.Urls[2] != "-" || read.Contents[2] != "fallback" ) failures.Add( "Reader did not enforce trust or retain fallback" );
		if ( packet.Contains( "websites" ) ) failures.Add( "Pages without a website button changed on the wire." );
		page.Website( "https://unrelated.example.com/?from=motd" );
		read = SBPageBundle.Decode( page.Encode() );
		if ( read.Websites.Count != 3 || read.Websites[0] != "" || read.Websites[2] != "https://unrelated.example.com/?from=motd" || read.Urls[2] != "-" ) failures.Add( "The website button lost its address or its page." );
		page.Website( "https://private.example.com/" );
		if ( page.Websites[2] != "" ) failures.Add( "A website button opens an untrusted site." );
		var forged = SuperuserJson.Parse( packet );
		forged["websites"] = SuperuserJson.TextArray( new List<string> { "", "javascript:alert(1)", "" } );
		if ( SBPageBundle.Decode( forged.ToJsonString() ) is not null ) failures.Add( "Unsafe website address admitted." );
		Deny( failures, "module \"reader\" {} on(\"join\")(p){ui.html_view(\"<p>Hi</p>\"); pages.website(\"https://rules.example.com/\"); pages.show();}" );
		Deny( failures, header + "on(\"join\")(p){ui.html_view(\"<p>Hi</p>\"); pages.website(\"https://rules.example.com/\"+p.name); pages.show();}" );
		var poster = new SBPageBundle();
		poster.Start( "Media", 0, "i.imgur.com" );
		poster.Add( null, "![first][a]\n\n[a]: https://i.imgur.com/a.png\n\n"
			+ "![other](https://foreign.org/a.jpg) `![code](https://i.imgur.com/skip.png)`\n\n"
			+ "![dup](https://i.imgur.com/a.png) ![query](https://i.imgur.com/skip.png?mb=50)\n\n"
			+ "![two](https://i.imgur.com/b.jpg) ![three](https://i.imgur.com/c.gif)", "markdown" );
		poster.Tab( "More" );
		poster.Add( null, "![four](https://i.imgur.com/d.png) ![five](https://i.imgur.com/e.png)", "markdown" );
		if ( SBPageBundle.Decode( poster.Encode() ).Images.Count != 0 ) failures.Add( "No grant should mean no embedded network media." );
		poster.AdmitImages( "i.imgur.com,unrelated.org" );
		var visible = SBPageBundle.Decode( poster.Encode() ).Images;
		if ( string.Join( ",", visible ) != "https://i.imgur.com/a.png,https://i.imgur.com/b.jpg,https://i.imgur.com/c.gif,https://i.imgur.com/d.png" )
			failures.Add( "Image authorization must exclude code, untrusted or repeated URLs and stop at four across tabs." );
		var transport = new SuperuserRemoteText();
		if ( SBMediaPolicy.DocumentPath( "https://i.imgur.com/a.png", visible, transport ) != "/media/v1/image?url=https%3A%2F%2Fi.imgur.com%2Fa.png&mb=2"
			|| SBMediaPolicy.DocumentPath( "https://i.imgur.com/e.png", visible, transport ) != ""
			|| SBMediaPolicy.DocumentPath( "https://i.imgur.com/a.png", null, transport ) != "" )
			failures.Add( "Image requires consent, exact URL approval, and the bounded proxy." );
		poster.AdmitImages( "" );
		if ( SBPageBundle.Decode( poster.Encode() ).Images.Count != 0 ) failures.Add( "Revoked images survived a domain change." );
		var t = new SBTimers();
		var key = new List<SBValue> { SBDataValue.Text( "work" ) };
		var args = new List<SBValue> { SBDataValue.Number( 2 ), key[0] };
		var empty = new List<SBValue>();
		t.Call( "timers.after", args, 0, "" );
		if ( t.Call( "timers.throttle", args, 1, "" ).Text != "false" || t.Call( "timers.debounce", args, 1, "" ).Text != "true" || t.Take( 2 ) is not null ) failures.Add( "Timer coalescing" );
		t.Call( "timers.pause", key, 2, "" );
		if ( t.Take( 100 ) is not null || t.Call( "timers.remaining", key, 100, "" ).Text != "1" || t.Call( "timers.paused", key, 100, "" ).Text != "1" ) failures.Add( "Timer pause" );
		t.Call( "timers.resume", key, 100, "" );
		if ( t.Take( 100 ) is not null || t.Take( 101 ) != "work" || t.Take( 103 ) is not null ) failures.Add( "Timer resume" );
		args.Add( SBDataValue.Int( 2 ) );
		t.Call( "timers.repeat", args, 103, "switch" );
		if ( t.Take( 200 ) != "work" || t.Take( 200 ) is not null || t.Take( 202 ) != "work" || t.Take( 204 ) is not null ) failures.Add( "Repeat count or catchup" );
		args.RemoveAt( 2 );
		t.Call( "timers.every", args, 204, "switch" );
		t.Revoke( new HashSet<string> { "switch" } );
		if ( t.Take( 300 ) is not null ) failures.Add( "Closed gate timer fired" );
		for ( var i = 0; i < 16; i++ ) t.Call( "timers.after", args, 300, "" );
		if ( t.Call( "timers.count", empty, 300, "" ).Text != "16" || t.Call( "timers.clear", empty, 300, "" ).Text != "16" || t.Take( 400 ) is not null ) failures.Add( "Timer cleanup" );
		var limit = new SBWindowLimit( 2, 5 );
		if ( !limit.Allow( 0 ) || !limit.Allow( 4.99 ) || limit.Allow( 4.999 ) || !limit.Allow( 5 ) || limit.Allow( 5.01 ) ) failures.Add( "Burst crossed a window boundary" );
		var program = SBCompiler.Compile( "module \"reader\" {} on(\"start\")(){print(words.at(\"A B\",1));print(date.iso(0));print(html.text(\"<p>hello</p>\"));print(text.string(math.remap(2,0,4,0,10)));print(text.string(samples.mean(text.pack(text.pack(\"\",2),4))));print(text.string(list.index(text.pack(text.pack(\"\",\"a\"),\"b\"),\"b\")));print(text.string(vec2.heading(vec2.polar(90,2))));print(text.string(noise.perlin(17,1,2,3)));}" );
		if ( program.Capabilities.Contains( "words.at" ) ) failures.Add( "Pure helpers should not request privileges" );
		var host = new SBLanguageHost();
		SBVm.Run( program.Events[0], new Dictionary<string,SBValue>(), host );
		if ( string.Join( "|", host.Lines ) != "B|1970-01-01T00:00:00Z|hello|5|3|1|90|0" ) failures.Add( "VM dispatch: " + string.Join( "|", host.Lines ) );
		var coords = new List<SBValue> { SBDataValue.Int( 91 ) };
		for ( var d = 1; d <= 3; d++ )
		{
			coords.Add( SBDataValue.Number( 0.28 * d ) );
			foreach ( var name in new List<string> { "noise.perlin", "noise.simplex" } )
			{
				coords[1] = SBDataValue.Number( -1.00001 );
				var a = SuperuserArgumentParser.ReadNumber( SBNoise.Call( name, coords ).Text );
				coords[1] = SBDataValue.Number( -0.99999 );
				var b = SuperuserArgumentParser.ReadNumber( SBNoise.Call( name, coords ).Text );
				if ( Math.Abs( a - b ) > 0.001 || a == b ) failures.Add( name + " discontinuity or constant output in " + d );
			}
		}
		coords.Insert( 1, SBDataValue.Int( 4 ) );
		if ( SBNoise.Call( "noise.fbm", coords ).Text == "0" ) failures.Add( "No octave response" );
		var seed = new List<SBValue> { SBDataValue.Int( 12 ), SBDataValue.Int( 54 ) };
		var roll = SBNoise.Call( "rng.unit", seed ).Text;
		seed[1] = SBDataValue.Int( 55 );
		if ( roll == SBNoise.Call( "rng.unit", seed ).Text ) failures.Add( "RNG ignores sample index" );
		seed.Add( SBDataValue.Int( 4 ) ); seed.Add( SBDataValue.Int( 4 ) );
		if ( SBNoise.Call( "rng.integer", seed ).Text != "4" ) failures.Add( "Roll outside range" );
		seed[3] = SBDataValue.Int( 0 );
		if ( SBNoise.Call( "rng.normal", seed ).Text != "4" ) failures.Add( "Zero deviation" );
		return failures;
	}
}
