/// <summary>One module's versioned style document. A write becomes visible only after the host journals it.</summary>
public sealed class SBStyleBook
{
	public const int Limit = SuperuserTokenizer.MaximumTokenLength;
	public const int MaxRows = 256;
	public const int MaxExamples = 48;
	const int MaxLength = 128000;
	Dictionary<string, string> _sources = new Dictionary<string, string>();

	public static bool Valid( string scope, string key, string source )
	{
		if ( source.Length > Limit || SBChatText.Clean( source, Limit ) != source ) return false;
		if ( scope == "rank" ) return SuperuserKey.IsValid( key );
		if ( scope == "player" ) return SuperuserSteamId.IsValid( key );
		return scope == "preset" && key.Length > 0 && key.Length <= 40 && key.Trim() == key && SBChatText.Clean( key, 40 ) == key;
	}

	public string Get( string scope, string key )
	{
		var id = scope + ":" + key;
		return _sources.ContainsKey( id ) ? _sources[id] : "";
	}

	public List<string> Keys( string scope )
	{
		var keys = new List<string>();
		var prefix = scope + ":";
		foreach ( var id in _sources.Keys ) if ( id.StartsWith( prefix ) ) keys.Add( id.Substring( prefix.Length ) );
		return keys;
	}

	public void Load( string text )
	{
		if ( text is null ) return;
		if ( text.Length > MaxLength ) throw new Exception( "Saved styles exceed the storage limit." );
		var json = SuperuserJson.Parse( text );
		if ( SuperuserJson.Long( json, "version", "styles" ) != 1 ) throw new Exception( "Unsupported style document." );
		var rows = SuperuserJson.Array( json, "rows", MaxRows, "styles" );
		var values = new Dictionary<string, string>();
		for ( int i = 0; i < rows.Count; i++ )
		{
			var row = SuperuserJson.Item( rows, i, "styles" );
			var id = SuperuserJson.Text( row, "id", SuperuserKey.MaximumLength + 7, "styles" );
			var source = SuperuserJson.Text( row, "source", Limit, "styles" );
			var split = id.IndexOf( ':' );
			if ( split < 1 || !Valid( id.Substring( 0, split ), id.Substring( split + 1 ), source ) || values.ContainsKey( id ) )
				throw new Exception( "Invalid style assignment." );
			values.Add( id, source );
		}
		_sources = values;
	}

	static void Add( JsonArray rows, string id, string source )
	{
		var row = new JsonObject();
		row["id"] = JsonValue.Create( id );
		row["source"] = JsonValue.Create( source );
		rows.Add( row );
	}

	public bool Save( string scope, string key, string source, Func<string, string> write )
	{
		if ( !Valid( scope, key, source ) ) return false;
		var id = scope + ":" + key;
		if ( Get( scope, key ) == source ) return true;
		if ( _sources.Count >= MaxRows && !_sources.ContainsKey( id ) ) return false;
		var rows = new JsonArray();
		foreach ( var other in _sources.Keys ) if ( other != id ) Add( rows, other, _sources[other] );
		if ( source != "" ) Add( rows, id, source );
		var document = new JsonObject();
		document["version"] = JsonValue.Create( 1 );
		document["rows"] = rows;
		var text = document.ToJsonString();
		if ( text.Length > MaxLength || write( text ) is not null ) return false;
		if ( source == "" ) _sources.Remove( id );
		else _sources[id] = source;
		return true;
	}
}
