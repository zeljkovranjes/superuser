/// <summary>Private, per-module lists. Installed snapshots cannot be changed in-place. A publisher
/// receives a writable copy; only changed lists need new storage, and only a successful write installs it.</summary>
public sealed class SBDesignMetadata
{
	public const int Lists = 8, Entries = 64, Length = 64;
	public static readonly SBDesignMetadata Empty = new SBDesignMetadata().Freeze();
	Dictionary<string, List<string>> _lists = new Dictionary<string, List<string>>();
	bool _frozen;
	public int Count => _lists.Count;

	public SBDesignMetadata Freeze() { _frozen = true; return this; }
	public SBDesignMetadata Fork()
	{
		var result = new SBDesignMetadata();
		foreach ( var name in _lists.Keys ) result._lists.Add( name, _lists[name] );
		return result;
	}

	static void Name( string name )
	{
		if ( !SuperuserKey.IsValid( name ) ) throw new Exception( "Use a lowercase server list key." );
	}

	static void Check( string entry )
	{
		if ( entry is null || entry.Length > Length || !SBDatasets.ValidText( entry ) ) throw new Exception( "A server list entry can have up to 64 characters." );
	}

	public List<string> Get( string name )
	{
		Name( name );
		return _lists.ContainsKey( name ) ? new List<string>( _lists[name] ) : new List<string>();
	}

	void Store( string name, List<string> values )
	{
		if ( _frozen ) throw new Exception( "Only a document transaction can change server lists." );
		if ( values.Count > Entries ) throw new Exception( "A server list can hold up to 64 entries." );
		if ( values.Count == 0 ) { _lists.Remove( name ); return; }
		if ( _lists.Count == Lists && !_lists.ContainsKey( name ) ) throw new Exception( "A module can have up to 8 server lists." );
		_lists[name] = values;
	}

	public void Set( string name, List<string> entries )
	{
		Name( name );
		if ( entries.Count > Entries ) throw new Exception( "A server list can hold up to 64 entries." );
		foreach ( var entry in entries ) Check( entry );
		Store( name, new List<string>( entries ) );
	}

	public void Add( string name, string entry )
	{
		Check( entry );
		var values = Get( name );
		if ( values.Contains( entry ) ) return;
		values.Add( entry );
		Store( name, values );
	}

	public void Forget( string name, string entry )
	{
		Check( entry );
		var values = Get( name );
		if ( !values.Remove( entry ) ) throw new Exception( "That entry is not stored." );
		Store( name, values );
	}

	public JsonArray Encode()
	{
		var result = new JsonArray();
		foreach ( var name in _lists.Keys )
		{
			var row = new JsonObject();
			row["name"] = JsonValue.Create( name );
			row["entries"] = SuperuserJson.TextArray( _lists[name] );
			result.Add( row );
		}
		return result;
	}

	public static SBDesignMetadata Load( JsonObject book )
	{
		if ( !book.ContainsKey( "metadata" ) ) return Empty;
		var rows = SuperuserJson.Array( book, "metadata", Lists, "documents" );
		var result = new SBDesignMetadata();
		for ( int i = 0; i < rows.Count; i++ )
		{
			var row = SuperuserJson.Item( rows, i, "server lists" );
			SuperuserJson.Fields( row, "name,entries", "server list" );
			var name = SuperuserJson.Text( row, "name", SuperuserKey.MaximumLength, "server list" );
			Name( name );
			if ( result._lists.ContainsKey( name ) ) throw new Exception( "Repeated server list." );
			result.Store( name, SuperuserJson.Texts( row, "entries", Entries, Length, "server list" ) );
		}
		return result.Freeze();
	}
}
