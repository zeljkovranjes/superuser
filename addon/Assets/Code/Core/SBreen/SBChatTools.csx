/// <summary>Pure chat, command-text and text-wrapping helpers. Single-pass bounded scans on scalars only.</summary>
public static class SBChatTools
{
	public static SBValue Call( string name, List<SBValue> args )
	{
		foreach ( var arg in args )
			if ( arg.Text.Length > SBVm.MaximumText ) throw new Exception( "Text exceeds 4096 characters." );
		if ( name.StartsWith( "cmdtext." ) ) return SBChatToolsCmd.Call( name, args );
		if ( name.StartsWith( "wrap." ) ) return SBChatToolsWrap.Call( name, args );
		return Chat( name, args );
	}

	public static long Integer( SBValue value )
	{
		if ( value.Kind != "int" || !SuperuserArgumentParser.IsInteger( value.Text ) ) throw new Exception( "Expected an integer." );
		var number = SuperuserArgumentParser.ReadInteger( value.Text );
		if ( Math.Abs( number ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Integer out of range." );
		return number;
	}

	public static int Range( SBValue value, int min, int max )
	{
		var number = Integer( value );
		if ( number < min || number > max ) throw new Exception( "Value out of range (" + min + " to " + max + ")." );
		return (int)number;
	}

	public static bool Flag( SBValue value )
	{
		if ( value.Kind != "bool" || (value.Text != "true" && value.Text != "false") ) throw new Exception( "Expected a boolean." );
		return value.Text == "true";
	}

	public static void CheckLength( int length )
	{
		if ( length > SBVm.MaximumText ) throw new Exception( "Text cannot exceed 4096 characters." );
	}

	public static string ClipSafe( string text, int limit )
	{
		if ( limit <= 0 || text.Length == 0 ) return "";
		if ( text.Length <= limit ) return text;
		var end = limit;
		if ( char.IsHighSurrogate( text[end - 1] ) ) end--;
		return text.Substring( 0, end );
	}

	public static bool HiddenChar( char c )
	{
		return c < ' ' || (c >= 127 && c <= 159) || c == 1564 || (c >= 8203 && c <= 8207)
			|| (c >= 8232 && c <= 8238) || (c >= 8288 && c <= 8303) || c == 65279;
	}

	static SBValue Chat( string name, List<SBValue> args )
	{
		var text = args[0].Text;
		switch ( name )
		{
			case "chattext.clean":
				var limit = args.Count > 1 ? Range( args[1], 0, SBChatText.MaxText ) : SBChatText.MaxText;
				return SBDataValue.Text( SBChatText.Clean( text, limit ) );
			case "chattext.sanitize_lines":
				var maxBreaks = args.Count > 1 ? Range( args[1], 0, 16 ) : 5;
				return SBDataValue.Text( SanitizeLines( text, maxBreaks ) );
			case "chattext.is_command":
				var cmdPrefixes = args.Count > 1 ? PrefixSet( args[1].Text, 8 ) : "!/";
				var trimmedCmd = text.TrimStart();
				return SBDataValue.Bool( trimmedCmd.Length >= 2 && cmdPrefixes.IndexOf( trimmedCmd[0] ) >= 0 && !char.IsWhiteSpace( trimmedCmd[1] ) );
			case "chattext.is_whisper_like":
				return SBDataValue.Bool( SBChatText.PrivateCommand( text.TrimStart() ) );
			case "chattext.channel_prefix":
				var trimmedCh = text.TrimStart();
				if ( trimmedCh.Length >= 2 && SBChatText.Prefix( trimmedCh.Substring( 0, 1 ) ) && !char.IsWhiteSpace( trimmedCh[1] ) )
					return SBDataValue.Text( trimmedCh.Substring( 0, 1 ) );
				return SBDataValue.Text( "" );
			case "chattext.strip_prefix":
				var stripPrefixes = args.Count > 1 ? PrefixSet( args[1].Text, 32 ) : "!/@#$%&*+-.:;=?^_|~";
				var trimmedStrip = text.Trim();
				if ( trimmedStrip.Length > 0 && stripPrefixes.IndexOf( trimmedStrip[0] ) >= 0 )
					return SBDataValue.Text( trimmedStrip.Substring( 1 ).TrimStart() );
				return SBDataValue.Text( trimmedStrip );
			case "chattext.mentions":
				return Mentions( text, null );
			case "chattext.mention_count":
				return Mentions( text, "" );
			case "chattext.has_mention":
				return Mentions( text, args[1].Text );
			case "chattext.emote_count":
				return Emotes( text, false );
			case "chattext.expand_emotes":
				return Emotes( text, true );
			case "chattext.strip_tags":
				return SBDataValue.Text( StripTags( text ) );
			case "chattext.visible_length":
				return SBDataValue.Int( VisibleLength( text ) );
			case "chattext.is_shouting":
				var minLetters = args.Count > 1 ? Range( args[1], 1, SBVm.MaximumText ) : 6;
				var percent = args.Count > 2 ? Range( args[2], 1, 100 ) : 70;
				return SBDataValue.Bool( IsShouting( text, minLetters, percent ) );
			case "chattext.repeated_words":
				return SBDataValue.Int( RepeatedWords( text ) );
			case "chattext.quote_line":
				var quoteMax = args.Count > 2 ? Range( args[2], 16, 256 ) : 88;
				return SBDataValue.Text( QuoteLine( text, args[1].Text, quoteMax ) );
			case "chattext.me_action":
				return SBDataValue.Text( MeAction( text, args[1].Text ) );
			case "chattext.say_split":
				var maxChunk = args.Count > 1 ? Range( args[1], 32, SBChatText.MaxText ) : 256;
				return SBDataValue.Text( SaySplit( text, maxChunk ) );
		}
		throw new Exception( "Unknown chat tool." );
	}

	static string PrefixSet( string value, int max )
	{
		if ( value.Length == 0 || value.Length > max || !SBDatasets.ValidText( value ) )
			throw new Exception( "Prefix set must be 1 to " + max + " valid characters." );
		foreach ( var c in value )
			if ( char.IsWhiteSpace( c ) || char.IsControl( c ) ) throw new Exception( "Prefix set cannot contain whitespace or control characters." );
		return value;
	}

	static string SanitizeLines( string text, int maxBreaks )
	{
		if ( text.Length == 0 ) return "";
		var output = new StringBuilder( Math.Min( text.Length, SBChatText.MaxText ) );
		var breaks = 0;
		for ( var i = 0; i < text.Length && output.Length < SBChatText.MaxText; i++ )
		{
			var c = text[i];
			if ( c == '\r' || c == '\n' )
			{
				if ( c == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ) i++;
				if ( breaks < maxBreaks ) { output.Append( '\n' ); breaks++; }
				else output.Append( ' ' );
				continue;
			}
			if ( char.IsSurrogate( c ) )
			{
				if ( i + 1 < text.Length && char.IsSurrogatePair( c, text[i + 1] ) )
				{
					if ( output.Length + 2 > SBChatText.MaxText ) break;
					output.Append( c ).Append( text[i + 1] );
					i++;
				}
				continue;
			}
			if ( HiddenChar( c ) ) continue;
			output.Append( c );
		}
		return output.ToString();
	}

	static bool IsMentionChar( char c ) => char.IsLetterOrDigit( c ) || c == '_' || c == '-';
	static bool IsBoundaryBefore( string text, int at ) => at == 0 || char.IsWhiteSpace( text[at - 1] ) || "([{\"'".IndexOf( text[at - 1] ) >= 0;

	static SBValue Mentions( string text, string target )
	{
		var finding = target is not null && target != "";
		var want = target;
		if ( finding )
		{
			if ( want.StartsWith( "@" ) ) want = want.Substring( 1 );
			if ( want.Length == 0 || want.Length > 32 ) return SBDataValue.Bool( false );
			foreach ( var c in want )
				if ( !IsMentionChar( c ) ) return SBDataValue.Bool( false );
		}
		var count = 0;
		List<string> list = target is null ? new List<string>() : null;
		HashSet<string> seen = target is null ? new HashSet<string>() : null;
		for ( var i = 0; i < text.Length; i++ )
		{
			if ( text[i] != '@' || !IsBoundaryBefore( text, i ) ) continue;
			var j = i + 1;
			while ( j < text.Length && IsMentionChar( text[j] ) && j - (i + 1) <= 32 ) j++;
			var len = j - (i + 1);
			if ( len >= 1 && len <= 32 )
			{
				if ( finding )
				{
					if ( len == want.Length && string.Compare( text, i + 1, want, 0, len, System.StringComparison.OrdinalIgnoreCase ) == 0 )
						return SBDataValue.Bool( true );
				}
				else if ( list is null ) count++;
				else
				{
					var handle = text.Substring( i + 1, len );
					if ( seen.Add( handle.ToLowerInvariant() ) && list.Count < SBVm.MaximumItems ) list.Add( handle );
				}
			}
			i = j - 1;
		}
		if ( finding ) return SBDataValue.Bool( false );
		if ( target is not null ) return SBDataValue.Int( count );
		return SBDataValue.Text( SBDatasets.Pack( list ) );
	}

	static bool IsEmoteCodeChar( char c ) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '+' || c == '-';

	static SBValue Emotes( string text, bool expand )
	{
		var count = 0;
		var copied = 0;
		StringBuilder output = null;
		for ( var i = 0; i < text.Length; i++ )
		{
			if ( text[i] == ':' && IsBoundaryBefore( text, i ) )
			{
				var j = i + 1;
				while ( j < text.Length && IsEmoteCodeChar( text[j] ) && j - (i + 1) <= 32 ) j++;
				var len = j - (i + 1);
				if ( len >= 1 && len <= 32 && j < text.Length && text[j] == ':'
					&& (j + 1 == text.Length || char.IsWhiteSpace( text[j + 1] ) || ")]}\"'.!?,;:".IndexOf( text[j + 1] ) >= 0) )
				{
					if ( !expand ) { count++; i = j; continue; }
					var glyph = SBEmotes.Glyph( text.Substring( i + 1, len ) );
					if ( glyph != "" )
					{
						output ??= new StringBuilder( text.Length );
						CheckLength( output.Length + (i - copied) + glyph.Length );
						output.Append( text, copied, i - copied ).Append( glyph );
						copied = j + 1;
						i = j;
						continue;
					}
				}
			}
			if ( !expand )
			{
				var eLen = SBEmotes.Length( text, i );
				if ( eLen > 0 ) { count++; i += eLen - 1; continue; }
				if ( char.IsSurrogatePair( text, i ) ) i++;
			}
		}
		if ( !expand ) return SBDataValue.Int( count );
		if ( output is null ) return SBDataValue.Text( text );
		CheckLength( output.Length + (text.Length - copied) );
		output.Append( text, copied, text.Length - copied );
		return SBDataValue.Text( output.ToString() );
	}

	static string StripTags( string text )
	{
		if ( !text.Contains( '[' ) && !text.Contains( '^' ) ) return text;
		var output = new StringBuilder( text.Length );
		var copied = 0;
		for ( var i = 0; i < text.Length; )
		{
			var c = text[i];
			if ( (c == '[' || c == '^') && i + 1 < text.Length && text[i + 1] == c )
			{
				output.Append( text, copied, i - copied ).Append( c );
				i += 2;
				copied = i;
				continue;
			}
			if ( c == '^' && i + 1 < text.Length && text[i + 1] >= '0' && text[i + 1] <= '9' )
			{
				output.Append( text, copied, i - copied );
				i += 2;
				copied = i;
				continue;
			}
			if ( c == '[' )
			{
				var end = text.IndexOf( ']', i + 1 );
				if ( end > i + 1 && end - i <= 192 )
				{
					var inner = text.Substring( i + 1, end - i - 1 ).Trim();
					var valid = inner != "" && !inner.Contains( "[" ) && (inner[0] == '/'
						? (inner == "/" || SBTextEffects.Find( inner.Substring( 1 ) ) is not null)
						: SBTextSpan.Parse( inner, 0 ) is not null);
					if ( valid )
					{
						output.Append( text, copied, i - copied );
						i = end + 1;
						copied = i;
						continue;
					}
				}
			}
			i++;
		}
		if ( copied == 0 ) return text;
		output.Append( text, copied, text.Length - copied );
		return output.ToString();
	}

	static int VisibleLength( string text )
	{
		var count = 0;
		for ( var i = 0; i < text.Length; i++ )
		{
			var c = text[i];
			if ( char.IsSurrogate( c ) )
			{
				if ( i + 1 < text.Length && char.IsSurrogatePair( c, text[i + 1] ) ) { count++; i++; }
				continue;
			}
			if ( HiddenChar( c ) ) continue;
			count++;
		}
		return count;
	}

	static bool IsShouting( string text, int minLetters, int percent )
	{
		var upper = 0;
		var lower = 0;
		for ( var i = 0; i < text.Length; i++ )
		{
			if ( char.IsUpper( text, i ) ) upper++;
			else if ( char.IsLower( text, i ) ) lower++;
			if ( char.IsSurrogatePair( text, i ) ) i++;
		}
		var letters = upper + lower;
		return letters >= minLetters && upper * 100 >= letters * percent;
	}

	static int RepeatedWords( string text )
	{
		var repeats = 0;
		var prevStart = -1;
		var prevLen = 0;
		var at = 0;
		while ( at < text.Length )
		{
			while ( at < text.Length && char.IsWhiteSpace( text[at] ) ) at++;
			if ( at == text.Length ) break;
			var start = at;
			while ( at < text.Length && !char.IsWhiteSpace( text[at] ) ) at++;
			var len = at - start;
			if ( prevStart >= 0 && len == prevLen && string.Compare( text, prevStart, text, start, len, System.StringComparison.OrdinalIgnoreCase ) == 0 )
				repeats++;
			prevStart = start;
			prevLen = len;
		}
		return repeats;
	}

	static string SingleLineClean( string text, int limit )
	{
		var flat = text.Replace( '\r', ' ' ).Replace( '\n', ' ' ).Replace( '\t', ' ' );
		return SBChatText.Clean( flat, limit ).Trim();
	}

	static string QuoteLine( string sender, string body, int maxLen )
	{
		var cleanBody = SingleLineClean( body, SBChatText.MaxText );
		if ( cleanBody == "" ) return "";
		var name = SingleLineClean( sender, 30 );
		if ( name == "" ) name = "Player";
		var excerpt = ClipSafe( cleanBody, maxLen );
		return name + ": " + excerpt + (cleanBody.Length > excerpt.Length ? "..." : "");
	}

	static string MeAction( string sender, string action )
	{
		var act = SingleLineClean( action, 960 );
		var start = 0;
		while ( start < act.Length && (act[start] == '*' || act[start] == '/' || char.IsWhiteSpace( act[start] )) ) start++;
		if ( start == act.Length ) return "";
		if ( start > 0 ) act = act.Substring( start );
		var name = SingleLineClean( sender, 48 );
		if ( name == "" ) name = "Player";
		return ClipSafe( "* " + name + " " + act, SBChatText.MaxText );
	}

	static string SaySplit( string text, int maxChunk )
	{
		var flat = SingleLineClean( text, SBVm.MaximumText );
		if ( flat == "" ) return "";
		var chunks = new List<string>();
		var line = new StringBuilder();
		var at = 0;
		while ( at < flat.Length )
		{
			while ( at < flat.Length && flat[at] == ' ' ) at++;
			if ( at == flat.Length ) break;
			var start = at;
			while ( at < flat.Length && flat[at] != ' ' ) at++;
			var len = at - start;
			if ( line.Length > 0 && line.Length + 1 + len > maxChunk )
			{
				chunks.Add( line.ToString() );
				if ( chunks.Count >= SBVm.MaximumItems ) throw new Exception( "Text exceeds 32 chat chunks." );
				line.Clear();
			}
			if ( len > maxChunk )
			{
				if ( line.Length > 0 )
				{
					chunks.Add( line.ToString() );
					if ( chunks.Count >= SBVm.MaximumItems ) throw new Exception( "Text exceeds 32 chat chunks." );
					line.Clear();
				}
				var pos = start;
				while ( pos < at )
				{
					var take = Math.Min( maxChunk, at - pos );
					if ( pos + take < at && char.IsHighSurrogate( flat[pos + take - 1] ) ) take--;
					if ( take == 0 ) throw new Exception( "Chunk width too small for surrogate pair." );
					if ( chunks.Count >= SBVm.MaximumItems ) throw new Exception( "Text exceeds 32 chat chunks." );
					chunks.Add( flat.Substring( pos, take ) );
					pos += take;
				}
				continue;
			}
			if ( line.Length > 0 ) line.Append( ' ' );
			line.Append( flat, start, len );
		}
		if ( line.Length > 0 )
		{
			if ( chunks.Count >= SBVm.MaximumItems ) throw new Exception( "Text exceeds 32 chat chunks." );
			chunks.Add( line.ToString() );
		}
		return SBDatasets.Pack( chunks );
	}
}
