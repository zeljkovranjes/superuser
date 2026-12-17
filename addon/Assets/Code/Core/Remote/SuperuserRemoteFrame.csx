/// <summary>
/// An answer's picture: exactly <see cref="Width"/> pixels a row; the red, green and blue of each pixel, row after row,
/// are bytes: a 4-byte big-endian length, that many bytes of UTF-8 JSON, then zeros. At most <see cref="MaximumBytes"/>
/// bytes of JSON, so at most <see cref="MaximumRows"/> rows. Every bound is checked before anything is allocated for
/// an answer: a picture of another size, or a length that doesn't fit, is no answer.
/// </summary>
public static class SuperuserRemoteFrame
{
	public static readonly int Width = 256;
	public static readonly int MaximumBytes = 2097152;
	/// <summary>Rows that can hold the largest answer and its length: 2,731.</summary>
	public static readonly int MaximumRows = (2097152 + 4 + 256 * 3 - 1) / (256 * 3);

	/// <summary>Whether a picture of this size may be an answer (never decoded otherwise).</summary>
	public static bool Fits( int width, int height ) => width == 256 && height > 0 && height <= MaximumRows;

	/// <summary>
	/// The JSON length the first four bytes give, or -1 when it is over <see cref="MaximumBytes"/> or doesn't fit in
	/// <paramref name="pixels"/> pixels after the length itself.
	/// </summary>
	public static long Length( int b0, int b1, int b2, int b3, long pixels )
	{
		long length = ((long)(b0 & 0xFF) << 24) | ((long)(b1 & 0xFF) << 16) | ((long)(b2 & 0xFF) << 8) | (long)(b3 & 0xFF);
		if ( length > MaximumBytes || 4 + length > pixels * 3 ) return -1;
		return length;
	}

	/// <summary>
	/// The text <paramref name="data"/> (the pixels' bytes, red, green, blue each) holds; null when it holds none. The
	/// length is checked against the data before the text is made.
	/// </summary>
	public static string Unframe( byte[] data, SuperuserRemoteText text )
	{
		if ( data is null || data.Length < 4 ) return null;
		var length = Length( data[0], data[1], data[2], data[3], data.Length / 3 );
		if ( length < 0 || length > data.Length - 4 ) return null;
		return text.FromUtf8( data, 4, (int)length );
	}

	/// <summary>The data bytes of a picture holding <paramref name="json"/>, whole rows (the service's side, for tests).</summary>
	public static byte[] Frame( string json, SuperuserRemoteText text )
	{
		var body = text.Utf8( json );
		var row = 256 * 3;
		var rows = Math.Max( 1, (4 + body.Length + row - 1) / row );
		var data = new byte[rows * row];
		data[0] = (byte)((body.Length >> 24) & 0xFF);
		data[1] = (byte)((body.Length >> 16) & 0xFF);
		data[2] = (byte)((body.Length >> 8) & 0xFF);
		data[3] = (byte)(body.Length & 0xFF);
		for ( var i = 0; i < body.Length; i++ ) data[4 + i] = body[i];
		return data;
	}
}
