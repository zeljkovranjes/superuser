/// <summary>Names only. No grants, membership, online players, vanished identities or role hierarchy.</summary>
public sealed class SBWorkbenchChoices
{
	public List<string> Roles;
	public List<string> Titles;
	public List<string> Permissions;

	public static bool Selector( string kind ) => kind == "role" || kind == "permission" || kind == "player" || kind == "target";

	public static string Encode( Dictionary<string, string> roles, List<string> permissions )
	{
		var ids = new JsonArray();
		var titles = new JsonArray();
		var keys = new JsonArray();
		foreach ( var id in roles.Keys )
		{
			ids.Add( JsonValue.Create( id ) );
			titles.Add( JsonValue.Create( roles[id] ) );
		}
		foreach ( var key in permissions ) keys.Add( JsonValue.Create( key ) );
		var packet = new JsonObject();
		packet["op"] = JsonValue.Create( "choices" );
		packet["roles"] = ids;
		packet["titles"] = titles;
		packet["keys"] = keys;
		return packet.ToJsonString();
	}

	public SBWorkbenchChoices( JsonObject packet )
	{
		Roles = SuperuserJson.Texts( packet, "roles", SuperuserRanks.MaximumGroups + 1, SuperuserKey.MaximumLength, "roles" );
		Titles = SuperuserJson.Texts( packet, "titles", SuperuserRanks.MaximumGroups + 1, SuperuserKey.MaximumLength, "roles" );
		Permissions = SuperuserJson.Texts( packet, "keys", SuperuserRankResolver.MaximumPermissions, SuperuserKey.MaximumLength, "permissions" );
		if ( Roles.Count != Titles.Count ) throw new Exception( "Incomplete list of role names." );
		foreach ( var key in Roles ) if ( !SuperuserKey.IsValid( key ) ) throw new Exception( "Unknown role key." );
		foreach ( var name in Titles ) if ( !SBWorkbenchRules.Text( name, SuperuserKey.MaximumLength, false ) ) throw new Exception( "Invalid role name." );
		foreach ( var key in Permissions ) if ( !SuperuserKey.IsValid( key ) ) throw new Exception( "Invalid permission key." );
	}
}
