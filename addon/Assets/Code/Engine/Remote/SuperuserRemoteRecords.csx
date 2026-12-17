/// <summary>superuser/store.db's record table as remote storage reads it (bodies as they are now, sizes in UTF-8 bytes).</summary>
public sealed class SuperuserRemoteRecords : SuperuserRemoteTable
{
	SuperuserRecordFile _records;

	public SuperuserRemoteRecords( SuperuserRecordFile records )
	{
		_records = records;
	}

	public override string Body( string path )
	{
		return _records.Get( path );
	}

	public override long Size( string path )
	{
		var body = _records.Get( path );
		return body is null ? -1 : Encoding.UTF8.GetByteCount( body );
	}

	public override void Paths( List<string> into )
	{
		_records.CopyKeys( into );
	}
}
