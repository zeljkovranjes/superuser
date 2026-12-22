/// <summary>
/// Reads which class in a mounted script derives from a base, without running it. The engine hides a type's source file
/// from scripts, so this is how Superuser links an addon's class to the file, and the file to its Workshop item.
/// Comments and strings are skipped. It never decides what may run: a class it can't place has an unknown package.
/// </summary>
public static class SuperuserAddonSource
{
	const string Declaration = "class";
	const int MaximumWords = 200000;

	/// <summary>The classes in <paramref name="source"/> that name <paramref name="baseName"/> as their base.</summary>
	public static List<string> Derived( string source, string baseName )
	{
		var found = new List<string>();
		// Cheap for the hundreds of files that have nothing to do with Superuser
		if ( string.IsNullOrEmpty( source ) || !source.Contains( baseName ) ) return found;
		var words = Words( source );
		for ( int i = 0; i + 3 < words.Count; i++ )
			if ( words[i] == Declaration && words[i + 2] == ":" && words[i + 3] == baseName && !found.Contains( words[i + 1] ) ) found.Add( words[i + 1] );
		return found;
	}

	/// <summary>The events in <see cref="Protections"/> that a script handles: when the addon can't be asked in time, these are refused.</summary>
	public static List<string> Protects( string source )
	{
		var words = Words( source ?? "" );
		var found = new List<string>();
		foreach ( var hook in Protections.Split( ',' ) ) if ( words.Contains( hook ) ) found.Add( hook );
		return found;
	}

	public const string Protections = "OnDamage,OnDamageEvent,OnPlayerEvent,OnSpawn,OnTool,OnPhysgunGrab,OnCarry,OnChat";

	/// <summary>Whether a call is one of them. What a player does in the game goes by its own name, such as prop_spawn.</summary>
	public static bool IsProtection( string hook ) => !hook.StartsWith( "On" ) || Protections.Contains( hook );

	/// <summary>The number ApiVersion() returns in the source; 0 when it isn't written as a plain number.</summary>
	public static int Api( string source )
	{
		if ( string.IsNullOrEmpty( source ) || !source.Contains( "ApiVersion" ) ) return 0;
		var words = Words( source );
		for ( int i = 0; i + 1 < words.Count; i++ )
		{
			if ( words[i] != "ApiVersion" ) continue;
			for ( int j = i + 1; j < words.Count && j < i + 8; j++ )
				if ( SuperuserArgumentParser.IsNumber( words[j] ) ) return (int)Math.Clamp( SuperuserArgumentParser.ReadNumber( words[j] ), 0, 9999 );
		}
		return 0;
	}

	/// <summary>
	/// The Workshop item a file on disk belongs to: the number after workshop/content/&lt;app&gt;/. "" for anything else
	/// (a project open in the editor, a script added while the server runs).
	/// </summary>
	public static string Workshop( string fullPath )
	{
		if ( string.IsNullOrEmpty( fullPath ) ) return "";
		var parts = fullPath.Replace( '\\', '/' ).Split( '/' );
		for ( int i = 0; i + 4 < parts.Length; i++ )
			if ( parts[i].ToLowerInvariant() == "workshop" && parts[i + 1].ToLowerInvariant() == "content" && Digits( parts[i + 2] ) && Digits( parts[i + 3] ) ) return parts[i + 3];
		return "";
	}

	/// <summary>The folder an addon is mounted from: the full path without the path inside the addon. "" when they don't match.</summary>
	public static string Root( string fullPath, string path )
	{
		if ( string.IsNullOrEmpty( fullPath ) || string.IsNullOrEmpty( path ) ) return "";
		var full = fullPath.Replace( '\\', '/' );
		var inside = path.Replace( '\\', '/' );
		if ( inside.StartsWith( "/" ) ) inside = inside.Substring( 1 );
		if ( full.Length <= inside.Length || full.Substring( full.Length - inside.Length ).ToLowerInvariant() != inside.ToLowerInvariant() ) return "";
		return full.Substring( 0, full.Length - inside.Length ).ToLowerInvariant();
	}

	static bool Digits( string text )
	{
		if ( text.Length == 0 || text.Length > 20 ) return false;
		foreach ( var c in text ) if ( c < '0' || c > '9' ) return false;
		return true;
	}

	// Names, numbers and single punctuation marks, in order
	static List<string> Words( string source )
	{
		var words = new List<string>();
		var i = 0;
		while ( i < source.Length && words.Count < MaximumWords )
		{
			var c = source[i];
			if ( c == '/' && i + 1 < source.Length && source[i + 1] == '/' )
			{
				i = source.IndexOf( '\n', i );
				if ( i < 0 ) break;
			}
			else if ( c == '/' && i + 1 < source.Length && source[i + 1] == '*' )
			{
				i = source.IndexOf( "*/", i + 2 );
				if ( i < 0 ) break;
				i += 2;
			}
			else if ( c == '"' ) i = Text( source, i );
			else if ( c == '\'' )
			{
				i += i + 1 < source.Length && source[i + 1] == '\\' ? 3 : 2;
				while ( i < source.Length && source[i] != '\'' && source[i] != '\n' ) i++;
				i++;
			}
			else if ( char.IsLetterOrDigit( c ) || c == '_' )
			{
				var start = i;
				while ( i < source.Length && (char.IsLetterOrDigit( source[i] ) || source[i] == '_') ) i++;
				words.Add( source.Substring( start, i - start ) );
			}
			else
			{
				if ( !char.IsWhiteSpace( c ) ) words.Add( c.ToString() );
				i++;
			}
		}
		return words;
	}

	// Past a string that starts at i: """raw""", @"verbatim" (also $@"…") or "ordinary"
	static int Text( string source, int i )
	{
		if ( i + 2 < source.Length && source[i + 1] == '"' && source[i + 2] == '"' )
		{
			var end = source.IndexOf( "\"\"\"", i + 3 );
			return end < 0 ? source.Length : end + 3;
		}
		var verbatim = i > 0 && source[i - 1] == '@' || i > 1 && source[i - 1] == '$' && source[i - 2] == '@';
		i++;
		while ( i < source.Length )
		{
			if ( source[i] == '\\' && !verbatim ) { i += 2; continue; }
			if ( source[i] != '"' ) { i++; continue; }
			if ( !verbatim || i + 1 >= source.Length || source[i + 1] != '"' ) return i + 1;
			i += 2;
		}
		return source.Length;
	}
}
