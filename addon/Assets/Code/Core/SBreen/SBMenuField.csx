/// <summary>Positive scalar projection: a direct, named game property, never an object graph or network metadata.</summary>
public static class SBMenuField
{
	public static bool Allowed( string name )
	{
		if ( string.IsNullOrEmpty( name ) || name.Length > 64 || name[0] == '_' ) return false;
		for ( int i = 0; i < name.Length; i++ )
		{
			var c = name[i];
			if ( c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c == '_' || i > 0 && c >= '0' && c <= '9' ) continue;
			return false;
		}
		// Split PascalCase, acronyms and underscore-delimited words without matching "ip" inside "Equipment".
		var start = 0;
		for ( int i = 0; i <= name.Length; i++ )
		{
			var separator = i == name.Length || name[i] == '_' || char.IsDigit( name[i] );
			if ( !separator && (i == start || !char.IsUpper( name[i] ) || !char.IsLower( name[i - 1] ) && (i + 1 == name.Length || !char.IsLower( name[i + 1] ))) ) continue;
			if ( i > start && i - start <= 4 )
			{
				var word = name.Substring( start, i - start ).ToLowerInvariant();
				if ( word == "ip" || word == "host" || word == "port" || word == "key" || word == "pin" ) return false;
			}
			start = separator ? i + 1 : i;
		}
		var lower = name.ToLowerInvariant();
		var key = lower.Replace( "_", "" );
		if ( key.Contains( "apikey" ) || name == lower && key.EndsWith( "ip" ) ) return false;
		return !key.StartsWith( "sb" ) && !key.StartsWith( "superuser" ) && !key.Contains( "connection" ) && !key.Contains( "network" )
			&& !key.Contains( "address" ) && !key.Contains( "endpoint" ) && !key.Contains( "steam" ) && !key.Contains( "owner" ) && !key.Contains( "account" )
			&& !key.Contains( "password" ) && !key.Contains( "private" ) && !key.Contains( "token" ) && !key.Contains( "secret" ) && !key.Contains( "auth" )
			&& !key.Contains( "cookie" ) && !key.Contains( "session" ) && !key.Contains( "guid" ) && !key.Contains( "email" ) && !key.Contains( "url" )
			&& !key.Contains( "client" ) && !key.Contains( "passphrase" ) && !key.Contains( "pincode" ) && !key.Contains( "rcon" );
	}

	public static string Scalar( JsonNode value )
	{
		if ( value is not JsonValue scalar ) return null;
		var raw = scalar.ToJsonString();
		if ( raw == "true" || raw == "false" ) return raw;
		if ( raw.StartsWith( "\"" ) )
		{
			var text = scalar.GetValue<string>();
			if ( text == "" ) return "";
			if ( !SBHudPacket.Plain( text, 80 ) || text.Contains( "." ) || text.Contains( ":" ) || text.Contains( "/" ) || text.Contains( "@" ) ) return null;
			var digits = 0;
			foreach ( var c in text )
			{
				if ( char.IsDigit( c ) && ++digits >= 9 ) return null;
				if ( !char.IsLetterOrDigit( c ) && c != '-' && c != '_' && c != ' ' && c != ',' ) return null;
			}
			return text;
		}
		if ( raw.Length > 24 || !SuperuserArgumentParser.IsNumber( raw ) ) return null;
		var n = SuperuserArgumentParser.ReadNumber( raw );
		return double.IsFinite( n ) && Math.Abs( n ) <= 1000000000.0 ? raw : null;
	}
}
