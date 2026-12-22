/// <summary>Each complete frame is one flush. Lengths are UTF-16 units as in SUTR1; disk offsets are bytes.</summary>
public sealed class SuperuserTableLog
{
	public const string Path = "superuser/store.db.log";
	public const int Threshold = 524288;
	public const int MaximumFrames = 64;
	public int Frames;
	public long Offset;
	public string Writing;
	public bool Torn;
	public string BaseStamp;
	string _previous;
	string _stamp;

	public SuperuserTableLog Next()
	{
		return new SuperuserTableLog { Offset = Offset, Frames = Frames, _previous = _previous, _stamp = _stamp };
	}

	public bool Replaced( SuperuserTableIO disk ) => disk.Length( Path ) != Offset || (Offset > 0 && disk.Stamp( Path ) != _stamp);

	public string Frame( SuperuserTableIO disk, List<string> keys, List<string> values )
	{
		var body = SuperuserDatabase.Write( keys, values );
		var head = "SUL1 " + body.Length + " " + disk.Checksum( body ) + " " + (_previous ?? BaseStamp) + " " + Frames;
		_previous = disk.Checksum( head );
		return head + " " + _previous + "\n" + body + "!\n";
	}

	public string Commit( SuperuserTableIO disk )
	{
		var problem = disk.Append( Path, Writing, Offset );
		if ( problem is not null ) return problem;
		_stamp = disk.Stamp( Path );
		Offset += disk.SizeOf( Writing );
		Frames++;
		Writing = null;
		return null;
	}

	public void Replay( SuperuserTableIO disk, Dictionary<string, string> rows )
	{
		var text = disk.Read( Path );
		if ( text is null ) return;
		Offset = disk.Length( Path );
		_stamp = disk.Stamp( Path );
		if ( text.Length == 0 && Offset > 0 ) throw new Exception( "Could not read " + Path + "." );
		// A filesystem may reserve the whole write but persist only its prefix. No committed
		// frame ends in a NUL: strip padding only at EOF, never damage inside a committed frame.
		var limit = text.Length;
		while ( limit > 0 && text[limit - 1] == '\0' ) limit--;
		Torn = limit != text.Length;
		var at = 0;
		var keys = new List<string>();
		var values = new List<string>();
		while ( at < limit )
		{
			var end = text.IndexOf( '\n', at );
			if ( end < 0 ) { Torn = true; return; }
			if ( end - at > 128 ) throw new Exception( "Invalid change log header." );
			var header = text.Substring( at, end - at ).Split( ' ' );
			if ( header.Length != 6 || header[0] != "SUL1" ) throw new Exception( "Unknown change log format." );
			if ( disk.Checksum( "SUL1 " + header[1] + " " + header[2] + " " + header[3] + " " + header[4] ) != header[5] )
				throw new Exception( "Change log header checksum failed." );
			if ( header[4] != Frames.ToString() || (Frames > 0 && _previous != header[3]) ) throw new Exception( "Unexpected change log order." );
			BaseStamp ??= header[3];
			_previous = header[5];
			var length = SuperuserDatabase.Number( header[1] );
			at = end + 1;
			if ( length > limit - at - 2 ) { Torn = true; return; }
			var body = text.Substring( at, length );
			at += length;
			if ( text[at] != '!' || text[at + 1] != '\n' || disk.Checksum( body ) != header[2] )
				throw new Exception( "Change log checksum failed. Keep store.db, its backup and log together for recovery." );
			SuperuserDatabase.Read( body, keys, values );
			for ( var i = 0; i < keys.Count; i++ )
			{
				var key = keys[i];
				if ( key.Length < 2 || key[0] != '+' && key[0] != '-' ) throw new Exception( "Invalid change log operation." );
				if ( key[0] == '-' ) rows.Remove( key.Substring( 1 ) );
				else rows[key.Substring( 1 )] = values[i];
			}
			at += 2;
			Frames++;
		}
	}
}
