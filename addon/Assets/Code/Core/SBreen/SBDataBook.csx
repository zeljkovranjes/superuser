/// <summary>One module file per scope or table. Keep removed fields and their types. Explicit values only:
/// untouched rows use the current declaration's defaults and consume no space for those defaults.</summary>
public sealed class SBDataBook
{
	public const int MaximumRows = 2048;
	public const int MaximumLength = 491520;
	public string Scope;
	public Dictionary<string, SBDataField> Fields;
	public List<string> Ids = new List<string>();
	public List<string> Resets = new List<string>();
	public bool Dirty;
	public SBDataQuota Quota;
	public SuperuserStore Store;
	public Func<string, Exception> Over;
	public string Problem;
	public int Size => _size;
	public int Revision;
	public string ChangedId;
	public string ChangedField;
	public JsonObject Document = new JsonObject();
	Dictionary<string, JsonObject> _rows = new Dictionary<string, JsonObject>();
	JsonArray _items;
	JsonObject _types;
	int _size;
	long _next;
	SBDbQuery _query;

	public SBDataBook( SBDataSchema schema, string scope, string json )
	{
		Scope = scope;
		Fields = scope == "player" ? schema.Player : scope == "server" ? schema.Server : schema.Tables[scope];
		if ( json is null )
		{
			Document["v"] = JsonValue.Create( 1L );
			Document["next"] = JsonValue.Create( 1L );
			Document["types"] = new JsonObject();
			Document["rows"] = new JsonArray();
		}
		else
		{
			if ( json.Length > MaximumLength ) throw new Exception( "Saved data exceeds the file quota." );
			Document = SuperuserJson.Parse( json );
			SuperuserJson.Fields( Document, "v,next,types,rows", scope );
			if ( SuperuserJson.Long( Document, "v", scope ) != 1 ) throw new Exception( "Unknown data version." );
		}
		_next = SuperuserJson.Long( Document, "next", scope );
		if ( _next < 1 || _next > 1000000000000000L ) throw new Exception( "Invalid table sequence." );
		_items = SuperuserJson.Array( Document, "rows", scope == "server" ? 1 : scope == "player" ? MaximumLength : MaximumRows, scope );
		_types = SuperuserJson.Object( Document, "types", scope );
		if ( _types.Count > 256 ) throw new Exception( "Too many stored field types." );
		LoadRows();
		Migrate();
		_size = Document.ToJsonString().Length;
		if ( _size > MaximumLength ) throw new Exception( "Saved data exceeds the file quota." );
	}

	void LoadRows()
	{
		long previous = 0;
		for ( var i = 0; i < _items.Count; i++ )
		{
			var row = SuperuserJson.Item( _items, i, Scope );
			var id = SuperuserJson.Text( row, "$", 20, Scope );
			if ( Scope == "player" && !SuperuserSteamId.IsValid( id ) || Scope == "server" && id != "" || _rows.ContainsKey( id ) || row.Count > 1025 )
				throw new Exception( "Invalid or duplicate data row." );
			if ( Scope != "player" && Scope != "server" )
			{
				if ( !SuperuserArgumentParser.IsInteger( id ) ) throw new Exception( "Invalid row ID." );
				var n = SuperuserArgumentParser.ReadInteger( id );
				if ( n <= previous || n >= _next || n.ToString() != id ) throw new Exception( "Invalid table order." );
				previous = n;
			}
			_rows.Add( id, row );
			Ids.Add( id );
		}
	}

	void Migrate()
	{
		foreach ( var name in Fields.Keys )
		{
			if ( !_types.ContainsKey( name ) || SuperuserJson.Text( _types, name, 16, Scope ) == Fields[name].Kind ) continue;
			// A different type has its own cell. Keep the dormant one intact for a rollback.
			_types[name] = JsonValue.Create( Fields[name].Kind );
			Resets.Add( name );
			Dirty = true;
		}
	}

	public SBDataField Field( string name )
	{
		if ( !Fields.ContainsKey( name ) ) throw new Exception( "Undeclared field: " + name );
		return Fields[name];
	}

	public SBValue Get( string id, SBDataField field )
	{
		if ( !_rows.ContainsKey( id ) ) return field.Initial();
		var cell = field.Cell;
		if ( !_rows[id].ContainsKey( cell ) ) return field.Initial();
		if ( !_types.ContainsKey( field.Name ) ) throw new Exception( "Stored field has no type." );
		var text = SuperuserJson.Text( _rows[id], cell, SBDataField.MaximumText, Scope );
		return SBDataField.Scalar( field.Kind, new SBValue( field.Kind, text ) );
	}

	void Changed( string id, string field )
	{
		Revision++;
		Dirty = true;
		ChangedId = id;
		ChangedField = field;
		_query = null;
	}

	bool Reserve( int delta )
	{
		if ( delta > 0 && Store is not null && !Store.ModuleRoom( _size + delta ) )
		{
			Problem = "Module storage full: remaining space is reserved for server data.";
			return false;
		}
		if ( _size + delta > MaximumLength || Quota is not null && !Quota.Reserve( Scope, _size + delta ) )
		{
			Problem = "Data quota reached (491520 characters per file, 2097152 per module).";
			return false;
		}
		_size += delta;
		return true;
	}

	JsonObject NewRow( string id )
	{
		if ( Scope != "player" && Ids.Count >= MaximumRows )
		{
			Problem = "Data row quota reached (2048).";
			return null;
		}
		var row = new JsonObject();
		row["$"] = JsonValue.Create( id );
		return row;
	}

	void Insert( string id, JsonObject row )
	{
		_rows.Add( id, row );
		Ids.Add( id );
		_items.Add( row );
	}

	SBValue Set( string id, SBDataField field, SBValue value, bool reset )
	{
		var name = field.Name;
		var cell = field.Cell;
		var present = _rows.ContainsKey( id );
		if ( reset && (!present || !_rows[id].ContainsKey( cell )) ) return field.Initial();
		var row = present ? _rows[id] : NewRow( id );
		if ( row is null ) return field.Initial();
		var before = row[cell];
		if ( !reset && before is not null && before.GetValue<string>() == value.Text ) return value;
		var addType = !_types.ContainsKey( name );
		if ( addType && _types.Count >= 256 )
		{
			Problem = "Stored field quota reached (256).";
			return field.Initial();
		}
		var node = reset ? null : JsonValue.Create( value.Text );
		// Names are ASCII identifiers. Count JSON escaping on the one changed scalar, not the entire table.
		var delta = present ? 0 : row.ToJsonString().Length + (Ids.Count == 0 ? 0 : 1);
		if ( addType ) delta += name.Length + field.Kind.Length + 5 + (_types.Count == 0 ? 0 : 1);
		if ( before is not null ) delta -= before.ToJsonString().Length + cell.Length + 4;
		if ( !reset ) delta += node.ToJsonString().Length + cell.Length + 4;
		if ( !Reserve( delta ) ) return Get( id, field );
		if ( addType ) _types[name] = JsonValue.Create( field.Kind );
		if ( !present ) Insert( id, row );
		if ( reset )
		{
			row.Remove( cell );
			if ( row.Count == 1 && Scope == "player" ) Delete( id );
		}
		else row[cell] = node;
		// Storing a default explicitly affects future migrations, not today's observers.
		Dirty = true;
		var previous = before is null ? field.Initial().Text : before.GetValue<string>();
		if ( previous != value.Text ) Changed( id, name );
		return value;
	}

	void Delete( string id )
	{
		_size -= _rows[id].ToJsonString().Length + (Ids.Count == 1 ? 0 : 1);
		Quota?.Account( Scope, _size );
		var index = Ids.IndexOf( id );
		_items.RemoveAt( index );
		Ids.RemoveAt( index );
		_rows.Remove( id );
	}

	public SBValue Refuse( string name, List<SBValue> args, string problem )
	{
		Problem = problem;
		// Returning 0 for a throttled lookup would tell the script it is safe to insert a duplicate.
		if ( name == "db.find" || name == "db.next" || name == "db.top" )
			throw Over is null ? new Exception( problem ) : Over( problem );
		if ( name == "db.delete" ) return SBDataValue.Bool( false );
		if ( name == "db.set" ) return Get( args[1].Text, Field( args[2].Text ) );
		if ( name.StartsWith( "db." ) ) return SBDataValue.Int( 0 );
		if ( Scope == "server" ) return Get( "", Field( args[0].Text ) );
		return Get( SBDataValue.Handle( args[0] ), Field( args[1].Text ) );
	}

	public SBValue Data( string name, List<SBValue> args )
	{
		Problem = null;
		var player = Scope == "player";
		var id = player ? SBDataValue.Handle( args[0] ) : "";
		var field = Field( args[player ? 1 : 0].Text );
		if ( name == "data.get" || name == "data.server" ) return Get( id, field );
		if ( name == "data.reset" ) return Set( id, field, field.Initial(), true );
		var input = args[player ? 2 : 1];
		if ( input.Text.Length > SBDataField.MaximumText ) return Refuse( name, args, "Data strings hold at most 512 characters." );
		var value = name == "data.add" || name == "data.addServer" ? field.Add( Get( id, field ), input ) : SBDataField.Scalar( field.Kind, input );
		return Set( id, field, value, false );
	}

	public SBValue Db( string name, List<SBValue> args )
	{
		Problem = null;
		if ( name == "db.count" ) return SBDataValue.Int( Ids.Count );
		if ( name == "db.clear" )
		{
			var count = Ids.Count;
			if ( count == 0 ) return SBDataValue.Int( 0 );
			_rows.Clear();
			_types.Clear();
			_items.Clear();
			Ids.Clear();
			_size = Document.ToJsonString().Length;
			Quota?.Account( Scope, _size );
			Changed( "", "" );
			return SBDataValue.Int( count );
		}
		if ( name == "db.insert" )
		{
			if ( _next >= 1000000000000000L ) return Refuse( name, args, "Row IDs exhausted." );
			var key = _next.ToString();
			var row = NewRow( key );
			if ( row is null || !Reserve( row.ToJsonString().Length + (Ids.Count == 0 ? 0 : 1) + (_next + 1).ToString().Length - key.Length ) ) return SBDataValue.Int( 0 );
			Insert( key, row );
			Document["next"] = JsonValue.Create( ++_next );
			Changed( key, "" );
			return new SBValue( "int", key );
		}
		if ( name == "db.id" || name == "db.top" || name == "db.find" || name == "db.next" )
			return (_query ??= new SBDbQuery( this )).Call( name, args );
		var id = SBDataField.Scalar( "int", args[1] ).Text;
		var exists = _rows.ContainsKey( id );
		if ( name == "db.has" ) return SBDataValue.Bool( exists );
		if ( name == "db.delete" )
		{
			if ( !exists ) return SBDataValue.Bool( false );
			Delete( id );
			Changed( id, "" );
			return SBDataValue.Bool( true );
		}
		if ( !exists ) throw new Exception( "Missing table row." );
		var field = Field( args[2].Text );
		if ( name == "db.get" ) return Get( id, field );
		if ( args[3].Text.Length > SBDataField.MaximumText ) return Refuse( name, args, "Data strings hold at most 512 characters." );
		if ( name == "db.set" ) return Set( id, field, SBDataField.Scalar( field.Kind, args[3] ), false );
		throw new Exception( "Unknown table operation." );
	}
}
