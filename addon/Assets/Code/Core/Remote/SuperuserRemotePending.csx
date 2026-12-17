/// <summary>
/// The mirrored paths changed here and not yet applied remotely, in the order they last changed: a path marked again
/// moves to the end, so an index written after its records is sent after them. Each mark gets a stamp; a sent batch
/// drops a path only when its stamp is still the one the batch read, so a change made while the batch was on its way
/// is sent again. Kept in superuser/private/remote.pending as "SURP1", the count, then a path a line.
/// </summary>
public sealed class SuperuserRemotePending
{
	public const string Magic = "SURP1";
	public static readonly int MaximumPaths = 1000000;

	List<string> _paths = new List<string>();
	Dictionary<string, long> _stamps = new Dictionary<string, long>();
	long _stamp;

	public int Count => _paths.Count;

	/// <summary>Changed since the file was last written.</summary>
	public bool IsDirty { get; private set; }

	/// <summary>The path at <paramref name="index"/>, oldest first.</summary>
	public string At( int index ) => _paths[index];

	/// <summary>The stamp of a path's last mark; -1 when it isn't pending.</summary>
	public long StampOf( string path ) => _stamps.ContainsKey( path ) ? _stamps[path] : -1;

	/// <summary>Adds a path at the end (moving it there when it waits already).</summary>
	public void Mark( string path )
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
		if ( _paths.Count == 0 && !IsDirty ) return;
		_paths.Clear();
		_stamps.Clear();
		IsDirty = true;
	}

	/// <summary>The file was written with <see cref="Text"/>.</summary>
	public void Saved()
	{
		IsDirty = false;
	}

	public string Text()
	{
		var text = new StringBuilder();
		text.Append( Magic ).Append( '\n' ).Append( "" + _paths.Count ).Append( '\n' );
		for ( var i = 0; i < _paths.Count; i++ ) text.Append( _paths[i] ).Append( '\n' );
		return text.ToString();
	}

	/// <summary>Reads the file's text (null or "" for none). Throws in plain words when it isn't one.</summary>
	public static SuperuserRemotePending Read( string text )
	{
		var pending = new SuperuserRemotePending();
		if ( string.IsNullOrEmpty( text ) ) return pending;
		var lines = text.Split( '\n' );
		if ( lines.Length < 3 || lines[0] != Magic ) throw new Exception( "The remote storage change list isn't one." );
		var count = 0;
		var digits = lines[1];
		if ( digits.Length == 0 || digits.Length > 7 ) throw new Exception( "The remote storage change list is damaged." );
		for ( var i = 0; i < digits.Length; i++ )
		{
			if ( digits[i] < '0' || digits[i] > '9' ) throw new Exception( "The remote storage change list is damaged." );
			count = count * 10 + (digits[i] - '0');
		}
		if ( count > MaximumPaths || lines.Length != count + 3 || lines[count + 2] != "" ) throw new Exception( "The remote storage change list is damaged." );
		for ( var i = 0; i < count; i++ )
		{
			var path = lines[i + 2];
			if ( !SuperuserRemotePaths.IsMirrored( path ) || pending.StampOf( path ) >= 0 ) throw new Exception( "The remote storage change list is damaged." );
			pending.Mark( path );
		}
		pending.Saved();
		return pending;
	}
}
