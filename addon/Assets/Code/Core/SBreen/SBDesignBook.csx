/// <summary>One revision, one existing module-data write. Published values never follow subsequent private edits.</summary>
public sealed class SBDesignBook
{
	public const int MaxSaved = 12;
	public const int Format = 2;
	public SBDesignMetadata Metadata { get; private set; } = SBDesignMetadata.Empty;
	public Action<SBDesignTransition> Remember;
	string _extensions, _unsupported;
	// Opaque fields belong to a disk snapshot, not to the editor's or module's SBDesign.
	// Private and live snapshots with the same name can hold different future values.
	string _activeFields, _sharedFields;
	Dictionary<string, string> _savedFields, _linkFields;
	public const string Scope = "-documents";
	public const string Conflict = "Another editor changed the documents. Load or reset before overwriting, or save under a new name.";
	public int Revision { get; private set; }
	// Stable for this instance across private saves. Links can change without an active value change.
	public int Published { get; private set; }
	public int Used { get; private set; }
	public string Name { get; private set; } = "";
	public SBDesign Active { get; private set; }
	public SBDesign Shared { get; private set; }
	public SBDesign Current { get; private set; }
	public SBDesign Settings { get; private set; }
	public int Generation { get; private set; }
	public Dictionary<string, SBDesign> Saved = new Dictionary<string, SBDesign>();
	public Dictionary<string, SBDesign> Links = new Dictionary<string, SBDesign>();
	public SBDesignSchema Schema;
	public SBDataQuota Quota;
	public int Maximum => Quota is null ? SuperuserModuleData.MaximumLength : (int)Math.Clamp( Quota.Available( Scope ), 0L, (long)SuperuserModuleData.MaximumLength );

	public SBDesignBook( SBDesignSchema schema ) { Schema = schema; Shared = new SBDesign( schema ); }
	public static string File( bool registry ) => registry ? "sbreen-documents" : "local-sbreen-documents";

	// The settings projection is transient. It never changes the disk revision or a saved copy.
	public bool Seed( Dictionary<string, string> settings )
	{
		if ( Active is not null ) return false;
		var next = Schema.Initial().Copy();
		foreach ( var key in settings.Keys )
		{
			if ( !Schema.Fields.ContainsKey( key ) || next.Values.ContainsKey( key ) ) continue;
			var value = Schema.Fields[key].Check( settings[key], true );
			if ( value is not null ) next.Values.Add( key, value );
		}
		if ( next.Same( Settings ) ) return false;
		next.Export();
		Settings = next;
		Generation = Generation == int.MaxValue ? 1 : Generation + 1;
		return true;
	}

	SBDesign ReadDesign( JsonObject source, out string unknown )
	{
		var design = Schema.ReadObject( source, true, true );
		unknown = null;
		if ( source.Count != design.Values.Count )
		{
			// Strip even rejected known values: they are governed by this schema's migration rules.
			foreach ( var key in Schema.Fields.Keys ) source.Remove( key );
			if ( source.Count != 0 ) unknown = source.ToJsonString();
		}
		return design;
	}

	static string FieldsFor( Dictionary<string, string> fields, string name ) =>
		fields is not null && fields.ContainsKey( name ) ? fields[name] : null;

	static JsonObject DiskObject( SBDesign design, string unknown )
	{
		if ( unknown is null ) return design.Object();
		var json = SuperuserJson.Parse( unknown );
		foreach ( var key in design.Values.Keys ) json[key] = JsonValue.Create( design.Values[key] );
		if ( json.Count > 1024 ) throw new Exception( "A document holds up to 1024 values including fields from newer module versions." );
		return json;
	}

	static void CheckSize( string text )
	{
		if ( text.Length > SBDesign.Maximum ) throw new Exception( "A document holds up to 24576 serialized JSON characters including fields from newer module versions. Shorten its text or edit it with the newer module." );
	}

	// A document has one entry in the pool, even when a saved row and the live copy are identical.
	// The schema reader emits cells in declaration order, independent of the order an editor entered them.
	static int Intern( SBDesign design, string unknown, JsonArray pool, Dictionary<string, int> indices )
	{
		if ( design is null ) return -1;
		var json = DiskObject( design, unknown );
		var text = json.ToJsonString();
		CheckSize( text );
		if ( indices.ContainsKey( text ) ) return indices[text];
		indices.Add( text, pool.Count );
		pool.Add( json );
		return pool.Count - 1;
	}

	static JsonArray Rows( Dictionary<string, SBDesign> values, Dictionary<string, string> fields, JsonArray pool, Dictionary<string, int> indices )
	{
		var rows = new JsonArray();
		foreach ( var name in values.Keys )
		{
			var row = new JsonObject();
			row["name"] = JsonValue.Create( name );
			row["id"] = JsonValue.Create( Intern( values[name], FieldsFor( fields, name ), pool, indices ) );
			rows.Add( row );
		}
		return rows;
	}

	string Encode()
	{
		var json = _extensions is null ? new JsonObject() : SuperuserJson.Parse( _extensions );
		var pool = new JsonArray();
		var indices = new Dictionary<string, int>();
		json["v"] = JsonValue.Create( Format );
		if ( Metadata.Count != 0 ) json["metadata"] = Metadata.Encode();
		var shared = DiskObject( Shared, _sharedFields );
		if ( _sharedFields is not null ) CheckSize( shared.ToJsonString() );
		json["shared"] = shared;
		json["revision"] = JsonValue.Create( Revision );
		json["name"] = JsonValue.Create( Name );
		json["active"] = JsonValue.Create( Intern( Active, _activeFields, pool, indices ) );
		json["links"] = Rows( Links, _linkFields, pool, indices );
		json["saved"] = Rows( Saved, _savedFields, pool, indices );
		json["documents"] = pool;
		return json.ToJsonString();
	}

	static SBDesign At( List<SBDesign> pool, long id )
	{
		if ( id < 0 || id >= pool.Count ) throw new Exception( "Invalid saved document index." );
		return pool[(int)id];
	}

	static Dictionary<string, SBDesign> ReadRows( JsonArray rows, List<SBDesign> pool, string[] unknown, out Dictionary<string, string> fields )
	{
		fields = null;
		var result = new Dictionary<string, SBDesign>();
		for ( int i = 0; i < rows.Count; i++ )
		{
			var row = SuperuserJson.Item( rows, i, "documents" );
			SuperuserJson.Fields( row, "name,id", "document" );
			var name = SuperuserJson.Text( row, "name", 40, "document" );
			if ( !SBDesignSchema.ValidName( name ) || SBDesignSchema.Taken( result, name ) ) throw new Exception( "Invalid or repeated document name." );
			var id = SuperuserJson.Long( row, "id", "document" );
			result.Add( name, At( pool, id ) );
			if ( unknown[(int)id] is not null )
			{
				fields ??= new Dictionary<string, string>();
				fields.Add( name, unknown[(int)id] );
			}
		}
		return result;
	}

	public void Load( string text )
	{
		if ( text is null ) return;
		if ( text.Length > SuperuserModuleData.MaximumLength ) throw new Exception( "Saved document file exceeds the storage limit." );
		var json = SuperuserJson.Parse( text );
		var format = SuperuserJson.Long( json, "v", "documents" );
		if ( format > Format )
		{
			_unsupported = "This document book uses a newer format (" + format + "). Upgrade Superuser to open it. The saved file was not changed.";
			throw new Exception( _unsupported );
		}
		var revision = SuperuserJson.Long( json, "revision", "documents" );
		if ( format < 1 || revision < 1 || revision > 2147483647 ) throw new Exception( "Invalid document book version or revision." );
		var metadata = SBDesignMetadata.Load( json );
		var rows = SuperuserJson.Array( json, "documents", MaxSaved * 2 + 1, "documents" );
		var pool = new List<SBDesign>();
		var unknown = new string[rows.Count];
		for ( int i = 0; i < rows.Count; i++ )
		{
			pool.Add( ReadDesign( SuperuserJson.Item( rows, i, "documents" ), out var extra ) );
			unknown[i] = extra;
		}
		var name = SuperuserJson.Text( json, "name", 40, "documents" );
		var id = SuperuserJson.Long( json, "active", "documents" );
		// Only the former live document owns the legacy assignments. A private row must
		// never become the source of server-wide rules just because it was loaded last.
		var previous = id == -1 ? null : At( pool, id );
		string sharedFields = null;
		var shared = format == 2 ? ReadDesign( SuperuserJson.Object( json, "shared", "documents" ), out sharedFields ).Assignments()
			: previous?.Assignments() ?? new SBDesign( Schema );
		if ( Schema.Shared ) for ( int i = 0; i < pool.Count; i++ ) pool[i] = pool[i].Local();
		var active = id == -1 ? null : At( pool, id );
		var links = ReadRows( SuperuserJson.Array( json, "links", MaxSaved, "documents" ), pool, unknown, out var linkFields );
		var saved = ReadRows( SuperuserJson.Array( json, "saved", MaxSaved, "documents" ), pool, unknown, out var savedFields );
		if ( active is null ? name != "" || links.Count != 0 : !SBDesignSchema.ValidName( name ) ) throw new Exception( "Invalid publication." );
		// Preserve newer releases' top-level values without exposing them through a projection,
		// an import or a metadata callback. Known children are already validated above.
		foreach ( var field in "v,revision,name,active,links,saved,documents,shared,metadata".Split( ',' ) ) json.Remove( field );
		_extensions = json.Count == 0 ? null : json.ToJsonString();
		_sharedFields = sharedFields;
		_activeFields = active is null ? null : unknown[(int)id];
		_linkFields = linkFields;
		_savedFields = savedFields;
		_unsupported = null;
		Metadata = metadata;
		Revision = (int)revision;
		Name = name;
		Active = active;
		Shared = shared;
		Current = active?.WithAssignments( shared );
		Published = active is null ? 0 : Revision;
		Links = links;
		Saved = saved;
		Used = text.Length;
		Quota?.Account( Scope, Used );
	}

	void CarryFields( SBDesignBook next, SBDesignEdit edit )
	{
		next._sharedFields = _sharedFields;
		next._savedFields = _savedFields;
		var rename = edit.Op == "rename";
		var old = rename ? edit.Previous : edit.Name;
		if ( (rename || edit.Op == "delete") && FieldsFor( _savedFields, old ) is not null )
		{
			next._savedFields = new Dictionary<string, string>( _savedFields );
			next._savedFields.Remove( old );
			if ( rename ) next._savedFields.Add( edit.Name, _savedFields[old] );
		}
		if ( _activeFields is null && _linkFields is null ) return;
		// Only previously public snapshots can supply future live fields. A new link
		// to a private copy must not implicitly publish values the editor cannot see.
		var renamedLive = rename && Schema.Shared && (Name == old || Links.ContainsKey( old ));
		var prior = renamedLive && next.Name == edit.Name ? old : next.Name;
		next._activeFields = prior == Name ? _activeFields : FieldsFor( _linkFields, prior );
		if ( next.Links == Links )
		{
			next._linkFields = _linkFields;
			return;
		}
		foreach ( var name in next.Links.Keys )
		{
			prior = renamedLive && name == edit.Name ? old : name;
			var fields = Links.ContainsKey( prior ) ? FieldsFor( _linkFields, prior ) : prior == Name ? _activeFields : null;
			if ( fields is null ) continue;
			next._linkFields ??= new Dictionary<string, string>();
			next._linkFields.Add( name, fields );
		}
	}

	Dictionary<string, SBDesign> Resolve( SBDesignBook next, SBDesignEdit edit )
	{
		var links = new Dictionary<string, SBDesign>();
		foreach ( var key in Schema.References )
		{
			var shared = Schema.Fields[key].Shared;
			var target = (shared ? next.Shared : next.Active).Get( key );
			if ( target == "" || links.ContainsKey( target ) ) continue;
			SBDesign found;
			if ( shared && target == next.Name ) found = next.Active;
			else if ( shared && (edit.Op == "publish" || edit.Op == "update") && target == edit.Name ) found = edit.Value;
			else if ( shared && Links.ContainsKey( target ) ) found = Links[target];
			else if ( shared && target == Name && Active is not null ) found = Active;
			else found = Saved.ContainsKey( target ) ? Saved[target] : Schema.Presets.ContainsKey( target ) ? Schema.Presets[target] : null;
			if ( found is null )
			{
				if ( shared ) throw new Exception( "Choose an existing design for " + next.Shared.Usage( target ) + ". Missing: " + target + "." );
				continue;
			}
			if ( links.Count == MaxSaved ) throw new Exception( "Publish up to 12 linked documents." );
			links.Add( target, found );
		}
		return links;
	}

	void Publish( SBDesignBook next, SBDesignEdit edit )
	{
		next.Shared = edit.Shared ?? Shared;
		var current = Active is null ? (Schema.First == "" ? "Untitled" : Schema.First) : Name;
		if ( edit.Op == "update" && edit.Name != current && !Links.ContainsKey( edit.Name ) )
			throw new Exception( "Choose a live design to update." );
		var assignment = Schema.Shared && current != edit.Name && next.Shared.Usage( edit.Name ) != "";
		if ( edit.Op == "apply" || assignment && edit.Op != "default" && edit.Op != "release" )
		{
			next.Name = current;
			next.Active = Active ?? Settings ?? Schema.Initial();
		}
		else if ( (edit.Op == "publish" || edit.Op == "update") && Schema.Shared && Active is not null && Name != edit.Name )
			throw new Exception( "Assign this design first or make it the default." );
		else
		{
			next.Name = edit.Name;
			next.Active = edit.Value;
		}
		next.Links = Resolve( next, edit );
	}

	bool SamePublication( SBDesignBook other )
	{
		if ( Name != other.Name || !other.Active.Same( Active ) || !Shared.Same( other.Shared ) || Links.Count != other.Links.Count ) return false;
		foreach ( var name in Links.Keys ) if ( !other.Links.ContainsKey( name ) || !Links[name].Same( other.Links[name] ) ) return false;
		return true;
	}

	/// <summary>Returns true only for a changed public projection. The writer is called at most once.</summary>
	public bool Commit( SBDesignEdit edit, Func<string, string> write, bool owner = false )
	{
		if ( _unsupported is not null ) throw new Exception( _unsupported );
		if ( edit.Revision != Revision ) throw new Exception( Conflict );
		var op = edit.Op;
		if ( Settings is not null && (op == "save" || edit.Publishes) && edit.Generation != Generation )
			throw new Exception( "Settings changed. Review the refreshed draft before trying again." );
		var name = edit.Name;
		if ( op != "forget" && !SBDesignSchema.ValidName( name ) ) throw new Exception( "Use 1 to 40 letters, digits, spaces, apostrophes or hyphens for the name." );
		var next = new SBDesignBook( Schema ) { Name = Name, Active = Active, Shared = Shared, Links = Links, Saved = Saved, Metadata = Metadata, _extensions = _extensions };
		var published = edit.Publishes;
		if ( published )
		{
			Publish( next, edit );
			published = !SamePublication( next );
			if ( Schema.Shared && edit.ReplacesSaved && Saved.ContainsKey( name ) && !Saved[name].Same( edit.Value ) )
			{
				next.Saved = new Dictionary<string, SBDesign>( Saved );
				next.Saved[name] = edit.Value;
			}
			else if ( !published ) return false;
			Schema.Validate?.Invoke( edit.Value ?? next.Active );
			if ( published && Remember is not null )
			{
				var metadata = Metadata.Fork();
				Remember( new SBDesignTransition( metadata, Active, next.Active ) );
				next.Metadata = metadata.Freeze();
			}
		}
		else if ( op == "forget" )
		{
			if ( !owner ) throw new Exception( "Only the server owner can forget a server list entry." );
			var metadata = Metadata.Fork();
			metadata.Forget( edit.List, edit.Entry );
			next.Metadata = metadata.Freeze();
		}
		else
		{
			if ( op != "delete" && SBDesignSchema.Taken( Schema.Presets, name ) ) throw new Exception( "Built-in presets are read-only. Choose another name." );
			next.Saved = new Dictionary<string, SBDesign>( Saved );
			if ( op == "delete" || op == "rename" )
			{
				var old = op == "delete" ? name : edit.Previous;
				var usage = Schema.Shared ? Shared.Usage( old ) : "";
				var isDefault = Schema.Shared && Name == old;
				if ( op == "delete" && (isDefault || usage != "") ) throw new Exception( "Reassign before deleting. Used by: " + (isDefault ? "Default" : "") + (isDefault && usage != "" ? ", " : "") + usage + "." );
				if ( !next.Saved.Remove( old ) ) throw new Exception( "Choose a saved document." );
				if ( op == "rename" )
				{
					if ( name == old ) throw new Exception( "Choose a different name." );
					if ( SBDesignSchema.Taken( next.Saved, name ) ) throw new Exception( "That document already exists." );
					next.Saved.Add( name, Saved[old] );
					if ( Schema.Shared && (isDefault || usage != "") )
					{
						if ( name == Name || Links.ContainsKey( name ) ) throw new Exception( "That name is already published." );
						if ( isDefault ) next.Name = name;
						next.Shared = Shared.Rename( old, name );
						next.Shared.Export();
						if ( Links.ContainsKey( old ) )
						{
							next.Links = new Dictionary<string, SBDesign>( Links );
							next.Links.Remove( old );
							next.Links[name] = Links[old];
						}
						published = true;
					}
				}
			}
			else if ( op == "save" )
			{
				if ( !Saved.ContainsKey( name ) && SBDesignSchema.Taken( Saved, name ) ) throw new Exception( "That name is in use with different capitalization." );
				if ( !Saved.ContainsKey( name ) && Saved.Count == MaxSaved ) throw new Exception( "Delete a saved document first. The server keeps up to 12." );
				next.Saved[name] = edit.Value;
			}
			else throw new Exception( "Unknown document operation." );
		}
		next.Revision = Revision == 2147483647 ? 1 : Revision + 1;
		CarryFields( next, edit );
		var text = next.Encode();
		if ( text.Length > Maximum && text.Length > Used ) throw new Exception( $"Storage full: {Used}/{Maximum} characters used; this needs {text.Length}. Delete a saved document or shorten its text." );
		var error = write( text );
		if ( error is not null ) throw new Exception( error );
		Quota?.Account( Scope, text.Length );
		Used = text.Length;
		_sharedFields = next._sharedFields;
		_activeFields = next._activeFields;
		_savedFields = next._savedFields;
		_linkFields = next._linkFields;
		Metadata = next.Metadata;
		Revision = next.Revision;
		if ( published ) Published = Revision;
		Active = next.Active;
		Shared = next.Shared;
		if ( published ) Current = Active.WithAssignments( Shared );
		if ( Active is not null ) Settings = null;
		Name = next.Name;
		Links = next.Links;
		Saved = next.Saved;
		return published;
	}
}
