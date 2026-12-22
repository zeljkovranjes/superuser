/// <summary>One ordinal index. Skip entire child subtrees when listing a folder, even at the root.</summary>
public sealed class SuperuserRecordIndex
{
	List<string> _paths = new List<string>();

	public void Load( List<string> paths )
	{
		_paths = paths;
		_paths.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
	}

	int Lower( string path )
	{
		var low = 0;
		var high = _paths.Count;
		while ( low < high )
		{
			var mid = low + (high - low) / 2;
			if ( string.CompareOrdinal( _paths[mid], path ) < 0 ) low = mid + 1;
			else high = mid;
		}
		return low;
	}

	public void Add( string path ) => _paths.Insert( Lower( path ), path );
	public void Remove( string path ) => _paths.RemoveAt( Lower( path ) );

	public List<string> Take( string prefix )
	{
		var start = Lower( prefix );
		var end = start;
		while ( end < _paths.Count && _paths[end].StartsWith( prefix, System.StringComparison.Ordinal ) ) end++;
		var found = _paths.GetRange( start, end - start );
		_paths.RemoveRange( start, end - start );
		return found;
	}

	public List<string> List( string folder, bool directories )
	{
		var prefix = folder + "/";
		var names = new List<string>();
		var i = Lower( prefix );
		while ( i < _paths.Count && _paths[i].StartsWith( prefix, System.StringComparison.Ordinal ) )
		{
			var path = _paths[i++];
			var slash = path.IndexOf( '/', prefix.Length );
			if ( slash < 0 )
			{
				if ( !directories ) names.Add( path.Substring( prefix.Length ) );
				continue;
			}
			if ( directories && slash > prefix.Length ) names.Add( path.Substring( prefix.Length, slash - prefix.Length ) );
			// '0' immediately follows '/' in ordinal order.
			i = Lower( path.Substring( 0, slash ) + "0" );
		}
		return names;
	}
}
