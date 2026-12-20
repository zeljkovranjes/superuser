/// <summary>Only canonical numeric tokens and fixed-width digests may reach the private outbox.</summary>
public sealed class SBTrainingWire
{
	SuperuserRemoteHash _hash = new SuperuserRemoteHash();
	SuperuserRemoteText _text;
	byte[] _salt;
	string _map;
	string _mode;

	public SBTrainingWire( SuperuserRemoteText text, string salt, string map, string mode )
	{
		if ( !Hex( salt, 64 ) ) throw new Exception( "Missing pseudonym key." );
		_text = text;
		_salt = text.Utf8( salt );
		_map = map == "" ? "" : Tag( "map", map );
		_mode = mode == "" ? "" : Tag( "mode", mode );
	}

	// Only a live local verifier may issue a grant. The IPC proof binds every field, including
	// the enrollment scope and the exact registry revision. No Worker credential enters the game.
	public static bool Accepts( SuperuserRemoteText text, string secret, JsonObject grant, long now, bool registry, string module, string version, string build, string source )
	{
		if ( !registry || !Hex( secret, 64 ) || !Hex( source, 64 ) || !SBRegistryWire.Version( version ) || !SBRegistryWire.Version( build ) ) return false;
		var stamp = grant["stamp"].GetValue<long>();
		var expires = grant["expires"].GetValue<long>();
		var epoch = grant["epoch"].GetValue<string>();
		var scope = grant["scope"].GetValue<string>();
		var salt = grant["salt"].GetValue<string>();
		if ( stamp > now || stamp <= now - 3000 || expires <= now || !Hex( epoch, 32 ) || !Hex( scope, 64 ) || !Hex( salt, 64 ) ) return false;
		if ( grant["module"].GetValue<string>() != module || grant["source"].GetValue<string>() != source
			|| grant["version"].GetValue<string>() != version || grant["build"].GetValue<string>() != build ) return false;
		var body = "grant-v1\n" + module + "\n" + version + "\n" + build + "\n" + source + "\n" + scope + "\n" + epoch + "\n" + salt + "\n" + stamp + "\n" + expires;
		var hash = new SuperuserRemoteHash();
		return text.Hex( hash.Hmac( text.Utf8( secret ), text.Utf8( body ) ) ) == grant["proof"].GetValue<string>();
	}

	public static bool Hex( string value, int length )
	{
		if ( value is null || value.Length != length ) return false;
		foreach ( var c in value ) if ( "0123456789abcdef".IndexOf( c ) < 0 ) return false;
		return true;
	}

	string Tag( string kind, string value ) => _text.Hex( _hash.Hmac( _salt, _text.Utf8( kind + "\n" + value ) ) );

	// Validate the entire token before reusing it as JSON. In particular, reject exponents,
	// leading zeroes, non-finite numbers and long strings of digits that could be account IDs.
	static bool Scalar( string s, bool moment = false )
	{
		if ( s.Length == 0 || s.Length > (moment ? 30 : 24) ) return false;
		var i = s[0] == '-' ? 1 : 0;
		var start = i;
		while ( i < s.Length && s[i] >= '0' && s[i] <= '9' ) i++;
		if ( i == start || i - start > (moment ? 16 : 9) || (i - start > 1 && s[start] == '0') ) return false;
		if ( i < s.Length )
		{
			if ( s[i++] != '.' || i == s.Length || s.Length - i > 12 ) return false;
			while ( i < s.Length )
			{
				if ( s[i] < '0' || s[i] > '9' ) return false;
				i++;
			}
		}
		return Math.Abs( SuperuserArgumentParser.ReadNumber( s ) ) <= (moment ? 1e15 : 1e8);
	}

	static int Width( string csv, int hashes, int limit, bool profile = false )
	{
		var fields = csv.Split( ',' );
		if ( fields.Length <= hashes || fields.Length > limit ) return 0;
		for ( int i = 0; i < fields.Length; i++ )
		{
			var field = fields[i];
			var moment = profile && (i == 29 || i == 30 || i == 32 || i == 33 || i == 35 || i == 36);
			if ( i < hashes ? field != "" && !Hex( field, 64 ) : !Scalar( field, moment ) ) return 0;
		}
		return fields.Length;
	}

	public string Sample( long now, string player, string entry, string check, string level, string samples, string weapon, string profile, string total )
	{
		if ( (entry == "") != (check == "baseline") || check.Length == 0 || check.Length > 48 || !Scalar( level ) || !Scalar( total ) ) return null;
		foreach ( var c in check ) if ( (c < 'a' || c > 'z') && c != '_' ) return null;
		if ( samples.Length > 8192 || weapon.Length > 1024 || profile.Length > 4096 ) return null;
		if ( weapon != "" && Width( weapon, 3, 64 ) != 24 || profile != "" && (weapon == "" || Width( profile, 0, 256, true ) != 101) ) return null;
		var rows = samples.Split( ';' );
		if ( rows.Length < 6 || rows.Length > 10 ) return null;
		foreach ( var row in rows ) if ( Width( row, 0, 42 ) != 42 ) return null;
		var label = entry == "" ? "clean_baseline" : "suspicious";
		var id = Tag( "event", entry == "" ? Guid.NewGuid().ToString( "N" ) : entry );
		return "\"weapon\":\"" + weapon + "\",\"row\":{\"event\":\"" + id + "\",\"player\":\"" + Tag( "player", player )
			+ "\",\"ts\":" + now + ",\"map\":\"" + _map + "\",\"mode\":\"" + _mode + "\",\"label\":\"" + label
			+ "\",\"check_name\":\"" + check + "\",\"vl\":" + level + ",\"total_vl\":" + total
			+ ",\"samples\":[[" + samples.Replace( ";", "],[" ) + "]],\"profile\":[" + profile + "]}";
	}

	public string Outcome( long now, string entry, string decision )
	{
		if ( decision != "confirmed_ban" && decision != "confirmed_kick" && decision != "staff_dismissed_false_positive" ) return null;
		return "\"weapon\":\"\",\"row\":{\"event\":\"" + Tag( "event", entry ) + "\",\"ts\":" + now + ",\"label\":\"" + decision + "\"}";
	}
}
