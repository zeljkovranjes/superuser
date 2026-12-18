/// <summary>Requested permissions, never authority. The operator independently restricts both players and claims.</summary>
public static class SuperuserNativeGrants
{
	public const int Maximum = 128;

	public static bool Valid( string name ) => !string.IsNullOrEmpty( name ) && name != "superuser.delegated" && SuperuserKey.IsValid( "native." + name );

	public static JsonArray ForPlayer( SuperuserRankResolver ranks, string id, List<string> names )
	{
		var result = new JsonArray();
		var admin = ranks.Explain( id, "native.admin" ).IsAllowed;
		for ( var i = 0; i < names.Count && i < Maximum; i++ )
		{
			var name = names[i];
			if ( admin || ranks.Explain( id, "native." + name ).IsAllowed ) result.Add( JsonValue.Create( name ) );
		}
		return result;
	}
}
