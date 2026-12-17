/// <summary>
/// The mirrored paths changed here and not yet applied remotely, in the order they last changed: a path marked again
/// moves to the end, so an index written after its records is sent after them. Each mark gets a stamp; a sent batch
/// drops a path only when its stamp is still the one the batch read, so a change made while the batch was on its way
/// is sent again. Past <see cref="Limit"/> marked paths (a long outage) the list is replaced by <see cref="All"/>:
/// "send everything again", which the next start turns into a full upload. Kept in superuser/private/remote.pending as
/// "SURP1", the count (or "all"), then a path a line.
/// </summary>
public sealed class SuperuserRemotePending
{
	public const string Magic = "SURP1";
	public static readonly int MaximumPaths = 1000000;
	/// <summary>Marked paths kept beyond a full upload's own before the list becomes <see cref="All"/>.</summary>
	public static readonly int MostMarked = 50000;

	List<string> _paths = new List<string>();
	Dictionary<string, long> _stamps = new Dictionary<string, long>();
	long _stamp;

	public int Count => _paths.Count;

	/// <summary>Everything must be sent again (too many changes waited to list them).</summary>
	public bool All { get; private set; }

	/// <summary>How many paths <see cref="Mark"/> may hold before the list becomes <see cref="All"/>.</summary>
	public int Limit { get; private set; } = 50000;

	/// <summary>Changed since the file was last written.</summary>
	public bool IsDirty { get; private set; }

	/// <summary>The path at <paramref name="index"/>, oldest first.</summary>
	public string At( int index ) => _paths[index];

	/// <summary>The stamp of a path's last mark; -1 when it isn't pending.</summary>
	public long StampOf( string path ) => _stamps.ContainsKey( path ) ? _stamps[path] : -1;

	/// <summary>Adds a path at the end (moving it there when it waits already); past <see cref="Limit"/>, becomes <see cref="All"/>.</summary>
	public void Mark( string path )
	{
		if ( All ) return;
		if ( !_stamps.ContainsKey( path ) && _paths.Count >= Limit )
		{
			_paths.Clear();
			_stamps.Clear();
			All = true;
			IsDirty = true;
			return;
		}
		Add( path );
	}

	/// <summary>Every path of a full upload, in order (no limit; later marks may add <see cref="MostMarked"/> more).</summary>
	public void MarkAll( List<string> paths )
	{
		Clear();
		for ( var i = 0; i < paths.Count; i++ ) Add( paths[i] );
		Limit = Math.Max( MostMarked, _paths.Count + MostMarked );
	}

	void Add( string path )
	{
		if ( _stamps.ContainsKey( path ) ) _paths.Remove( path );
		_stamp++;
		_stamps[path] = _stamp;
		_paths.Add( path );
		IsDirty = true;
	}

	/// <summary>Removes a sent path unless it was marked again after the batch read it (<paramref name="stamp"/>).</summary>
	public void Drop( string path, long stamp )
	{
		if ( !_stamps.ContainsKey( path ) || _stamps[path] != stamp ) return;
		_stamps.Remove( path );
		_paths.Remove( path );
		IsDirty = true;
	}

	public void Clear()
	{
		if ( _paths.Count == 0 && !All && !IsDirty ) return;
		_paths.Clear();
		_stamps.Clear();
		All = false;
		Limit = MostMarked;
		IsDirty = true;
	}

	/// <summary>The file was written with <see cref="Text"/>.</summary>
	public void Saved()
	{
		IsDirty = false;
	}

	public string Text()
	{
		if ( All ) return Magic + "\nall\n";
		if ( _paths.Count == 0 ) return Magic + "\n0\n";
		return Magic + "\n" + _paths.Count + "\n" + string.Join( "\n", _paths ) + "\n";
	}

	/// <summary>Reads the file's text (null or "" for none). Throws in plain words when it isn't one.</summary>
	public static SuperuserRemotePending Read( string text )
	{
		var pending = new SuperuserRemotePending();
		if ( string.IsNullOrEmpty( text ) ) return pending;
		var lines = text.Split( '\n' );
		if ( lines.Length < 3 || lines[0] != Magic ) throw new Exception( "The remote storage change list isn't one." );
		if ( lines[1] == "all" && lines.Length == 3 && lines[2] == "" )
		{
			pending.All = true;
			return pending;
		}
		var count = Number( lines[1] );
		if ( count > MaximumPaths || lines.Length != count + 3 || lines[count + 2] != "" ) throw new Exception( "The remote storage change list is damaged." );
		var paths = new List<string>();
		var seen = new HashSet<string>();
		for ( var i = 0; i < count; i++ )
		{
			var path = lines[i + 2];
			if ( !SuperuserRemotePaths.IsMirrored( path ) || !seen.Add( path ) ) throw new Exception( "The remote storage change list is damaged." );
			paths.Add( path );
		}
		pending.MarkAll( paths );
		pending.Saved();
		return pending;
	}

	static int Number( string digits )
	{
		if ( digits.Length == 0 || digits.Length > 7 ) throw new Exception( "The remote storage change list is damaged." );
		var count = 0;
		for ( var i = 0; i < digits.Length; i++ )
		{
			if ( digits[i] < '0' || digits[i] > '9' ) throw new Exception( "The remote storage change list is damaged." );
			count = count * 10 + (digits[i] - '0');
		}
		return count;
	}
}
