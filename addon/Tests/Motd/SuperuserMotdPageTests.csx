/// <summary>Module data must survive JSON storage and names must stay text in both page sources.</summary>
public static class SuperuserMotdPageTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var html = "<h1>Welcome {player}</h1>\n<p>{players} on {hostname}: {map}</p><script>hidden</script>";
		var saved = SuperuserMotdMarkup.ReadPage( SuperuserMotdMarkup.PackPage( html ) );
		if ( saved != html ) failures.Add( "HTML changed on reload" );
		var page = SuperuserMotdMarkup.RichPage( SuperuserMotdMarkup.Page( saved, "A<b>", "8", "Test", "flat", false ) );
		if ( !page.Contains( "Welcome A&lt;b&gt;" ) || !page.Contains( "8 on Test: flat" ) || page.Contains( "hidden" ) || page.Contains( "<h1>" ) ) failures.Add( "local HTML" );
		var url = SuperuserMotdMarkup.Page( "https://example.com/{map}?who={name}", "A & B", "8", "Test", "a/b", true );
		if ( url != "https://example.com/a%2Fb?who=A%20%26%20B" ) failures.Add( "URL values changed the address" );
		if ( SuperuserMotdMarkup.Rich( "{name} {players} {hostname} {map}", "A", "1", "Test", "flat" ) != "A 1 Test flat" ) failures.Add( "block tokens" );
		if ( SuperuserBroadcastsText.Fill( "{player}/{name} on {map} at {hostname}", "A", "flat", "Test" ) != "A/A on flat at Test" ) failures.Add( "broadcast tokens" );
		return failures;
	}
}
