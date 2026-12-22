/// <summary>The host supplies the module id separately. Neither a version nor a field can select another file.</summary>
public sealed class SBFields
{
	// '$' cannot occur in a user key. A legacy document has no marker and is already
	// frozen in its own version file. Opening either form does not require a disk write.
	const string Writer = "$writer";
	public JsonObject Values;
	public string Previous = "";
	public string Snapshot;

	public SBFields( string data, string version )
	{
		if ( data is null ) { Values = new JsonObject(); return; }
		var root = SuperuserJson.Parse( data );
		if ( root.ContainsKey( Writer ) )
		{
			var author = SuperuserJson.Text( root, Writer, 20, "sBreen" );
			if ( !SBRegistryWire.Version( author ) ) throw new Exception( "Invalid saved storage version." );
			root.Remove( Writer );
			data = root.ToJsonString();
			if ( author != version ) { Previous = author; Snapshot = data; }
		}
		if ( data.Length > 32768 || root.Count > 128 ) throw new Exception( "Saved module data exceeds the limit. Restore a compatible backup." );
		Values = root;
	}

	// A read-only release inherited the last writer's values. Keep its filename even
	// after the snapshot was staged: the committed directory cannot list it yet.
	public string WriterAt( string version ) => Previous != "" && SBRegistryWire.Newer( version, Previous ) ? Previous : version;

	public string Pack( string version )
	{
		Values[Writer] = JsonValue.Create( version );
		var text = Values.ToJsonString();
		Values.Remove( Writer );
		if ( text.Length > 32768 + Writer.Length + version.Length + 6 ) throw new Exception( "Module storage full." );
		return text;
	}
	public static string File( string version )
	{
		if ( !SBRegistryWire.Version( version ) ) throw new Exception( "Invalid storage release." );
		return "sbreen-kv-" + version.Replace( '.', '_' );
	}

	public static string Field( JsonObject values, string key ) => values.ContainsKey( key ) ? SuperuserJson.Text( values, key, 1024, "sBreen" ) : "";

	public static JsonObject Load( string data ) => new SBFields( data, "" ).Values;
}
