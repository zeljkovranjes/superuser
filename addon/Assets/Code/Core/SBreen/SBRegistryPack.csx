/// <summary>
/// lz1: the Worker decodes one bounded 4 KiB-window stream, then hashes and compiles the restored UTF-8.
/// Every group starts with up to eight flags (low bit first). Zero is a literal, one a big-endian
/// ((distance - 1) << 4) | (length - 3) copy, with overlap. One candidate per input position, no chain search.
/// PNG answers are already deflated by the Worker; clients never decode an author-provided compressed stream.
/// </summary>
public static class SBRegistryPack
{
	public static byte[] Smaller( byte[] source )
	{
		if ( source.Length < 32 ) return null;
		var output = new byte[source.Length];
		var count = Compress( source, output, new int[4096] );
		// Include the codec switch in the URL; don't send more than the plain wire format.
		if ( count == 0 || (count * 4 + 2) / 3 + 6 >= (source.Length * 4 + 2) / 3 ) return null;
		var result = new byte[count];
		for ( var i = 0; i < count; i++ ) result[i] = output[i];
		return result;
	}

	static int Compress( byte[] source, byte[] output, int[] last )
	{
		try { } catch ( Exception ) when ( SuperuserRemoteHash.Never ) { }
		var at = 0;
		var used = 0;
		while ( at < source.Length )
		{
			if ( used >= output.Length ) return 0;
			var flags = used++;
			for ( var bit = 0; bit < 8 && at < source.Length; bit++ )
			{
				if ( used + 1 >= output.Length ) return 0;
				var length = 0;
				var distance = 0;
				if ( at + 2 < source.Length )
				{
					var key = ((source[at] * 251 + source[at + 1]) * 251 + source[at + 2]) & 4095;
					var previous = last[key] - 1;
					last[key] = at + 1;
					distance = at - previous;
					if ( previous >= 0 && distance <= 4096 )
						while ( length < 18 && at + length < source.Length && source[previous + length] == source[at + length] ) length++;
				}
				if ( length < 3 ) output[used++] = source[at++];
				else
				{
					var word = ((distance - 1) << 4) | (length - 3);
					output[flags] = (byte)(output[flags] | (1 << bit));
					output[used++] = (byte)(word >> 8);
					output[used++] = (byte)(word & 255);
					at += length;
				}
			}
		}
		return used;
	}
}
