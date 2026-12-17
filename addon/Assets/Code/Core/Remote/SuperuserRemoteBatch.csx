/// <summary>
/// One <c>records/push</c> batch: paths taken from the front of the pending list (up to <see cref="MostBytes"/> of
/// bodies or <see cref="MostRecords"/> records), their bodies read now (a missing body is a delete), as the JSON
/// <c>{"put":[[path,body],…],"del":[path,…]}</c> (plus <c>"complete":true</c> on the last batch of a full upload),
/// base64url, cut into pieces of <see cref="PieceSize"/> characters. Bodies over the protocol's limit, and records whose
/// path or body holds U+0000 (a service can't store it), are left out and listed in <see cref="Skipped"/>. Each piece is
/// waiting (0), on its way (1) or acknowledged (2).
/// </summary>
public sealed class SuperuserRemoteBatch
{
	public static readonly int MostBytes = 200000;
	public static readonly int MostRecords = 200;
	public static readonly int PieceSize = 6000;
	public static readonly int MostPieces = 400;

	/// <summary>The batch's change number, the same on every piece (a new one when it is sent again after <c>seq</c>).</summary>
	public long U { get; set; }
	public bool Complete { get; private set; }
	public string Json { get; private set; } = "";
	public List<string> Paths { get; private set; } = new List<string>();
	public List<long> Stamps { get; private set; } = new List<long>();
	public List<string> Skipped { get; private set; } = new List<string>();
	public List<string> Pieces { get; private set; } = new List<string>();
	public List<int> States { get; private set; } = new List<int>();
	/// <summary>Records written by the batch (puts and deletes, not skipped ones).</summary>
	public int Records { get; private set; }

	/// <summary>
	/// Takes up to <paramref name="mostRecords"/> paths from the front of <paramref name="pending"/>. With
	/// <paramref name="upload"/>, a batch that takes every pending path is the upload's last (<c>"complete":true</c>).
	/// </summary>
	public static SuperuserRemoteBatch Build( SuperuserRemotePending pending, SuperuserRemoteTable table, SuperuserRemoteText text, int mostRecords, bool upload )
	{
		var batch = new SuperuserRemoteBatch();
		var puts = new List<string>();
		var bodies = new List<string>();
		var deletes = new List<string>();
		long bytes = 0;
		for ( var i = 0; i < pending.Count && i < mostRecords; i++ )
		{
			var path = pending.At( i );
			var size = table.Size( path );
			var body = size < 0 || size > SuperuserRemotePaths.MaximumBody ? null : table.Body( path );
			if ( size > SuperuserRemotePaths.MaximumBody || path.IndexOf( '\0' ) >= 0 || (body is not null && body.IndexOf( '\0' ) >= 0) )
			{
				batch.Skipped.Add( path );
				batch.Take( pending, path );
				continue;
			}
			if ( batch.Records > 0 && size > 0 && bytes + size > MostBytes ) break;
			if ( body is null ) deletes.Add( path );
			else
			{
				puts.Add( path );
				bodies.Add( body );
				bytes += size;
			}
			batch.Records++;
			batch.Take( pending, path );
		}
		batch.Complete = upload && batch.Paths.Count == pending.Count;
		batch.Json = Write( puts, bodies, deletes, batch.Complete, text );
		batch.Pieces = text.Pieces( text.Base64Url( text.Utf8( batch.Json ) ), PieceSize );
		for ( var i = 0; i < batch.Pieces.Count; i++ ) batch.States.Add( 0 );
		return batch;
	}

	void Take( SuperuserRemotePending pending, string path )
	{
		Paths.Add( path );
		Stamps.Add( pending.StampOf( path ) );
	}

	/// <summary>The batch JSON (UTF-8 kept as it is, see <see cref="SuperuserRemoteText.Quote"/>).</summary>
	public static string Write( List<string> puts, List<string> bodies, List<string> deletes, bool complete, SuperuserRemoteText text )
	{
		var json = new StringBuilder();
		json.Append( "{\"put\":[" );
		for ( var i = 0; i < puts.Count; i++ )
		{
			if ( i > 0 ) json.Append( "," );
			json.Append( "[" ).Append( text.Quote( puts[i] ) ).Append( "," ).Append( text.Quote( bodies[i] ) ).Append( "]" );
		}
		json.Append( "],\"del\":[" );
		for ( var i = 0; i < deletes.Count; i++ )
		{
			if ( i > 0 ) json.Append( "," );
			json.Append( text.Quote( deletes[i] ) );
		}
		json.Append( complete ? "],\"complete\":true}" : "]}" );
		return json.ToString();
	}

	/// <summary>Every piece back to waiting (the batch goes again, e.g. with a new <see cref="U"/>).</summary>
	public void Again()
	{
		for ( var i = 0; i < States.Count; i++ ) States[i] = 0;
	}

	/// <summary>Whether every piece but the last is acknowledged (the last may go).</summary>
	public bool ReadyForLast()
	{
		for ( var i = 0; i + 1 < States.Count; i++ )
			if ( States[i] != 2 ) return false;
		return true;
	}
}
