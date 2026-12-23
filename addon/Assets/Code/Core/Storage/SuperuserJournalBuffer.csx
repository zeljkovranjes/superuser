/// <summary>The journal drains into RAM before the host's document checkpoint. Keep the command payloads
/// until their one-second append succeeds, and their deletions until the enclosing documents commit.
/// The .bak suffix excludes transient rows from remote mirroring even on older hosts.</summary>
public sealed class SuperuserJournalBuffer
{
	public const string Folder = "superuser/records/journal";
	public const string Base = Folder + "/base.json.bak";
	List<string> _discard;
	public string Aside { get; private set; }
	Dictionary<string, string> _pending = new Dictionary<string, string>();
	HashSet<string> _known = new HashSet<string>();
	HashSet<string> _retired = new HashSet<string>();
	public bool Pending => _pending.Count > 0 || Overflow || _discard is not null;
	public bool Overflow { get; private set; }

	/// <summary>Whether a crash now would replay any command.</summary>
	public bool Replays => _known.Count > 0;

	public static string Physical( string path ) => Folder + path.Substring( SuperuserJournal.Folder.Length ) + ".bak";

	// A downgrade can keep our unknown journal rows while independently advancing the A/B mark.
	// Such rows belong to the old documents, not to the owner's subsequent changes.
	public static string Stamp( SuperuserStore disk )
	{
		var a = disk.Read( "superuser/index_journal-mark.json" ) ?? "";
		var b = disk.Read( "superuser/index_journal-mark.b.json" ) ?? "";
		return (a + "\n" + b).Md5();
	}

	void SetAside( SuperuserStore disk, List<string> names )
	{
		var keys = new List<string>();
		var values = new List<string>();
		foreach ( var name in names )
		{
			var path = Folder + "/" + name;
			keys.Add( path );
			values.Add( disk.Read( path ) );
		}
		var snapshot = SuperuserDatabase.Write( keys, values );
		var saved = "superuser/damaged/journal/" + snapshot.Md5() + ".corrupt";
		if ( disk.Read( saved ) != snapshot )
		{
			var problem = disk.Write( saved, snapshot );
			if ( problem is not null || disk.Read( saved ) != snapshot ) throw new Exception( problem ?? "Cannot preserve the old journal." );
		}
		Aside = saved;
		_discard = keys;
	}

	public void Load( SuperuserStore memory, SuperuserStore disk, List<string> names )
	{
		if ( names.Count > SuperuserJournal.MaximumListed ) throw new Exception( "Too many saved journal records." );
		if ( names.Contains( "base.json.bak" ) && disk.Read( Base ) != Stamp( disk ) )
		{
			SetAside( disk, names );
			return;
		}
		foreach ( var name in names )
		{
			if ( name == "base.json.bak" || !name.EndsWith( ".json.bak" ) ) continue;
			var logical = SuperuserJournal.Folder + "/" + name.Substring( 0, name.Length - 4 );
			var text = disk.Read( Folder + "/" + name );
			if ( string.IsNullOrEmpty( text ) ) throw new Exception( "Cannot read saved journal entry " + name );
			var problem = memory.Write( logical, text );
			if ( problem is not null ) throw new Exception( problem );
			_known.Add( logical );
		}
	}

	public void Queue( string path, string text )
	{
		// A long outage may span more commands than a single startup can replay. Beyond the
		// replay budget, force a document checkpoint instead of issuing an unbounded log.
		if ( _known.Count >= SuperuserJournal.MaximumReplay ) { Overflow = true; return; }
		_known.Add( path );
		_pending[path] = text;
	}

	public void Retire( string path )
	{
		if ( _known.Contains( path ) ) _retired.Add( path );
	}

	public string Stage( SuperuserStore disk, bool documents )
	{
		if ( _discard is not null )
			foreach ( var key in _discard )
				if ( !disk.Delete( key ) ) return "Could not retire old journal " + key;
		if ( _known.Count == 0 ) return null;
		if ( documents && _known.Count == _retired.Count )
		{
			if ( !disk.Delete( Base ) ) return "Could not retire the journal base.";
		}
		else
		{
			var problem = disk.Write( Base, Stamp( disk ) );
			if ( problem is not null ) return problem;
		}
		foreach ( var path in _pending.Keys )
		{
			if ( documents && _retired.Contains( path ) ) continue;
			var error = disk.Write( Physical( path ), _pending[path] );
			if ( error is not null ) return error;
		}
		if ( documents )
			foreach ( var path in _retired )
				if ( !disk.Delete( Physical( path ) ) ) return "Could not retire " + path;
		return null;
	}

	public void Saved( bool documents )
	{
		_pending.Clear();
		_discard = null;
		if ( !documents ) return;
		foreach ( var path in _retired ) _known.Remove( path );
		_retired.Clear();
		Overflow = false;
	}
}
