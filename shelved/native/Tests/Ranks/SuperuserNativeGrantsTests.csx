public static class SuperuserNativeGrantsTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var names = new List<string> { "admin", "sandbox.noclip", "extra.edit" };
		var known = new List<string> { "native.admin", "native.sandbox.noclip", "native.extra.edit" };
		var ranks = SuperuserDefaultRanks.Create();
		var actor = "76561199000000001";
		ranks.AddUser( new SuperuserRankUser( actor ).Join( "admin" ) );
		ranks.Group( "moderator" ).Allow( "native.extra.edit" );
		ranks.Group( "admin" ).Deny( "native.sandbox.noclip" );
		var resolver = new SuperuserRankResolver( ranks, new SuperuserOwners(), known, false );
		var claims = SuperuserNativeGrants.ForPlayer( resolver, actor, names );
		if ( claims.Count != 1 || claims[0].GetValue<string>() != "extra.edit" ) failures.Add( "A specific addon permission elevated an admin or was lost to inheritance." );
		if ( SuperuserNativeGrants.ForPlayer( resolver, "76561199000000002", names ).Count != 0 ) failures.Add( "Native permissions leaked to players." );
		if ( SuperuserNativeGrants.Valid( "superuser.delegated" ) || SuperuserNativeGrants.Valid( "bad key" ) ) failures.Add( "A reserved or invalid permission was claimable." );
		return failures;
	}
}
