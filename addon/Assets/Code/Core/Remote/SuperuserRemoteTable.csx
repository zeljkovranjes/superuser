/// <summary>
/// The record table as remote storage reads it: a body by path, its size in UTF-8 bytes, every path. The engine reads
/// superuser/store.db's table; tests read one in memory. Every member is public and names only engine types, as a
/// script base class must.
/// </summary>
public class SuperuserRemoteTable
{
	/// <summary>The record's body, null when there is none (sent as a delete).</summary>
	public virtual string Body( string path ) => null;

	/// <summary>The record's body in UTF-8 bytes, -1 when there is none.</summary>
	public virtual long Size( string path ) => -1;

	/// <summary>Adds every path in the table, in table order, to <paramref name="into"/>.</summary>
	public virtual void Paths( List<string> into )
	{
	}

	/// <summary>
	/// Mirrored records and their UTF-8 bytes, as the service counts them, and the mirrored records the protocol can't
	/// carry (larger than it allows, or holding U+0000), which stay local: <c>[records, bytes, skipped]</c>.
	/// </summary>
	public long[] Mirrored()
	{
		var paths = new List<string>();
		Paths( paths );
		var totals = new long[3];
		for ( var i = 0; i < paths.Count; i++ )
		{
			var path = paths[i];
			if ( !SuperuserRemotePaths.IsMirrored( path ) ) continue;
			var size = Size( path );
			if ( size < 0 ) continue;
			if ( !Carried( path, Body( path ), size ) )
			{
				totals[2]++;
				continue;
			}
			totals[0]++;
			totals[1] += size;
		}
		return totals;
	}

	/// <summary>Whether the protocol can carry this record (at most 1,000,000 UTF-8 bytes, no U+0000 anywhere).</summary>
	public static bool Carried( string path, string body, long size )
	{
		return size <= SuperuserRemotePaths.MaximumBody && path.IndexOf( '\0' ) < 0 && (body is null || body.IndexOf( '\0' ) < 0);
	}
}
