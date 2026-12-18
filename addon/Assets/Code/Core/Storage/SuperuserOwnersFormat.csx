/// <summary>
/// The owners file's data (kind "owners", schema 1): {"owners":["7656…"]}, kept in A/B copies like every kind and
/// imported from a hand-written <see cref="SuperuserStoragePaths.OwnersImport"/>. The host of a listen server is an
/// owner without being listed.
/// </summary>
public static class SuperuserOwnersFormat
{
	public const string Kind = "owners";
	public const int Schema = 1;

	public static JsonObject Write( SuperuserOwners owners )
	{
		var data = new JsonObject();
		data["owners"] = SuperuserJson.TextArray( owners.Ids() );
		if ( owners.ClaimedBy != "" ) data["claimedBy"] = JsonValue.Create( owners.ClaimedBy );
		return data;
	}

	public static SuperuserOwners Read( JsonObject data )
	{
		SuperuserJson.Fields( data, data.ContainsKey( "claimedBy" ) ? "owners,claimedBy" : "owners", "owners" );
		var owners = new SuperuserOwners();
		foreach ( var id in SuperuserJson.Texts( data, "owners", SuperuserOwners.MaximumOwners, SuperuserKey.MaximumLength, "owners" ) )
		{
			if ( owners.Contains( id ) ) throw new Exception( $"owners: {id} is listed twice." );
			owners.Add( id );
		}

		if ( data.ContainsKey( "claimedBy" ) ) owners.Claim( SuperuserJson.Text( data, "claimedBy", SuperuserKey.MaximumLength, "owners" ) );
		return owners;
	}
}
