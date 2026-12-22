/// <summary>Offline journal writes go through the real coalescer, SUTR1 table and interrupted disk.
/// Use logical paths for documents here, without the engine's JSON version wrapper.</summary>
public sealed class SBJournalTimingStore : SuperuserStore
{
	public SuperuserSessionStore Memory = new SuperuserSessionStore();
	public SuperuserJournalBuffer Buffer = new SuperuserJournalBuffer();
	public SuperuserRecordFile Table;
	public SuperuserJournal Journal = new SuperuserJournal();
	public SuperuserData Data = new SuperuserData();
	public const long Noon = 1796472000;

	public SBJournalTimingStore( SuperuserTableIO disk )
	{
		Table = new SuperuserRecordFile( disk ) { Scheduled = true };
		var keys = new List<string>();
		Table.CopyKeys( keys );
		foreach ( var path in keys ) if ( !JournalRow( path ) ) Memory.Write( path, Table.Get( path ) );
		Buffer.Load( Memory, this, Table.Names( SuperuserJournalBuffer.Folder ) );
		for ( var i = 0; i < 100 && !Data.IsLoaded; i++ ) Data.Step( this, Noon );
		Journal.Open( this, Noon );
		for ( var i = 0; i < 100 && !Journal.Replay( this, Data, Noon ); i++ ) { }
	}

	static bool JournalRow( string path ) => path.StartsWith( SuperuserJournalBuffer.Folder + "/" );
	public override string Read( string path ) => JournalRow( path ) ? Table.Get( path ) : Memory.Read( path );
	public override List<string> Files( string folder ) => Memory.Files( folder );
	public override List<string> Folders( string folder ) => Memory.Folders( folder );
	public override long Size( string path ) => Memory.Size( path );
	public override string Write( string path, string text )
	{
		if ( !JournalRow( path ) ) return Memory.Write( path, text );
		Table.Put( path, text );
		return null;
	}
	public override bool Delete( string path )
	{
		if ( JournalRow( path ) ) { Table.Remove( path ); return true; }
		if ( path.StartsWith( SuperuserJournal.Folder + "/" ) ) Buffer.Retire( path );
		return Memory.Delete( path );
	}
	public override int JournalLimit() => SuperuserJournal.MaximumReplay;
	public override string Journaled( string path, string text, bool claim )
	{
		if ( claim )
		{
			var problem = Table.Claim( SuperuserJournalBuffer.Physical( path ), text, SuperuserJournalBuffer.Stamp( this ) );
			if ( problem is not null ) return problem;
		}
		Buffer.Queue( path, text );
		return null;
	}
	public string Change( SuperuserJournalChange change ) => Journal.Commit( this, change ) ?? change.Apply( Data, Noon );
	public string Save( bool documents )
	{
		if ( documents )
		{
			var error = Data.Checkpoint( this, Journal, Noon, null );
			if ( error is not null ) return error;
			foreach ( var path in Memory.Paths() ) if ( !path.StartsWith( SuperuserJournal.Folder + "/" ) ) Table.Put( path, Memory.Read( path ) );
		}
		var problem = Buffer.Stage( this, documents ) ?? Table.Save();
		if ( problem is null ) Buffer.Saved( documents );
		return problem;
	}
}
