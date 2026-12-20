/// <summary>Only plain scalars cross into the VM. A roster index selects an existing handle, never a supplied ID.</summary>
public static class SBDataValue
{
	public static SBValue Bool( bool value ) => new SBValue( "bool", value ? "true" : "false" );
	public static SBValue Int( long value ) => new SBValue( "int", SuperuserArgumentParser.Whole( value ) );
	public static SBValue Number( double value ) => new SBValue( "number", SuperuserArgumentParser.Format( value ) );
	public static SBValue Text( string value ) => new SBValue( "string", value );

	public static string Handle( SBValue value )
	{
		if ( value.Kind != "player" || !SuperuserSteamId.IsValid( value.Text ) ) throw new Exception( "Player handle required." );
		return value.Text;
	}

	public static SBValue At( List<string> roster, SBValue index )
	{
		if ( index.Kind != "int" ) throw new Exception( "Expected a player index." );
		var position = SuperuserArgumentParser.ReadInteger( index.Text );
		if ( position < 0 || position >= roster.Count ) throw new Exception( "Player index outside this handler's roster." );
		return new SBValue( "player", roster[(int)position] );
	}

	public static SBValue PlayerKey( string prefix, SBValue player )
	{
		// Reserve a separator and all 20 possible decimal digits, independent of who joined.
		if ( prefix.Length > 27 || !SuperuserKey.IsValid( prefix ) ) throw new Exception( "Use a valid key prefix of 1 to 27 characters." );
		return Text( prefix + "_" + Handle( player ) );
	}

	public static bool LocalPermission( SBProgram program, string key ) => key.StartsWith( program.Id + "." ) && program.Permissions.Contains( key );

	public static long TimePlayed( SuperuserSeenPlayer record, long now, bool total )
	{
		if ( record is null ) return 0;
		var session = record.Since > 0 && now > record.Since ? now - record.Since : 0L;
		// Saved playtime is a long, while VM integers have a smaller magnitude limit.
		return total ? Math.Min( record.Playtime, (long)SuperuserArgumentParser.MaximumMagnitude - session ) + session : session;
	}

	// Only public display names. Never turn a scene path, connection string, link or markup into a label.
	public static SBValue Label( string value )
	{
		var label = SBChatText.Clean( value, 128 ).Trim();
		if ( label.Contains( '/' ) || label.Contains( '\\' ) || label.Contains( '@' ) || label.Contains( '=' ) || label.Contains( '?' )
			|| label.Contains( '<' ) || label.Contains( '>' ) || label.IndexOf( "www.", System.StringComparison.OrdinalIgnoreCase ) >= 0
			|| SBLexer.HasIdentity( label ) ) return Text( "" );
		var dots = 0;
		for ( int i = 0; i < label.Length; i++ )
		{
			var c = label[i];
			if ( c == ':' && (i + 1 == label.Length || label[i + 1] != ' ') ) return Text( "" );
			if ( c >= '0' && c <= '9' ) continue;
			if ( c == '.' && i > 0 && i + 1 < label.Length && char.IsDigit( label[i - 1] ) && char.IsDigit( label[i + 1] ) )
			{
				if ( ++dots == 3 ) return Text( "" );
			}
			else dots = 0;
		}
		return Text( label );
	}
}
