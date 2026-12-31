/// <summary>The working copy belongs to the Studio, not to a pending save or a selected editor tab.</summary>
public sealed class SBStudioProject
{
	public const string Main = "main.sbreen";
	public string Id = "";
	public string Hash = "";
	public string Active = Main;
	public bool Registry;
	public bool Follow;
	public bool Localizing;
	public int Revision;
	public Dictionary<string, string> Files = new Dictionary<string, string>();
	public Dictionary<string, int> Carets = new Dictionary<string, int>();
	public SBResult Result;
	public SBProgram LastGood;
	Dictionary<string, string> _saved = new Dictionary<string, string>();
	Dictionary<string, string> _measured = new Dictionary<string, string>();
	Dictionary<string, int> _bytes = new Dictionary<string, int>();
	Dictionary<string, SBStudioTokens> _tokens = new Dictionary<string, SBStudioTokens>();

	public static SBStudioProject Draft( string template )
	{
		var draft = new SBStudioProject();
		draft.Files[Main] = SBStudioTemplates.Source( template );
		draft._saved[Main] = draft.Files[Main];
		return draft;
	}

	public static SBStudioProject Read( JsonObject item )
	{
		var project = new SBStudioProject();
		project.Id = SuperuserMenuHostRows.Text( item, "id" );
		project.Hash = SuperuserMenuHostRows.Text( item, "hash" );
		project.Registry = SuperuserMenuHostRows.Bool( item, "registry" );
		project.Follow = item.ContainsKey( "follow" ) && item["follow"].GetValue<bool>();
		if ( item["files"] is JsonObject map && map.Count > 0 )
			project.Files = Json.Deserialize<Dictionary<string, string>>( map.ToJsonString() );
		else project.Files[Main] = SuperuserMenuHostRows.Text( item, "source" );
		if ( project.Files.Count > SBCompiler.MaximumFiles || !project.Files.ContainsKey( Main ) ) throw new Exception( "Invalid sBreen project layout." );
		foreach ( var name in project.Files.Keys )
		{
			var text = project.Files[name];
			if ( text is null || text.Length > SBCompiler.MaximumBytes ) throw new Exception( "Invalid file size: " + name );
			project._saved[name] = text;
		}
		return project;
	}

	public bool Dirty()
	{
		if ( Files.Count != _saved.Count ) return true;
		foreach ( var name in Files.Keys )
			if ( !_saved.ContainsKey( name ) || Files[name] != _saved[name] ) return true;
		return false;
	}

	public void Saved( JsonObject answer, Dictionary<string, string> sent )
	{
		Id = SuperuserMenuHostRows.Text( answer, "id" );
		Hash = SuperuserMenuHostRows.Text( answer, "hash" );
		_saved = sent;
		Registry = false;
		Localizing = false;
	}

	public void Edit( string text )
	{
		if ( Registry || Files[Active] == text ) return;
		Files[Active] = text;
		Changed();
	}

	public void RemoveFile( string name )
	{
		Files.Remove( name );
		Carets.Remove( name );
		_tokens.Remove( name );
		_measured.Remove( name );
		_bytes.Remove( name );
	}

	public void Changed()
	{
		Revision++;
		Result = null;
	}

	// Keep an oversize paste editable, but count UTF-8 and file separators exactly as the compiler does.
	public int Bytes( bool active )
	{
		var size = active ? 0 : Files.Count - 1;
		foreach ( var name in Files.Keys )
			if ( (name == Active) == active ) size += Measure( name );
		return size;
	}

	int Measure( string name )
	{
		var text = Files[name];
		var bytes = 0;
		if ( !_measured.ContainsKey( name ) ) bytes = SBCompiler.Bytes( text );
		else
		{
			var old = _measured[name];
			if ( old == text ) return _bytes[name];
			bytes = SBStudioSource.Measure( old, text, _bytes[name] );
		}
		_measured[name] = text;
		_bytes[name] = bytes;
		return bytes;
	}

	public void Check()
	{
		if ( Result is not null ) return;
		Result = SBCompiler.Project( Files, _tokens );
		if ( Result.Program is not null ) LastGood = Result.Program;
	}

	public static string FileName( string input )
	{
		var name = input.Trim().ToLowerInvariant();
		if ( name.EndsWith( ".sbreen" ) ) name = name.Substring( 0, name.Length - 7 );
		return name.Length <= 40 && SBParser.IsId( name ) ? name + ".sbreen" : "";
	}

	public JsonObject Identity()
	{
		var json = new JsonObject();
		json["id"] = JsonValue.Create( Id );
		json["hash"] = JsonValue.Create( Hash );
		return json;
	}

	public JsonObject Payload( string category )
	{
		var json = new JsonObject();
		json["id"] = JsonValue.Create( Result.Program.Id );
		var map = new JsonObject();
		foreach ( var name in Files.Keys ) map[name] = JsonValue.Create( Files[name] );
		json["files"] = map;
		if ( category == "" )
		{
			json["hash"] = JsonValue.Create( Result.Program.Id == Id ? Hash : "" );
			if ( Localizing && Result.Program.Id == Id ) json["customize"] = JsonValue.Create( true );
		}
		else
		{
			json["category"] = JsonValue.Create( category );
			json["source"] = JsonValue.Create( SBCompiler.Join( Files ) );
		}
		return json;
	}
}
