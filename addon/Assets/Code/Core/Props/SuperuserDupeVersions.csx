/// <summary>
/// The texts the listed Workshop numbers stood for since the server started, an author's older versions included, and
/// whether a loaded dupe is one of them or a listed version.
/// </summary>
public sealed class SuperuserDupeVersions
{
	Dictionary<string, List<string>> _known = new Dictionary<string, List<string>>();
	HashSet<string> _failed = new HashSet<string>();

	public void Learn( string number, string version )
	{
		_failed.Remove( number );
		if ( !_known.ContainsKey( number ) ) _known[number] = new List<string>();
		if ( !_known[number].Contains( version ) ) _known[number].Add( version );
	}

	/// <summary>Steam didn't give it. True the first time, unless an earlier version is known.</summary>
	public bool Fail( string number ) => !_known.ContainsKey( number ) && _failed.Add( number );

	public void Forget( string number )
	{
		_known.Remove( number );
		_failed.Remove( number );
	}

	/// <summary>Whether a list holds this text. <paramref name="md5"/> is only asked when a listed dupe is as long.</summary>
	public bool Listed( string list, int length, System.Func<string> md5 )
	{
		var version = "";
		var ending = ":" + length;
		foreach ( var entry in list.Split( ',' ) )
		{
			var id = SuperuserDupePolicy.Id( entry );
			if ( !SuperuserDupePolicy.IsNumber( id ) )
			{
				if ( !id.EndsWith( ending ) ) continue;
				if ( version == "" ) version = SuperuserDupePolicy.Version( length, md5() );
				if ( id == version ) return true;
				continue;
			}

			if ( !_known.ContainsKey( id ) ) continue;
			foreach ( var known in _known[id] )
			{
				if ( !known.EndsWith( ending ) ) continue;
				if ( version == "" ) version = SuperuserDupePolicy.Version( length, md5() );
				if ( known == version ) return true;
			}
		}

		return false;
	}

	/// <summary>Whether a listed number hasn't been loaded and hasn't failed either.</summary>
	public bool Waiting( string list )
	{
		foreach ( var entry in list.Split( ',' ) )
		{
			var id = SuperuserDupePolicy.Id( entry );
			if ( SuperuserDupePolicy.IsNumber( id ) && !_known.ContainsKey( id ) && !_failed.Contains( id ) ) return true;
		}

		return false;
	}
}
