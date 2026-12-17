/// <summary>
/// superuser/private/remote.txt, the owner's way to connect without typing the key in game: line 1 the address, line 2
/// the access key (whitespace and a trailing CR trimmed, blank lines after them ignored). Read once at boot when there
/// is no remote.cfg. A problem names the line, never the key.
/// </summary>
public sealed class SuperuserRemoteSeed
{
	public string Url { get; private set; } = "";
	public string Key { get; private set; } = "";
	/// <summary>Why the file can't be used, in a sentence that names the line; null when it can.</summary>
	public string Problem { get; private set; }

	public static SuperuserRemoteSeed Read( string text )
	{
		var seed = new SuperuserRemoteSeed();
		var lines = (text ?? "").Split( '\n' );
		if ( lines.Length > 64 )
		{
			seed.Problem = "superuser/private/remote.txt has too many lines. Line 1 is the address, line 2 the access key.";
			return seed;
		}
		var url = lines.Length > 0 ? lines[0].Trim() : "";
		var key = lines.Length > 1 ? lines[1].Trim() : "";
		for ( var i = 2; i < lines.Length; i++ )
		{
			if ( lines[i].Trim() == "" ) continue;
			seed.Problem = $"superuser/private/remote.txt line {i + 1} should be empty. Line 1 is the address, line 2 the access key.";
			return seed;
		}
		if ( SuperuserRemoteAddress.Problem( url ) is not null )
		{
			seed.Problem = "superuser/private/remote.txt line 1 isn't a usable address. " + SuperuserRemoteAddress.Problem( url );
			return seed;
		}
		var keyProblem = SuperuserRemoteAddress.KeyProblem( key );
		if ( keyProblem is not null )
		{
			seed.Problem = "superuser/private/remote.txt line 2 isn't a usable access key. " + keyProblem;
			return seed;
		}
		seed.Url = SuperuserRemoteAddress.Tidy( url );
		seed.Key = key;
		return seed;
	}
}
