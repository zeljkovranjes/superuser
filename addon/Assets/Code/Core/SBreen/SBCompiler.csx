/// <summary>Projects, registry sources and the host share one grammar and byte limit.</summary>
public static class SBCompiler
{
	public const int MaximumBytes = 96 * 1024;
	public const int MaximumFiles = 16;
	public const int MaximumDiagnostics = 16;

	// Keep historical grants and stored data out of newly authored modules, even if their original
	// owner is no longer installed. Core selectors and the runtime's own namespaces are reserved too.
	const string Reserved = ",areas,better-hud,broadcasts,canticheat,chat,gameplay,localization,maps,motd,native,performance,"
		+ "playercommands,spromote,stime,votes,chatbox,scoreboard,sbreen,admin,superuser,audit,"
		+ "evasion,moderation,alerts,network,picasso,chimerapets,chimera-pets,chimera,";

	public static bool LegalId( string id ) => SBParser.IsId( id ) && !Reserved.Contains( "," + id + "," );

	public static int Bytes( string text )
	{
		if ( text is null ) throw new Exception( "1:1: Missing source." );
		var bytes = 0;
		for ( var i = 0; i < text.Length; i++ )
		{
			int c = text[i];
			if ( c == 0 || (c >= 0xD800 && c <= 0xDFFF) )
			{
				if ( c >= 0xD800 && c <= 0xDBFF && i + 1 < text.Length && char.IsLowSurrogate( text[i + 1] ) )
				{
					i++;
					bytes += 4;
					continue;
				}
				var line = 1;
				var start = 0;
				for ( var j = 0; j < i; j++ )
					if ( text[j] == '\n' )
					{
						line++;
						start = j + 1;
					}
				throw new Exception( line + ":" + (i - start + 1) + ": NUL and unpaired surrogates are forbidden." );
			}
			bytes += c < 128 ? 1 : c < 2048 ? 2 : 3;
		}
		return bytes;
	}

	static void CheckSize( string source )
	{
		if ( source is null || source.Length > MaximumBytes || Bytes( source ) > MaximumBytes )
			throw new Exception( "1:1: A module must fit in 96 KiB of UTF-8, including file separators." );
	}

	static List<string> Paths( Dictionary<string, string> files )
	{
		if ( files is null || !files.ContainsKey( "main.sbreen" ) || files.Count > MaximumFiles )
			throw new Exception( "1:1: A project needs main.sbreen and at most fifteen other files." );
		var names = new List<string> { "main.sbreen" };
		foreach ( var name in files.Keys )
		{
			if ( name == "main.sbreen" ) continue;
			if ( name.Length < 8 || name.Length > 47 || !name.EndsWith( ".sbreen" ) || !SBParser.IsId( name.Substring( 0, name.Length - 7 ) ) )
				throw new Exception( "1:1: Use a lowercase filename of up to 40 letters, digits, underscores or hyphens followed by .sbreen." );
			var at = names.Count;
			while ( at > 1 && string.CompareOrdinal( name, names[at - 1] ) < 0 ) at--;
			names.Insert( at, name );
		}
		return names;
	}

	static string Combine( Dictionary<string, string> files, List<string> paths )
	{
		var length = paths.Count - 1;
		var sources = new List<string>();
		foreach ( var path in paths )
		{
			var source = files[path];
			if ( source is null || source.Length > MaximumBytes - length )
				throw new Exception( "1:1: A project is missing source or exceeds 96 KiB." );
			length += source.Length;
			sources.Add( source );
		}
		var joined = sources.Count == 1 ? sources[0] : string.Join( "\n", sources );
		CheckSize( joined );
		var offset = 0;
		for ( int i = 0; i < sources.Count - 1; i++ )
		{
			var open = SBLexer.OpenComment( sources[i] );
			if ( open >= 0 )
			{
				var line = 1;
				var start = 0;
				for ( int p = 0; p < offset + open; p++ ) if ( joined[p] == '\n' ) { line++; start = p + 1; }
				throw new Exception( line + ":" + (offset + open - start + 1) + ": Close the block comment in the same file." );
			}
			offset += sources[i].Length + 1;
		}
		return joined;
	}

	public static string Join( Dictionary<string, string> files ) => Combine( files, Paths( files ) );

	public static SBProgram Compile( string source )
	{
		CheckSize( source );
		return new SBParser( source, null ).Parse();
	}

	public static List<string> Signatures() => SBCatalog.Signatures();

	// A single edit, including transposed neighbours. Linear per candidate and bounded by
	// identifier length: typo diagnostics must stay cheap even on a file full of errors.
	public static bool Typo( string word, string key )
	{
		if ( Math.Abs( word.Length - key.Length ) > 1 || word.Length < 2 ) return false;
		var at = 0;
		var n = Math.Min( word.Length, key.Length );
		while ( at < n && word[at] == key[at] ) at++;
		if ( at == n ) return true;
		if ( key.Length == word.Length )
		{
			if ( at + 1 < n && key[at] == word[at + 1] && key[at + 1] == word[at] ) at++;
			at++;
		}
		for ( int i = at; i < n; i++ )
			if ( key[i + key.Length - n] != word[i + word.Length - n] ) return false;
		return true;
	}

	public static string Suggest( string name, string context )
	{
		foreach ( SBSpec spec in SBCatalog.All() )
		{
			if ( context == "call" ? spec.Context == "event" || spec.Context == "view" : spec.Context != context ) continue;
			if ( Typo( name, spec.Name ) ) return " Did you mean " + spec.Name + "?";
		}
		return "";
	}

	public static string Similar( string name, IEnumerable<string> keys )
	{
		foreach ( var key in keys ) if ( Typo( name, key ) ) return " Did you mean " + key + "?";
		return "";
	}

	public static SBResult Project( Dictionary<string, string> files, Dictionary<string, SBStudioTokens> cache = null )
	{
		var result = new SBResult();
		List<string> paths = null;
		try
		{
			paths = Paths( files );
			var source = Combine( files, paths );
			result.Program = new SBParser( source, result, files, paths, cache ).Parse();
		}
		catch ( Exception error )
		{
			Report( result, "error", error.Message );
		}

		if ( result.Diagnostics.Count == 0 ) return result;
		// Every inserted separator contributes one line, even after a trailing newline.
		var starts = new List<int>();
		var next = 1;
		if ( paths is not null )
		{
			foreach ( var path in paths )
			{
				starts.Add( next );
				var source = files[path];
				if ( source is null || source.Length > MaximumBytes ) break;
				foreach ( var c in source ) if ( c == '\n' ) next++;
				next++;
			}
		}
		foreach ( var item in result.Diagnostics )
		{
			if ( item.Severity == "error" ) result.Program = null;
			for ( var i = starts.Count - 1; i >= 0; i-- )
			{
				if ( starts[i] > item.Line ) continue;
				item.File = paths[i];
				item.Line -= starts[i] - 1;
				break;
			}
		}
		return result;
	}

	public static void Report( SBResult result, string severity, string message )
	{
		if ( result is null )
		{
			if ( severity == "error" ) throw new Exception( message );
			return;
		}
		// Warnings must not occupy the last slot: never return a partial program after an error.
		if ( result.Diagnostics.Count >= MaximumDiagnostics || (severity == "warning" && result.Diagnostics.Count >= MaximumDiagnostics - 1) ) return;
		var diagnostic = new SBDiagnostic { Line = 1, Column = 1, Message = message, Severity = severity };
		var a = message.IndexOf( ':' );
		var b = message.IndexOf( ": " );
		if ( a > 0 && a <= 5 && b > a + 1 && b <= a + 6 )
		{
			var line = message.Substring( 0, a );
			var column = message.Substring( a + 1, b - a - 1 );
			if ( SuperuserSteamId.IsDigits( line ) && SuperuserSteamId.IsDigits( column ) )
			{
				diagnostic.Line = (int)SuperuserArgumentParser.ReadInteger( line );
				diagnostic.Column = (int)SuperuserArgumentParser.ReadInteger( column );
				diagnostic.Message = message.Substring( b + 2 );
			}
		}
		result.Diagnostics.Add( diagnostic );
	}
}
