/// <summary>Decode once, after tokenization. Decoded text is never fed back to the tag scanner.</summary>
public static class SBHtmlEntities
{
	public static string Escape( string source, bool lines )
	{
		StringBuilder result = null;
		var start = 0;
		var size = source.Length;
		for ( var i = 0; i < source.Length; i++ )
		{
			var c = source[i];
			var value = "";
			if ( c == '&' ) value = "&amp;";
			else if ( c == '<' ) value = "&lt;";
			else if ( c == '>' ) value = "&gt;";
			else if ( c == '"' ) value = "&quot;";
			else if ( c == '\'' ) value = "&#39;";
			else if ( lines && (c == '\r' || c == '\n') ) value = "<br>";
			else continue;
			var pair = lines && c == '\r' && i + 1 < source.Length && source[i + 1] == '\n';
			size += value.Length - (pair ? 2 : 1);
			if ( size > SBVm.MaximumText ) throw new Exception( "Escaped HTML exceeds 4096 characters." );
			result ??= new StringBuilder();
			result.Append( source, start, i - start ).Append( value );
			if ( pair ) i++;
			start = i + 1;
		}
		return result is null ? source : result.Append( source, start, source.Length - start ).ToString();
	}

	public static string Decode( string source )
	{
		StringBuilder result = null;
		var start = 0;
		for ( var i = 0; i < source.Length; i++ )
		{
			if ( source[i] != '&' ) continue;
			var end = i + 1;
			while ( end < source.Length && end - i <= 10 && (source[end] == '#' || char.IsAsciiLetterOrDigit( source[end] )) ) end++;
			if ( end == source.Length || source[end] != ';' || end == i + 1 ) continue;
			var value = Value( source, i + 1, end );
			if ( value < 0 ) continue;
			result ??= new StringBuilder();
			result.Append( source, start, i - start );
			if ( value <= 65535 ) result.Append( (char)value );
			else
			{
				value -= 65536;
				result.Append( (char)(55296 + (value >> 10)) ).Append( (char)(56320 + (value & 1023)) );
			}
			i = end;
			start = i + 1;
		}
		return result is null ? source : result.Append( source, start, source.Length - start ).ToString();
	}

	static int Value( string source, int start, int end )
	{
		if ( source[start] != '#' )
		{
			switch ( source.Substring( start, end - start ) )
			{
				case "amp": return 38;
				case "lt": return 60;
				case "gt": return 62;
				case "quot": return 34;
				case "apos": return 39;
				case "nbsp": return 160;
				case "copy": return 169;
				case "reg": return 174;
				case "ndash": return 8211;
				case "mdash": return 8212;
				case "bull": return 8226;
				case "hellip": return 8230;
			}
			return -1;
		}
		start++;
		var hex = start < end && (source[start] == 'x' || source[start] == 'X');
		if ( hex ) start++;
		var number = 0;
		for ( var i = start; i < end; i++ )
		{
			var c = source[i];
			int digit;
			if ( c >= '0' && c <= '9' ) digit = c - '0';
			else if ( hex && c >= 'a' && c <= 'f' ) digit = 10 + c - 'a';
			else if ( hex && c >= 'A' && c <= 'F' ) digit = 10 + c - 'A';
			else return -1;
			number = number * (hex ? 16 : 10) + digit;
			if ( number > 1114111 ) return -1;
		}
		return number == 0 || number >= 55296 && number <= 57343 ? -1 : number;
	}
}
