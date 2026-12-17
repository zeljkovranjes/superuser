/// <summary>
/// A record table in memory for the remote storage tests. <see cref="Put"/> and <see cref="Remove"/> mark mirrored
/// paths in <see cref="Marking"/> when set, as the engine's record table does while remote storage tracks changes.
/// </summary>
public sealed class SuperuserRemoteFakeTable : SuperuserRemoteTable
{
	public List<string> Keys { get; set; } = new List<string>();
	public List<string> Values { get; set; } = new List<string>();
	public SuperuserRemotePending Marking { get; set; }
	public SuperuserRemoteText Text { get; set; } = new SuperuserRemoteText();

	public override string Body( string path )
	{
		var at = Keys.IndexOf( path );
		return at < 0 ? null : Values[at];
	}

	public override long Size( string path )
	{
		var at = Keys.IndexOf( path );
		return at < 0 ? -1 : Text.ByteCount( Values[at] );
	}

	public override void Paths( List<string> into )
	{
		into.AddRange( Keys );
	}

	public void Put( string path, string body )
	{
		var at = Keys.IndexOf( path );
		if ( at < 0 )
		{
			Keys.Add( path );
			Values.Add( body );
		}
		else Values[at] = body;
		if ( Marking is not null && SuperuserRemotePaths.IsMirrored( path ) ) Marking.Mark( path );
	}

	public void Remove( string path )
	{
		var at = Keys.IndexOf( path );
		if ( at < 0 ) return;
		Keys.RemoveAt( at );
		Values.RemoveAt( at );
		if ( Marking is not null && SuperuserRemotePaths.IsMirrored( path ) ) Marking.Mark( path );
	}
}
