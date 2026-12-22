/// <summary>Synchronous copy-on-write view during activation. Module documents go through the normal journal
/// after acceptance. Archive payloads precede their indexes; deletions come last, never before a successful write.</summary>
public sealed class SBStartupStore : SuperuserStore
{
	const int Limit = 8 * 1024 * 1024;
	SuperuserStore _store;
	List<string> _owners;
	int _size;
	Dictionary<string, string> _archive = new Dictionary<string, string>();
	public Dictionary<string, Dictionary<string, string>> Documents = new Dictionary<string, Dictionary<string, string>>();
	public Dictionary<string, string> Grants = new Dictionary<string, string>();
	Dictionary<string, Dictionary<string, long>> _generations = new Dictionary<string, Dictionary<string, long>>();
	public List<SuperuserAuditEntry> Audit;
	public int AuditChars;
	public string Problem;

	public SBStartupStore( SuperuserStore store, List<string> owners )
	{
		_store = store;
		_owners = owners;
	}

	public bool Owns( string id ) => _owners.Contains( id );
	public bool Has( string id, string key ) => Documents.ContainsKey( id ) && Documents[id].ContainsKey( key );
	public string Value( string id, string key ) => Documents[id][key];
	public override bool ModuleRoom( int characters ) => _store.ModuleRoom( characters + _size );

	public bool Current( string id, string key, long generation ) => Has( id, key ) && _generations[id][key] == generation;

	public string Put( string id, string key, string value, long generation )
	{
		if ( !Owns( id ) ) throw new Exception( "Unexpected module write." );
		if ( !Documents.ContainsKey( id ) )
		{
			Documents.Add( id, new Dictionary<string, string>() );
			_generations.Add( id, new Dictionary<string, long>() );
		}
		_generations[id][key] = generation;
		return Stage( Documents[id], key, value );
	}

	string Stage( Dictionary<string, string> files, string key, string value )
	{
		var old = files.ContainsKey( key ) ? files[key] : null;
		var size = _size - (old?.Length ?? 0) + (value?.Length ?? 0);
		if ( size > Limit || !_store.ModuleRoom( size ) )
		{
			Problem = "Not enough storage for this module update.";
			return Problem;
		}
		_size = size;
		files[key] = value;
		return null;
	}

	public override List<string> Files( string path ) => _store.Files( path );
	public override string Read( string path ) => _archive is not null && _archive.ContainsKey( path ) ? _archive[path] : _store.Read( path );
	public override string Write( string path, string text ) => _archive is null ? _store.Write( path, text ) : Stage( _archive, path, text );
	public override bool Delete( string path ) => _archive is null ? _store.Delete( path ) : Stage( _archive, path, null ) is null;

	public string Publish()
	{
		for ( int pass = 0; pass < 2; pass++ )
		{
			foreach ( var path in _archive.Keys )
			{
				if ( _archive[path] is null || path.EndsWith( ".stream" ) != (pass == 0) ) continue;
				var failed = _store.Write( path, _archive[path] );
				if ( failed is not null || _store.Read( path ) != _archive[path] ) return failed ?? "Archive could not be saved.";
			}
		}
		foreach ( var path in _archive.Keys ) if ( _archive[path] is null && !_store.Delete( path ) ) return "Archive cleanup failed.";
		_archive = null;
		_size = 0;
		Documents.Clear();
		_generations.Clear();
		Grants.Clear();
		return null;
	}
}
