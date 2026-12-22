public sealed class SBInterruptedDisk : SuperuserTableIO
{
	public bool Cut;
	public int Writes;
	public int Appends;
	public bool ReadOnly;
	public bool ReportFailed;
	public bool LockedLog;
	public bool LockedGuard;
	public bool Unreadable;
	public bool NoTables;
	public bool MirrorFirst;
	public string Problem;

	public override string Read( string path )
	{
		if ( LockedLog && path == SuperuserTableLog.Path ) throw new Exception( "Log is locked." );
		return Unreadable && path == SuperuserRecordFile.Path ? "" : base.Read( path );
	}

	public override bool Delete( string path ) => !(LockedGuard && path == "superuser/store.db.claiming") && base.Delete( path );
	public override long Length( string path ) => (base.Read( path ) ?? "").Length;

	public override string Write( string path, string text )
	{
		Writes++;
		if ( ReadOnly ) return "Disk is read-only.";
		if ( NoTables && path != SuperuserTableLog.Path ) return "Not enough space.";
		if ( MirrorFirst && path == SuperuserRecordFile.Path && Read( SuperuserRecordFile.Backup ) != text ) Problem = "primary replaced before mirror verified";
		return base.Write( path, text );
	}

	public override string Append( string path, string text, long expected )
	{
		Appends++;
		if ( ReportFailed )
		{
			ReportFailed = false;
			base.Append( path, text, expected );
			LockedLog = true;
			return "Append reported failure.";
		}
		if ( !Cut ) return base.Append( path, text, expected );
		Cut = false;
		base.Append( path, text.Substring( 0, text.Length / 2 ), expected );
		return "Interrupted append.";
	}
}
