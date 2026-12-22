/// <summary>Chat data is literal text, never rich label markup. A message budget includes hidden copy/hover payloads.</summary>
public static class SBChatText
{
	public const int MaxSegments = 32;
	public const int MaxText = 1024;
	public const int MaxGradient = 128;
	public const int MaxPacket = 16384;
	public const string StyleKeys = "color,bg,from,to,hover,clickCopy,bold,italic";

	public static bool Command( string text ) => text.Length == 0 || text[0] == '/' || text[0] == '!';

	public static string Muted( string reason )
	{
		var note = Clean( reason, SuperuserModerationRecord.MaximumReasonLength ).Trim();
		return note == "" || note == "No reason given." ? "You have been muted" : "You have been muted. Reason: " + note;
	}

	// A route claimed by this router is suppressed on the native relay. Other suppressions and recipient
	// filters belong to the game. They must not enter either the public log or the script pipeline.
	public static bool Available( bool held, bool suppressed, bool filtered ) => !filtered && held == suppressed;

	public static bool Public( string raw, string channel, string permission )
	{
		var text = raw.Trim();
		return permission == "" && !Command( text ) && (text[0] != '@' || channel != "" );
	}

	public static string Body( SBValue segments )
	{
		var text = new StringBuilder();
		foreach ( var piece in segments.Items )
		{
			var kind = Field( piece, "type" );
			if ( kind != "avatar" && kind != "timestamp" ) text.Append( piece.Text );
		}
		return text.ToString();
	}

	public static string QuoteExcerpt( string name, string body )
	{
		var text = body.Trim();
		if ( text.Length == 0 ) return "";
		text = text.Replace( '\n', ' ' ).Replace( '\r', ' ' );
		var excerpt = Clean( text, 88 );
		return Clean( name, 30 ) + ": " + excerpt + (text.Length > excerpt.Length ? "..." : "");
	}

	// Adding a reply header before a command, staff shortcut or channel selector would make it public.
	public static bool CanQuote( string text )
	{
		var body = text.TrimStart();
		return !Command( body ) && !Prefix( body.Substring( 0, 1 ) );
	}

	public static bool PrivateCommand( string text )
	{
		if ( text.Length < 3 || !Command( text ) ) return false;
		var at = 1;
		while ( at < text.Length && char.IsWhiteSpace( text[at] ) ) at++;
		var end = at;
		while ( end < text.Length && !char.IsWhiteSpace( text[end] ) ) end++;
		var command = text.Substring( at, end - at ).ToLowerInvariant();
		// A disabled or missing module must not turn a qualified private command into public chat.
		return command.Contains( "." ) || command == "pm" || command == "dm" || command == "whisper"
			|| command == "asay" || command == "report" || command == "reports";
	}
	public static bool Prefix( string prefix ) => prefix is not null && prefix.Length == 1 && "@#$%&*+-.:;=?^_|~".Contains( prefix );
	// A space explicitly addresses a channel, even when the body is only punctuation.
	// Without that delimiter, keep smileys such as :) as ordinary text.
	public static bool Shortcut( string text, HashSet<string> claimed )
	{
		if ( text.Length < 2 || !claimed.Contains( text.Substring( 0, 1 ) ) ) return false;
		if ( char.IsWhiteSpace( text[1] ) ) return true;
		for ( int i = 1; i < text.Length; i++ ) if ( char.IsLetterOrDigit( text[i] ) || char.IsSurrogate( text[i] ) ) return true;
		return false;
	}

	public static void Remember( SBDesignMetadata metadata, SBDesign before, SBDesign published )
	{
		if ( before is null ) return;
		var retired = metadata.Get( "retired" );
		for ( int i = 0; i < SBChatLayout.MaxChannels; i++ )
		{
			var key = "route." + i + ".";
			var prefix = before.Get( key + "prefix" );
			if ( Prefix( prefix ) && before.Get( key + "name" ) != "" && !retired.Contains( prefix ) ) retired.Add( prefix );
		}
		for ( int i = 0; i < SBChatLayout.MaxChannels; i++ )
		{
			var key = "route." + i + ".";
			if ( published.Get( key + "name" ) != "" ) retired.Remove( published.Get( key + "prefix" ) );
		}
		while ( retired.Count > 32 ) retired.RemoveAt( 0 );
		metadata.Set( "retired", retired );
	}
	public static bool Channel( string name ) => SuperuserKey.IsValid( name ) && name.Length <= 20 && !name.Contains( "." )
		&& name != "all" && name != "system" && name != "public" && name != "private";

	// The platform strips control characters. Use a visible Markdown escape only in message bodies,
	// never before channel detection, or in commands. Do not decode arbitrary controls or markup.
	public static string ForRelay( string text )
	{
		if ( string.IsNullOrEmpty( text ) || Command( text.TrimStart() ) ) return text;
		return Message( text, MaxText ).Replace( "\\", "\\\\" ).Replace( "\n", "\\n" );
	}

	public static string FromRelay( string text )
	{
		if ( string.IsNullOrEmpty( text ) || !text.Contains( '\\' ) ) return text;
		var body = new StringBuilder();
		for ( var i = 0; i < text.Length; i++ )
		{
			if ( text[i] == '\\' && i + 1 < text.Length && (text[i + 1] == '\\' || text[i + 1] == 'n') )
				body.Append( text[++i] == 'n' ? '\n' : '\\' );
			else body.Append( text[i] );
		}
		return Message( body.ToString(), MaxText );
	}

	public static string Message( string text, int maximum )
	{
		if ( string.IsNullOrEmpty( text ) || !text.Contains( '\n' ) && !text.Contains( '\r' ) ) return Clean( text, maximum );
		if ( text.Length > maximum ) text = text.Substring( 0, maximum );
		var body = new StringBuilder();
		var start = 0;
		var breaks = 0;
		for ( var i = 0; i <= text.Length; i++ )
		{
			if ( i < text.Length && text[i] != '\n' && text[i] != '\r' ) continue;
			if ( i > start ) body.Append( Clean( text.Substring( start, i - start ), maximum ) );
			if ( i == text.Length ) break;
			body.Append( breaks++ < 5 ? '\n' : ' ' );
			if ( text[i] == '\r' && i + 1 < text.Length && text[i + 1] == '\n' ) i++;
			start = i + 1;
		}
		return body.ToString();
	}

	// Strip line breaks, directional overrides, hidden controls and unpaired surrogates. Don't mutate the audit text.
	public static string Clean( string text, int maximum )
	{
		if ( string.IsNullOrEmpty( text ) ) return "";
		var end = Math.Min( text.Length, maximum );
		StringBuilder clean = null;
		int start = 0;
		for ( int i = 0; i < end; i++ )
		{
			var c = text[i];
			if ( char.IsSurrogate( c ) && i + 1 < end && char.IsSurrogatePair( c, text[i + 1] ) ) { i++; continue; }
			if ( c >= ' ' && (c < 127 || c > 159) && c != 1564 && (c < 8203 || c > 8207) && (c < 8232 || c > 8238)
				&& (c < 8288 || c > 8303) && c != 65279 && !char.IsSurrogate( c ) ) continue;
			clean ??= new StringBuilder();
			clean.Append( text, start, i - start );
			start = i + 1;
		}
		if ( clean is null ) return end == text.Length ? text : text.Substring( 0, end );
		clean.Append( text, start, end - start );
		return clean.ToString();
	}

	public static string Field( SBValue piece, string name ) => piece.Fields is not null && piece.Fields.ContainsKey( name ) ? piece.Fields[name].Text : "";

	public static SBValue Segment( string kind, string text, Dictionary<string, SBValue> named )
	{
		if ( text.Length > MaxText ) throw new Exception( "Chat text exceeds 1024 characters." );
		var result = new SBValue( "segment", kind == "span" ? Message( text, MaxText ) : Clean( text, kind == "badge" ? 48 : MaxText ) );
		result.Fields = new Dictionary<string, SBValue>();
		result.Fields["type"] = new SBValue( "string", kind );
		if ( named is null ) return result;
		foreach ( var key in named.Keys )
		{
			var value = named[key].Text;
			if ( key == "bold" || key == "italic" )
			{
				if ( value == "true" ) result.Fields[key] = named[key];
			}
			else if ( key == "hover" || key == "clickCopy" ) result.Fields[key] = new SBValue( "string", Clean( value, key == "hover" ? 128 : 256 ) );
			else if ( (key == "color" || key == "bg" || key == "from" || key == "to") && SBChatLayout.Color( value ) ) result.Fields[key] = named[key];
		}
		if ( kind == "gradient" && (SuperuserPrefixColor.ParseHex( Field( result, "from" ) ) < 0 || SuperuserPrefixColor.ParseHex( Field( result, "to" ) ) < 0) )
			throw new Exception( "A gradient needs hex colors for from and to." );
		return result;
	}

	// A leading hex swatch is permission-gated. Keep internal breaks, not blank rows left by stripped controls.
	public static SBValue Typed( string text, bool color )
	{
		text = Message( text, MaxText ).TrimEnd( '\n' );
		if ( !color || text.Length < 9 || text[0] != '#' || text[7] != ' ' ) return Plain( text );
		var hex = text.Substring( 0, 7 );
		if ( SuperuserPrefixColor.ParseHex( hex ) < 0 ) return Plain( text );
		var pieces = Plain( text.Substring( 8 ) );
		pieces.Items[0].Fields["color"] = new SBValue( "string", hex );
		return pieces;
	}

	public static SBValue Plain( string text )
	{
		var value = new SBValue( "array", "" );
		value.Items = new List<SBValue> { Segment( "span", text, null ) };
		return value;
	}

	// The VM has already flattened composition arrays. Never trust a nested or executable value in display data.
	public static SBValue Validate( SBValue value, string sender )
	{
		if ( value.Kind == "string" ) return Plain( value.Text );
		if ( value.Kind != "array" || value.Items is null || value.Items.Count == 0 || value.Items.Count > MaxSegments )
			throw new Exception( "Provide 1–32 chat segments." );
		int length = 0;
		int gradient = 0;
		int avatars = 0;
		foreach ( var piece in value.Items )
		{
			if ( piece.Kind != "segment" ) throw new Exception( "Use chat.span for text in a segment array." );
			var kind = Field( piece, "type" );
			if ( kind == "avatar" )
			{
				avatars++;
				if ( avatars > 1 || !SuperuserSteamId.IsValid( piece.Text ) || (sender != "" && piece.Text != sender) )
					throw new Exception( "Only the sender's avatar may appear on a player message." );
			}
			else if ( kind == "gradient" ) gradient += piece.Text.Length;
			else if ( kind != "span" && kind != "timestamp" && kind != "badge" ) throw new Exception( "Invalid chat segment." );
			length += piece.Text.Length + Field( piece, "hover" ).Length + Field( piece, "clickCopy" ).Length;
			if ( length > MaxText || gradient > MaxGradient ) throw new Exception( "Chat allows 1024 characters, including at most 128 gradient characters." );
		}
		return value;
	}

	public static string Clock( string format, DateTime time )
	{
		if ( format == "HH:mm:ss" || format == "HH:mm" || format == "hh:mm tt" || format == "HH:mm:ss UTC" )
			return format == "HH:mm:ss UTC" ? time.ToString( "HH:mm:ss" ) + " UTC" : time.ToString( format );
		return time.ToString( "HH:mm" );
	}

	public static JsonArray Pack( SBValue segments )
	{
		var array = new JsonArray();
		foreach ( var piece in segments.Items )
		{
			var json = new JsonObject();
			json["text"] = JsonValue.Create( piece.Text );
			foreach ( var key in piece.Fields.Keys ) json[key] = JsonValue.Create( piece.Fields[key].Text );
			array.Add( json );
		}
		return array;
	}

	public static SBValue Read( JsonObject root, string sender )
	{
		var array = SuperuserJson.Array( root, "segments", MaxSegments, "chat" );
		var result = new SBValue( "array", "" );
		result.Items = new List<SBValue>();
		var keys = StyleKeys.Split( ',' );
		for ( int i = 0; i < array.Count; i++ )
		{
			var item = SuperuserJson.Item( array, i, "chat" );
			var named = new Dictionary<string, SBValue>();
			foreach ( var key in keys )
				if ( item.ContainsKey( key ) ) named[key] = new SBValue( "string", SuperuserJson.Text( item, key, 256, "chat" ) );
			result.Items.Add( Segment( SuperuserJson.Text( item, "type", 16, "chat" ), SuperuserJson.Text( item, "text", MaxText, "chat" ), named ) );
		}
		return Validate( result, sender );
	}
}
