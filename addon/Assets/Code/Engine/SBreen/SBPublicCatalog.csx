/// <summary>Keys, not sample values. Delivered solely to the live consumer lease.</summary>
public static class SBPublicCatalog
{
	public static Dictionary<string, string> Choices( SBGuiLocal reader ) => reader?.Authority()?.Choices ?? new Dictionary<string, string>();

	public static string Label( string key )
	{
		switch ( key )
		{
			case "id": return "Steam ID";
			case "prefix": return "Styled prefix";
			case "prefixTitle": return "Prefix text";
			case "prefixName": return "Prefix name";
			case "styledName": return "Styled player name";
			case "styledLabel": return "Prefix and name";
			case "role": return "Role ID";
			case "roles": return "Roles";
			case "rank": return "Rank title";
			case "maxHealth": return "Maximum health";
			case "reserve": return "Spare ammo";
			case "buddy": return "Is my buddy";
			case "playtime": return "Play time";
		}
		var at = Math.Max( key.LastIndexOf( '.' ), key.LastIndexOf( ':' ) );
		var text = key.Substring( at + 1 ).Replace( '_', ' ' );
		if ( text == "" ) return key;
		var result = new StringBuilder();
		result.Append( text.Substring( 0, 1 ).ToUpperInvariant() );
		for ( int i = 1; i < text.Length && result.Length < 63; i++ )
		{
			if ( char.IsUpper( text[i] ) && char.IsLower( text[i - 1] ) ) result.Append( ' ' );
			result.Append( text[i] );
		}
		if ( at > 0 ) result.Append( " (" ).Append( key.Substring( 0, at ) ).Append( ')' );
		return result.ToString();
	}

	public static Dictionary<string, string> Read( string packet )
	{
		var keys = new Dictionary<string, string>();
		if ( packet.Length <= SBPublicView.Size )
			foreach ( var key in packet.Substring( 1 ).Split( '\n' ) )
				if ( key != "" && key.Length <= 129 && keys.Count < 128 ) keys[key] = Label( key );
		return keys;
	}

	public static string Packet( SBPublicSamples samples, SuperuserHostState state, string viewer )
	{
		var text = new StringBuilder();
		text.Append( "?name\nid\nrank\nrole\nroles\nprefix\nprefixTitle\nprefixName\nstyledName\nstyledLabel\nplaytime\nping" );
		foreach ( var key in samples.Game.PublicKeys() ) text.Append( '\n' ).Append( key );
		foreach ( var key in samples.Catalog.Keys )
		{
			var gate = samples.Catalog[key];
			if ( gate is null || gate != "" && !state.Has( viewer, gate ) ) continue;
			if ( text.Length + key.Length + 1 > SBPublicView.Size ) break;
			text.Append( '\n' ).Append( key );
		}
		return text.ToString();
	}
}
