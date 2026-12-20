/// <summary>A menu request is read strictly: anything malformed, extra or out of range is dropped whole.</summary>
public static class SuperuserMenuRequestTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var page = SuperuserMenuRequest.Parse( "{\"op\":\"page\",\"id\":7,\"list\":\"players\",\"key\":\"\",\"search\":\" ralph \",\"page\":2}" );
		Check( failures, "a page request reads", page is not null && page.Op == "page" && page.Id == 7 && page.List == "players" && page.Search == "ralph" && page.Page == 2 );
		Check( failures, "an extra field is refused", SuperuserMenuRequest.Parse( "{\"op\":\"hello\",\"x\":1}" ) is null );
		Check( failures, "a negative page is refused", SuperuserMenuRequest.Parse( "{\"op\":\"page\",\"id\":1,\"list\":\"players\",\"key\":\"\",\"search\":\"\",\"page\":-1}" ) is null );
		var access = "{\"op\":\"page\",\"id\":1,\"list\":\"rankaccess\",\"key\":\"76561198000000001:76561198000000002\",\"page\":0,\"search\":\"";
		var longest = new string( 'a', SuperuserKey.MaximumLength );
		Check( failures, "a full permission key survives Check Access, malformed keys are refused",
			SuperuserMenuRequest.Parse( access + longest + "\"}" ).Search == longest
			&& SuperuserMenuRequest.Parse( access + longest + "a\"}" ) is null
			&& SuperuserMenuRequest.Parse( access + "module..edit\"}" ) is null );
		Check( failures, "an overlong search is refused",
			SuperuserMenuRequest.Parse( "{\"op\":\"page\",\"id\":1,\"list\":\"players\",\"key\":\"\",\"search\":\"" + new string( 'a', 65 ) + "\",\"page\":0}" ) is null );
		Check( failures, "a control character is refused", SuperuserMenuRequest.Parse( "{\"op\":\"page\",\"id\":1,\"list\":\"players\",\"key\":\"a\\u0007\",\"search\":\"\",\"page\":0}" ) is null );
		Check( failures, "an unknown op is refused", SuperuserMenuRequest.Parse( "{\"op\":\"drop\"}" ) is null );
		return failures;
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "MenuRequest: " + what );
	}
}
