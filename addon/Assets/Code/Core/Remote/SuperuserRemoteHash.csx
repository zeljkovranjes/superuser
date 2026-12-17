/// <summary>
/// SHA-256 and HMAC-SHA256 (FIPS 180-4, RFC 2104) over bytes, engine-free: scripts have no
/// <c>System.Security.Cryptography</c>, and <see cref="SuperuserSha256"/> only takes short ASCII text. Remote storage
/// signs every request with them (<see cref="Sign"/>). 32-bit words live in <c>long</c>s masked to 32 bits. Taken
/// from Picasso's cloud hash. The block function is compiled whole on its first call (the exception filter below),
/// because a request piece of 6,000 characters is about a hundred blocks.
/// </summary>
public sealed class SuperuserRemoteHash
{
	const long Mask = 0xFFFFFFFFL;

	/// <summary>Always false: the filter that makes Breen compile <see cref="Blocks"/> whole.</summary>
	public static readonly bool Never = false;

	long[] _k = new long[]
	{
		0x428a2f98L, 0x71374491L, 0xb5c0fbcfL, 0xe9b5dba5L, 0x3956c25bL, 0x59f111f1L, 0x923f82a4L, 0xab1c5ed5L,
		0xd807aa98L, 0x12835b01L, 0x243185beL, 0x550c7dc3L, 0x72be5d74L, 0x80deb1feL, 0x9bdc06a7L, 0xc19bf174L,
		0xe49b69c1L, 0xefbe4786L, 0x0fc19dc6L, 0x240ca1ccL, 0x2de92c6fL, 0x4a7484aaL, 0x5cb0a9dcL, 0x76f988daL,
		0x983e5152L, 0xa831c66dL, 0xb00327c8L, 0xbf597fc7L, 0xc6e00bf3L, 0xd5a79147L, 0x06ca6351L, 0x14292967L,
		0x27b70a85L, 0x2e1b2138L, 0x4d2c6dfcL, 0x53380d13L, 0x650a7354L, 0x766a0abbL, 0x81c2c92eL, 0x92722c85L,
		0xa2bfe8a1L, 0xa81a664bL, 0xc24b8b70L, 0xc76c51a3L, 0xd192e819L, 0xd6990624L, 0xf40e3585L, 0x106aa070L,
		0x19a4c116L, 0x1e376c08L, 0x2748774cL, 0x34b0bcb5L, 0x391c0cb3L, 0x4ed8aa4aL, 0x5b9cca4fL, 0x682e6ff3L,
		0x748f82eeL, 0x78a5636fL, 0x84c87814L, 0x8cc70208L, 0x90befffaL, 0xa4506cebL, 0xbef9a3f7L, 0xc67178f2L
	};

	long[] _w = new long[64];
	long[] _h = new long[8];

	/// <summary>The SHA-256 digest of <paramref name="data"/> (32 bytes).</summary>
	public byte[] Sha256( byte[] data )
	{
		var h = _h;
		h[0] = 0x6a09e667L;
		h[1] = 0xbb67ae85L;
		h[2] = 0x3c6ef372L;
		h[3] = 0xa54ff53aL;
		h[4] = 0x510e527fL;
		h[5] = 0x9b05688cL;
		h[6] = 0x1f83d9abL;
		h[7] = 0x5be0cd19L;
		Blocks( data, h, _w, _k );
		var digest = new byte[32];
		for ( var i = 0; i < 8; i++ )
		{
			digest[i * 4] = (byte)((h[i] >> 24) & 0xFF);
			digest[i * 4 + 1] = (byte)((h[i] >> 16) & 0xFF);
			digest[i * 4 + 2] = (byte)((h[i] >> 8) & 0xFF);
			digest[i * 4 + 3] = (byte)(h[i] & 0xFF);
		}
		return digest;
	}

	// The message, 0x80, zeros and its length in bits, a 64-byte block at a time, into h
	static void Blocks( byte[] data, long[] h, long[] w, long[] k )
	{
		try { } catch ( Exception ) when ( SuperuserRemoteHash.Never ) { }
		var length = data.Length;
		var total = ((length + 8) / 64 + 1) * 64;
		for ( var block = 0; block < total; block += 64 )
		{
			for ( var t = 0; t < 16; t++ )
			{
				long word = 0;
				for ( var b = 0; b < 4; b++ )
				{
					var at = block + t * 4 + b;
					long value = at < length ? data[at] : at == length ? 0x80 : 0;
					if ( at >= total - 8 ) value = ((long)length * 8 >> ((total - 1 - at) * 8)) & 0xFF;
					word = (word << 8) | value;
				}
				w[t] = word;
			}
			for ( var t = 16; t < 64; t++ )
			{
				var x = w[t - 15];
				var y = w[t - 2];
				var s0 = (((x >> 7) | (x << 25)) ^ ((x >> 18) | (x << 14)) ^ (x >> 3)) & 0xFFFFFFFFL;
				var s1 = (((y >> 17) | (y << 15)) ^ ((y >> 19) | (y << 13)) ^ (y >> 10)) & 0xFFFFFFFFL;
				w[t] = (w[t - 16] + s0 + w[t - 7] + s1) & 0xFFFFFFFFL;
			}
			long a = h[0], b2 = h[1], c = h[2], d = h[3], e = h[4], f = h[5], g = h[6], hh = h[7];
			for ( var t = 0; t < 64; t++ )
			{
				var s1 = (((e >> 6) | (e << 26)) ^ ((e >> 11) | (e << 21)) ^ ((e >> 25) | (e << 7))) & 0xFFFFFFFFL;
				var choose = (e & f) ^ (~e & 0xFFFFFFFFL & g);
				var t1 = (hh + s1 + choose + k[t] + w[t]) & 0xFFFFFFFFL;
				var s0 = (((a >> 2) | (a << 30)) ^ ((a >> 13) | (a << 19)) ^ ((a >> 22) | (a << 10))) & 0xFFFFFFFFL;
				var t2 = (s0 + ((a & b2) ^ (a & c) ^ (b2 & c))) & 0xFFFFFFFFL;
				hh = g;
				g = f;
				f = e;
				e = (d + t1) & 0xFFFFFFFFL;
				d = c;
				c = b2;
				b2 = a;
				a = (t1 + t2) & 0xFFFFFFFFL;
			}
			h[0] = (h[0] + a) & 0xFFFFFFFFL;
			h[1] = (h[1] + b2) & 0xFFFFFFFFL;
			h[2] = (h[2] + c) & 0xFFFFFFFFL;
			h[3] = (h[3] + d) & 0xFFFFFFFFL;
			h[4] = (h[4] + e) & 0xFFFFFFFFL;
			h[5] = (h[5] + f) & 0xFFFFFFFFL;
			h[6] = (h[6] + g) & 0xFFFFFFFFL;
			h[7] = (h[7] + hh) & 0xFFFFFFFFL;
		}
	}

	/// <summary>HMAC-SHA256 of <paramref name="message"/> with <paramref name="key"/> (32 bytes).</summary>
	public byte[] Hmac( byte[] key, byte[] message )
	{
		if ( key.Length > 64 ) key = Sha256( key );
		var inner = new byte[64 + message.Length];
		var outer = new byte[64 + 32];
		for ( var i = 0; i < 64; i++ )
		{
			int k = i < key.Length ? key[i] : 0;
			inner[i] = (byte)(k ^ 0x36);
			outer[i] = (byte)(k ^ 0x5c);
		}
		for ( var i = 0; i < message.Length; i++ ) inner[64 + i] = message[i];
		var innerDigest = Sha256( inner );
		for ( var i = 0; i < 32; i++ ) outer[64 + i] = innerDigest[i];
		return Sha256( outer );
	}

	/// <summary>
	/// The query a request goes out with: <paramref name="query"/> (its parameters, URL-safe already), the nonce and the
	/// time, then <c>sig</c>, the lowercase hex HMAC of <c>{op}?{everything before &amp;sig=}</c> keyed with the access
	/// key's UTF-8 bytes. The key itself never appears in it.
	/// </summary>
	public string Signed( SuperuserRemoteText text, byte[] key, string op, string query, string nonce, long time )
	{
		var unsigned = (string.IsNullOrEmpty( query ) ? "" : query + "&") + "n=" + nonce + "&t=" + time;
		return unsigned + "&sig=" + text.Hex( Hmac( key, text.Utf8( op + "?" + unsigned ) ) );
	}
}
