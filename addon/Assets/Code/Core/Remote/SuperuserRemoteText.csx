/// <summary>
/// Text on the wire, engine-free: UTF-8, base64url without padding, hex, JSON string escapes and pieces. The engine
/// overrides the virtual parts with its native encoders (much faster on big batches); these are the reference the
/// tests hold both to. Every member is public: a derived script class can't reach a base's private ones.
/// </summary>
public class SuperuserRemoteText
{
	public const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
	public const string Digits = "0123456789abcdef";

	/// <summary>The UTF-8 bytes of <paramref name="text"/> (a lone surrogate becomes U+FFFD).</summary>
	public virtual byte[] Utf8( string text )
	{
		text = text ?? "";
		var bytes = new byte[(int)ByteCount( text )];
		var at = 0;
		for ( var i = 0; i < text.Length; i++ )
		{
			int c = text[i];
			if ( c < 0x80 )
			{
				bytes[at++] = (byte)c;
				continue;
			}
			if ( c < 0x800 )
			{
				bytes[at++] = (byte)(0xC0 | (c >> 6));
				bytes[at++] = (byte)(0x80 | (c & 0x3F));
				continue;
			}
			if ( c >= 0xD800 && c <= 0xDBFF && i + 1 < text.Length && text[i + 1] >= 0xDC00 && text[i + 1] <= 0xDFFF )
			{
				int point = 0x10000 + ((c - 0xD800) << 10) + (text[i + 1] - 0xDC00);
				i++;
				bytes[at++] = (byte)(0xF0 | (point >> 18));
				bytes[at++] = (byte)(0x80 | ((point >> 12) & 0x3F));
				bytes[at++] = (byte)(0x80 | ((point >> 6) & 0x3F));
				bytes[at++] = (byte)(0x80 | (point & 0x3F));
				continue;
			}
			if ( c >= 0xD800 && c <= 0xDFFF ) c = 0xFFFD;
			bytes[at++] = (byte)(0xE0 | (c >> 12));
			bytes[at++] = (byte)(0x80 | ((c >> 6) & 0x3F));
			bytes[at++] = (byte)(0x80 | (c & 0x3F));
		}
		return bytes;
	}

	/// <summary>How many UTF-8 bytes <paramref name="text"/> takes.</summary>
	public virtual long ByteCount( string text )
	{
		text = text ?? "";
		long length = 0;
		for ( var i = 0; i < text.Length; i++ )
		{
			int c = text[i];
			if ( c < 0x80 ) length += 1;
			else if ( c < 0x800 ) length += 2;
			else if ( c >= 0xD800 && c <= 0xDBFF && i + 1 < text.Length && text[i + 1] >= 0xDC00 && text[i + 1] <= 0xDFFF )
			{
				length += 4;
				i++;
			}
			else length += 3;
		}
		return length;
	}

	/// <summary>Text from <paramref name="count"/> UTF-8 bytes from <paramref name="start"/>; null when they aren't UTF-8.</summary>
	public virtual string FromUtf8( byte[] bytes, int start, int count )
	{
		if ( bytes is null || start < 0 || count < 0 || start + count > bytes.Length ) return null;
		var text = new StringBuilder();
		var end = start + count;
		var i = start;
		while ( i < end )
		{
			int b = bytes[i];
			if ( b < 0x80 )
			{
				text.Append( (char)b );
				i++;
				continue;
			}
			int need = b >= 0xF0 ? 3 : b >= 0xE0 ? 2 : b >= 0xC0 ? 1 : -1;
			if ( need < 0 || b >= 0xF8 || i + need >= end ) return null;
			int point = b & (0x3F >> need);
			for ( var k = 1; k <= need; k++ )
			{
				int next = bytes[i + k];
				if ( (next & 0xC0) != 0x80 ) return null;
				point = (point << 6) | (next & 0x3F);
			}
			i += need + 1;
			if ( point >= 0x10000 )
			{
				point -= 0x10000;
				text.Append( (char)(0xD800 + (point >> 10)) );
				text.Append( (char)(0xDC00 + (point & 0x3FF)) );
			}
			else text.Append( (char)point );
		}
		return text.ToString();
	}

	/// <summary><paramref name="bytes"/> as base64url without padding.</summary>
	public virtual string Base64Url( byte[] bytes )
	{
		var text = new StringBuilder();
		var alphabet = Alphabet;
		var i = 0;
		for ( ; i + 2 < bytes.Length; i += 3 )
		{
			int n = (bytes[i] << 16) | (bytes[i + 1] << 8) | bytes[i + 2];
			text.Append( alphabet[n >> 18] );
			text.Append( alphabet[(n >> 12) & 63] );
			text.Append( alphabet[(n >> 6) & 63] );
			text.Append( alphabet[n & 63] );
		}
		if ( i < bytes.Length )
		{
			int n = bytes[i] << 16;
			if ( i + 1 < bytes.Length ) n |= bytes[i + 1] << 8;
			text.Append( alphabet[n >> 18] );
			text.Append( alphabet[(n >> 12) & 63] );
			if ( i + 1 < bytes.Length ) text.Append( alphabet[(n >> 6) & 63] );
		}
		return text.ToString();
	}

	/// <summary>Bytes from base64url <paramref name="text"/> without padding; null when it isn't base64url.</summary>
	public byte[] FromBase64Url( string text )
	{
		text = text ?? "";
		if ( text.Length % 4 == 1 ) return null;
		var alphabet = Alphabet;
		var bytes = new byte[text.Length * 3 / 4];
		var at = 0;
		var bits = 0;
		var held = 0;
		for ( var i = 0; i < text.Length; i++ )
		{
			var value = alphabet.IndexOf( text[i] );
			if ( value < 0 ) return null;
			held = ((held << 6) | value) & 0xFFFFFF;
			bits += 6;
			if ( bits < 8 ) continue;
			bits -= 8;
			bytes[at++] = (byte)((held >> bits) & 0xFF);
		}
		return bytes;
	}

	/// <summary>Base64url of <paramref name="text"/>'s UTF-8: how text travels in a request.</summary>
	public string Text64( string text ) => Base64Url( Utf8( text ) );

	/// <summary>True when every character is one base64url uses (what a parameter value may hold).</summary>
	public bool IsParameter( string text )
	{
		if ( text is null ) return false;
		var alphabet = Alphabet;
		for ( var i = 0; i < text.Length; i++ )
			if ( alphabet.IndexOf( text[i] ) < 0 ) return false;
		return true;
	}

	/// <summary>Lower-case hex of <paramref name="bytes"/>.</summary>
	public string Hex( byte[] bytes )
	{
		var digits = Digits;
		var text = new StringBuilder();
		for ( var i = 0; i < bytes.Length; i++ )
		{
			text.Append( digits[bytes[i] >> 4] );
			text.Append( digits[bytes[i] & 15] );
		}
		return text.ToString();
	}

	/// <summary>
	/// <paramref name="text"/> as a JSON string, quotes included. Only the quote, the backslash and control characters
	/// are escaped; everything else stays as it is (the batch format keeps UTF-8 as UTF-8). Native string calls only, so
	/// a body of 200 KB costs no script loop.
	/// </summary>
	public string Quote( string text )
	{
		var value = (text ?? "").Replace( "\\", "\\\\" ).Replace( "\"", "\\\"" ).Replace( "\n", "\\n" ).Replace( "\r", "\\r" ).Replace( "\t", "\\t" );
		for ( var c = 0; c < 32; c++ )
		{
			if ( c == 9 || c == 10 || c == 13 ) continue;
			var control = (char)c;
			if ( value.IndexOf( control ) < 0 ) continue;
			value = value.Replace( control.ToString(), "\\u00" + Digits[c >> 4] + Digits[c & 15] );
		}
		return "\"" + value + "\"";
	}

	/// <summary><paramref name="text"/> cut into pieces of <paramref name="size"/> characters (the last may be shorter); one empty piece for "".</summary>
	public List<string> Pieces( string text, int size )
	{
		var pieces = new List<string>();
		if ( text.Length == 0 ) pieces.Add( "" );
		for ( var at = 0; at < text.Length; at += size ) pieces.Add( text.Substring( at, Math.Min( size, text.Length - at ) ) );
		return pieces;
	}
}
