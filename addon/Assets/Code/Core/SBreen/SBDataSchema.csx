public sealed class SBDataSchema
{
	public Dictionary<string, SBDataField> Player = new Dictionary<string, SBDataField>();
	public Dictionary<string, SBDataField> Server = new Dictionary<string, SBDataField>();
	public Dictionary<string, Dictionary<string, SBDataField>> Tables = new Dictionary<string, Dictionary<string, SBDataField>>();
	public bool Any => Player.Count > 0 || Server.Count > 0 || Tables.Count > 0;

	public SBDataField Field( string scope, string name )
	{
		var fields = scope == "player" ? Player : scope == "server" ? Server : Tables.ContainsKey( scope ) ? Tables[scope] : null;
		return fields is not null && fields.ContainsKey( name ) ? fields[name] : null;
	}

	public bool Visible( string scope, string name )
	{
		if ( scope != "player" && scope != "server" ) return false;
		var field = Field( scope, name );
		return field is not null && !string.IsNullOrEmpty( field.Audience ) && field.Audience != "none";
	}
}
