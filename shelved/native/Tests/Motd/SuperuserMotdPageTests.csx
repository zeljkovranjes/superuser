/// <summary>Module data must survive JSON storage and names must stay text in both page sources.</summary>
public static class SuperuserMotdPageTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var html = "<h1>Welcome {player}</h1>\n<p>{players} on {hostname}: {map}</p><script>hidden</script>";
		var saved = SuperuserMotdMarkup.ReadPage( SuperuserMotdMarkup.PackPage( html ) );
		if ( saved != html ) failures.Add( "HTML changed on reload" );
		var page = string.Concat( SuperuserMotdHtml.Render( saved, "A<b>", "8", "Test", "flat" ) );
		if ( !page.Contains( "Welcome A&lt;b&gt;" ) || !page.Contains( "8 on Test: flat" ) || page.Contains( "hidden" ) || page.Contains( "<h1>" ) ) failures.Add( "local HTML" );
		var url = SuperuserMotdMarkup.Page( "https://example.com/{map}?who={name}", "A & B", "8", "Test", "a/b", true );
		if ( url != "https://example.com/a%2Fb?who=A%20%26%20B" ) failures.Add( "URL values changed the address" );
		if ( SuperuserMotdMarkup.Rich( "{name} {players} {hostname} {map}", "A", "1", "Test", "flat" ) != "A 1 Test flat" ) failures.Add( "block tokens" );
		if ( SuperuserBroadcastsText.Fill( "{player}/{name} on {map} at {hostname}", "A", "flat", "Test" ) != "A/A on flat at Test" ) failures.Add( "broadcast tokens" );
		Links( failures );
		HostedLinks( failures );
		LargePage( failures );
		return failures;
	}

	static void Links( List<string> failures )
	{
		var source = "<A title='2 > 1' HREF = 'https://example.com/?who={name}&amp;n={players}' onclick='bad()'><b>Join</b></A>"
			+ "<!-- <a href='https://hidden.example'>hidden</a> --><script>hidden</script><style>hidden</style>"
			+ "<a data-href='https://hidden.example' href='javascript:bad()'>No</a><a href=//hidden.example>Relative</a>"
			+ "<a href='https://safe.example@hidden.example'>Credentials</a><a href='{name}'>Name</a>";
		var page = string.Concat( SuperuserMotdHtml.Render( source, "A & B", "8", "Test", "flat" ) );
		if ( !page.Contains( "href=\"https://example.com/?who=A%20%26%20B&amp;n=8\">Join</a>" )
			|| page.Contains( "hidden" ) || page.Contains( "bad()" ) || !page.Contains( "No" ) || !page.Contains( "Relative" ) )
			failures.Add( "local links must be clickable through nested formatting, not scripts, relative paths or credentials" );

		var blocks = SuperuserMotdMarkup.Rich( "[Rules](https://example.com/rules), http://example.com. {player}", "https://hidden.example", "", "", "" );
		if ( !blocks.Contains( "href=\"https://example.com/rules\">Rules</a>," )
			|| !blocks.Contains( "href=\"http://example.com\">http://example.com</a>." ) || blocks.Contains( "href=\"https://hidden" ) )
			failures.Add( "only authored URLs become builder links; sentence punctuation stays outside" );
	}

	static void HostedLinks( List<string> failures )
	{
		var links = new SuperuserMotdNavigation();
		var page = "https://server.example/news";
		var destination = "https://community.example/invite?from=motd#join";
		if ( links.Take( destination, 1f ) ) failures.Add( "automatic navigation prompted without a click" );
		links.Click( page, 2f );
		if ( links.Take( page, 2.1f ) || !links.Take( destination, 2.2f ) || links.Take( page, 2.3f ) )
			failures.Add( "click should prompt once for the actual link, never for the MOTD page" );
		links.Click( page, 3f );
		if ( links.Take( page, 3.1f ) || links.Take( destination, 5f ) ) failures.Add( "background click armed a later redirect" );
		foreach ( var target in new List<string> { page + "#rules", "javascript:alert(1)", "https://good.example@other.example/" } )
		{
			links.Click( page, 6f );
			if ( links.Take( target, 6.1f ) || links.Take( destination, 6.2f ) ) failures.Add( "unexpected browser prompt: " + target );
		}
	}

	static void LargePage( List<string> failures )
	{
		var last = "<p>Final rule</p>";
		var html = new string( '界', SuperuserMotdMarkup.MostHtml - last.Length ) + last;
		var packed = SuperuserMotdMarkup.PackPage( html );
		var saved = SuperuserMotdMarkup.ReadPage( packed );
		var shown = string.Concat( SuperuserMotdHtml.Render( saved, "", "1", "", "" ) );
		if ( packed.Length > SuperuserModuleData.MaximumLength || saved != html || !shown.TrimEnd().EndsWith( "Final rule" ) )
			failures.Add( "the last paragraph of a full non-ASCII page must survive storage and display" );
		try
		{
			SuperuserMotdMarkup.PackPage( html + "!" );
			failures.Add( "an oversized upload must be refused rather than truncated" );
		}
		catch ( Exception ) { }
	}
}
