/// <summary>
/// The records of a restore as they come in, page by page, before they become the staged file. Each page must say the
/// database is complete and carry the seq the claim answered (or the database changed under the read). Records are
/// checked a few hundred a frame (<see cref="Step"/>): a path the record table holds and remote storage mirrors, a body
/// the protocol carries, no repeats. Bounded: the bodies' UTF-8 bytes at most the claim's <c>bytes</c> × 1.25 + 1 MB
/// and never over <see cref="MostBytes"/>; a page that isn't the last must add a record.
/// </summary>
public sealed class SuperuserRemotePull
{
	public static readonly long MostBytes = 134217728;
	public static readonly int MostPages = 100000;
	public static readonly int CheckedAFrame = 250;

	HashSet<string> _seen = new HashSet<string>();
	SuperuserRemoteReply _page;
	int _at;
	int _accepted;

	public List<string> Keys { get; private set; } = new List<string>();
	public List<string> Values { get; private set; } = new List<string>();
	/// <summary>What <c>a</c> continues after: "" for the first page.</summary>
	public string After { get; private set; } = "";
	public long Seq { get; private set; }
	public long Limit { get; private set; }
	public long Bytes { get; private set; }
	public int Pages { get; private set; }
	/// <summary>Remote records left out (a name it doesn't keep, a body it can't carry, a repeat).</summary>
	public int Skipped { get; private set; }

	/// <summary>Starts after the claim answered <paramref name="seq"/> and <paramref name="claimBytes"/>.</summary>
	public SuperuserRemotePull( long seq, long claimBytes )
	{
		Seq = seq;
		Limit = Math.Min( MostBytes, claimBytes + claimBytes / 4 + 1048576L );
	}

	/// <summary>A page arrived. Null when its records may be checked now, else why the restore stops.</summary>
	public string Take( SuperuserRemoteReply page )
	{
		if ( !page.Complete ) return "The remote copy isn't complete, so it can't be restored. Upload to it from a server that has the data.";
		if ( page.Seq != Seq ) return "The database changed while it was being read. Try Restore again.";
		if ( ++Pages > MostPages ) return "The remote copy is larger than this server can restore.";
		_page = page;
		_at = 0;
		_accepted = 0;
		return null;
	}

	/// <summary>
	/// Checks up to <paramref name="most"/> records of the page. Returns null while some are left, "" when the page is
	/// done, else why the restore stops.
	/// </summary>
	public string Step( SuperuserRemoteText text, int most )
	{
		var page = _page;
		var end = Math.Min( page.Paths.Count, _at + most );
		for ( ; _at < end; _at++ )
		{
			var path = page.Paths[_at];
			var body = page.Bodies[_at];
			var size = text.ByteCount( body );
			if ( !SuperuserRemotePaths.IsSafe( path ) || !SuperuserRemoteTable.Carried( path, body, size ) || !_seen.Add( path ) )
			{
				Skipped++;
				continue;
			}
			Bytes += size;
			if ( Bytes > Limit ) return "The remote copy is larger than the service said it was, so it wasn't restored.";
			Keys.Add( path );
			Values.Add( body );
			_accepted++;
		}
		return _at < page.Paths.Count ? null : "";
	}

	/// <summary>
	/// After a page is checked: "" when it was the last, else the next page's <c>a</c>; null when the restore must stop
	/// (a page that isn't the last added no record, or its <c>next</c> isn't one).
	/// </summary>
	public string Next( SuperuserRemoteText text )
	{
		var next = _page.Next;
		_page = null;
		if ( next == "" ) return "";
		if ( _accepted == 0 || !text.IsParameter( next ) || next == After ) return null;
		After = next;
		return next;
	}
}
