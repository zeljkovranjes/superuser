/// <summary>Names of commands, arguments and permissions: lowercase dotted keys such as `players.ban`.</summary>
public static class SuperuserKey
{
	public const int MaximumLength = 96;
	// Module IDs and local verbs are independently limited to 48 characters. Only their separator can take a command past 96.
	public const int MaximumCommandLength = 97;
	public static bool IsCommand( string name ) => IsValid( name ) || (name is not null && name.Length == MaximumCommandLength
		&& name[48] == '.' && name.IndexOf( '.' ) == 48 && name.LastIndexOf( '.' ) == 48
		&& IsValid( name.Substring( 0, 48 ) ) && IsValid( name.Substring( 49 ) ));

	/// <summary>True when every dot-separated segment starts with a-z and holds only a-z, 0-9, `_` or `-`.</summary>
	public static bool IsValid( string key )
	{
		if ( string.IsNullOrEmpty( key ) || key.Length > MaximumLength ) return false;
		var segmentStart = true;
		foreach ( var character in key )
		{
			if ( character == '.' && !segmentStart )
			{
				segmentStart = true;
				continue;
			}

			var letter = character >= 'a' && character <= 'z';
			var other = (character >= '0' && character <= '9') || character == '_' || character == '-';
			if ( !letter && (segmentStart || !other) ) return false;
			segmentStart = false;
		}

		return !segmentStart;
	}
}
