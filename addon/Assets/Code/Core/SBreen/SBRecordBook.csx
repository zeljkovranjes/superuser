/// <summary>One validated collection snapshot. Do not publish any part of an edit until the host journal accepts it.</summary>
public sealed class SBRecordBook
{
	// Leave room in one private response for counts and the largest registered-tool catalog.
	public const int MaxLength = 128000;
	public const int MaxRows = 128;
	public const string Conflict = "The collection changed. Refresh and try again.";
	public List<JsonObject> Rows { get; private set; } = new List<JsonObject>();
	public int Revision { get; private set; }
	public string FileName { get; private set; }
	public string Map { get; private set; }
	SBRecordSchema _schema;
	Dictionary<string, string> _authors = new Dictionary<string, string>();

	public SBRecordBook( SBRecordSchema schema, string map )
	{
		_schema = schema;
		Map = map;
		if ( (schema.Scope == "map") != (map != "") || map.Length > 512 ) throw new Exception( "Missing or invalid collection scope." );
		// Never splice a path, package name or scene title into a file name. The full key is checked on read.
		var hash = SuperuserSha256.Hex( JsonValue.Create( map ).ToJsonString() );
		FileName = "records." + schema.Id + (map == "" ? ".server" : ".m" + hash.Substring( 0, 32 ));
		Revision = 1;
		for ( int i = 0; i < 7; i++ ) Revision = Revision * 16 + "0123456789abcdef".IndexOf( hash[i] );
	}

	public string Author( string id ) => _authors.ContainsKey( id ) ? _authors[id] : "";
	public static string Id( JsonObject row ) => row["id"].GetValue<string>();

	public JsonObject Find( string id )
	{
		foreach ( var row in Rows ) if ( Id( row ) == id ) return row;
		return null;
	}

	static int Compare( JsonObject a, JsonObject b )
	{
		var order = b["priority"].GetValue<int>() - a["priority"].GetValue<int>();
		return order != 0 ? order : string.CompareOrdinal( Id( a ), Id( b ) );
	}

	public void Load( string text )
	{
		if ( text.Length > MaxLength ) throw new Exception( "Saved collection exceeds the size limit." );
		var root = SuperuserJson.Parse( text );
		SuperuserJson.Fields( root, "version,collection,scope,map,revision,rows,authors", "collection" );
		if ( SuperuserJson.Long( root, "version", "collection" ) != 1 || SuperuserJson.Text( root, "collection", 48, "collection" ) != _schema.Id
			|| SuperuserJson.Text( root, "scope", 8, "collection" ) != _schema.Scope || SuperuserJson.Text( root, "map", 512, "collection" ) != Map )
			throw new Exception( "The saved collection version or scope does not match." );
		var revision = SuperuserJson.Long( root, "revision", "collection" );
		if ( revision < 1 || revision > 2147483647 ) throw new Exception( "Invalid collection revision." );
		var rows = SuperuserJson.Array( root, "rows", MaxRows, "collection" );
		var authors = SuperuserJson.Object( root, "authors", "collection" );
		if ( authors.Count != rows.Count ) throw new Exception( "Invalid record authors." );
		var next = new List<JsonObject>( rows.Count );
		var owners = new Dictionary<string, string>();
		for ( int i = 0; i < rows.Count; i++ )
		{
			var row = SuperuserJson.Item( rows, i, "collection" );
			_schema.Validate( row );
			var id = Id( row );
			var author = SuperuserJson.Text( authors, id, 20, "authors" );
			if ( !SuperuserSteamId.IsValid( author ) || owners.ContainsKey( id ) ) throw new Exception( "Invalid author or duplicate record id." );
			owners.Add( id, author );
			next.Add( row );
		}
		next.Sort( ( a, b ) => Compare( a, b ) );
		Rows = next;
		_authors = owners;
		Revision = (int)revision;
	}

	string Encode( List<JsonObject> next, int revision, string changed, string actor )
	{
		var root = new JsonObject();
		root["version"] = JsonValue.Create( 1 );
		root["collection"] = JsonValue.Create( _schema.Id );
		root["scope"] = JsonValue.Create( _schema.Scope );
		root["map"] = JsonValue.Create( Map );
		root["revision"] = JsonValue.Create( revision );
		var rows = new JsonArray();
		var authors = new JsonObject();
		foreach ( var row in next )
		{
			var id = Id( row );
			rows.Add( row.DeepClone() );
			authors[id] = JsonValue.Create( id == changed ? actor : _authors[id] );
		}
		root["rows"] = rows;
		root["authors"] = authors;
		var text = root.ToJsonString();
		if ( text.Length > MaxLength ) throw new Exception( "The collection is too large. Remove some entries before saving." );
		return text;
	}

	public string Commit( int expected, bool delete, JsonObject input, string actor, Func<string, string> write )
	{
		if ( expected != Revision ) throw new Exception( Conflict );
		if ( !SuperuserSteamId.IsValid( actor ) ) throw new Exception( "A player must make this change." );
		var id = SuperuserJson.Text( input, "id", 48, "record" );
		var prior = Find( id );
		if ( delete ) SuperuserJson.Fields( input, "id", "delete" );
		if ( id == "" && !delete )
		{
			if ( Rows.Count >= MaxRows ) throw new Exception( "The collection is full." );
			id = "r" + Guid.NewGuid().ToString( "N" );
		}
		else if ( prior is null ) throw new Exception( "The record does not exist." );
		var next = new List<JsonObject>( Rows );
		if ( prior is not null ) next.Remove( prior );
		if ( !delete )
		{
			var row = (JsonObject)input.DeepClone();
			row["id"] = JsonValue.Create( id );
			row.Remove( "count" );
			_schema.Validate( row );
			var at = next.Count;
			while ( at > 0 && Compare( row, next[at - 1] ) < 0 ) at--;
			next.Insert( at, row );
		}
		var revision = Revision == 2147483647 ? 1 : Revision + 1;
		var problem = write.Invoke( Encode( next, revision, id, actor ) );
		if ( problem is not null ) throw new Exception( problem );
		if ( delete ) _authors.Remove( id );
		else _authors[id] = actor;
		Rows = next;
		Revision = revision;
		return id;
	}

	// Command verbs address a singleton by its type, never a client index or an arbitrary path into the document.
	public JsonObject Draft( string name, List<SBValue> args )
	{
		var id = args[0].Text;
		var saved = Find( id );
		if ( saved is null ) throw new Exception( "Unknown record." );
		if ( name == "records.delete" || name == "records.travel" )
		{
			var key = new JsonObject();
			key["id"] = JsonValue.Create( id );
			return key;
		}
		var variant = _schema.Variant( args[1].Text );
		if ( variant is null || variant.Repeatable || (name != "records.toggle" && name != "records.set") ) throw new Exception( "Choose a singleton variant." );
		var row = (JsonObject)saved.DeepClone();
		var parts = row["parts"] as JsonArray;
		JsonObject part = null;
		for ( int i = 0; i < parts.Count; i++ )
			if ( parts[i]["type"].GetValue<string>() == variant.Id ) part = parts[i] as JsonObject;
		if ( part is null )
		{
			if ( name == "records.toggle" && args[2].Text != "true" ) throw new Exception( "The variant is not present." );
			part = variant.Create();
			parts.Add( part );
		}
		if ( name == "records.toggle" ) part["enabled"] = JsonValue.Create( args[2].Text == "true" );
		else
		{
			var config = part["config"] as JsonObject;
			if ( !config.ContainsKey( args[2].Text ) ) throw new Exception( "Unknown attribute." );
			config[args[2].Text] = JsonValue.Create( args[3].Text );
		}
		return row;
	}
}
