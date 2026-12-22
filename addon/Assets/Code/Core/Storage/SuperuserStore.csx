/// <summary>
/// Where Superuser's files live, by data path (superuser/ranks.a.json). The game's store writes to FileSystem.Data;
/// tests use one in memory. Reading never throws: a missing file is null, one that can't be read is "" (which every
/// format refuses as damaged).
/// </summary>
public class SuperuserStore
{
	/// <summary>Can a new module value fit, including its journal copy, without consuming the staff reserve?</summary>
	public virtual bool ModuleRoom( int characters ) => true;

	/// <summary>After successful journal readback. A disk-backed buffer schedules a fast append;
	/// ownership claims must reach disk here before being applied. Other stores already wrote the entry.</summary>
	public virtual string Journaled( string path, string text, bool claim ) => null;
	public virtual int JournalLimit() => SuperuserJournal.MaximumFiles;

	// The active store owns the daily writer. A retained script delegate can go stale across an editor hotload.
	public virtual bool UsesDailyAudit() => false;
	public virtual string AppendDailyAudit( SuperuserAuditEntry entry ) => "This store doesn't support daily audit logs.";

	/// <summary>The file's text; null when it doesn't exist, "" when it exists but can't be read.</summary>
	public virtual string Read( string path ) => null;

	/// <summary>Writes the whole file, creating its folder. Null on success, else why it failed.</summary>
	public virtual string Write( string path, string text ) => "This store can't write.";

	/// <summary>Removes a file; false when it couldn't (a missing file counts as removed).</summary>
	public virtual bool Delete( string path ) => false;

	/// <summary>The names (not paths) of the files directly in a folder; empty when there are none.</summary>
	public virtual List<string> Files( string folder ) => new List<string>();

	/// <summary>The names of the folders directly in a folder; empty when there are none.</summary>
	public virtual List<string> Folders( string folder ) => new List<string>();

	/// <summary>Removes a folder and everything in it; false when it couldn't.</summary>
	public virtual bool DeleteFolder( string folder ) => false;

	/// <summary>A file's size in bytes; 0 when it doesn't exist or can't be read.</summary>
	public virtual long Size( string path ) => 0;
}
