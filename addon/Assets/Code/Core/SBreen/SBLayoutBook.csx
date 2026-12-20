/// <summary>Bounded preset storage, independent of the published layout. Mutations become visible only after a successful journal write.</summary>
public sealed class SBLayoutBook
{
	public const int MaxSaved = 12;
	public const int MaxExamples = 8;
	const int MaxLength = (MaxSaved + 1) * (SBScoreboardLayout.MaxWire + 320);
	public int Revision { get; private set; }
	public SBScoreboardLayout Active { get; private set; }
	public Dictionary<string, SBScoreboardLayout> Saved = new Dictionary<string, SBScoreboardLayout>();

	public static bool ValidName( string name ) => !string.IsNullOrWhiteSpace( name ) && name.Trim() == name && SBChatText.Clean( name, 40 ) == name;

	public static void Add( JsonArray rows, string name, SBScoreboardLayout layout )
	{
		var row = new JsonObject();
		row["name"] = JsonValue.Create( name );
		row["layout"] = layout.Export();
		rows.Add( row );
	}

	public static void ReadRows( JsonArray rows, Dictionary<string, SBScoreboardLayout> target )
	{
		var seen = new HashSet<string>();
		for ( int i = 0; i < rows.Count; i++ )
		{
			var row = SuperuserJson.Item( rows, i, "presets" );
			SuperuserJson.Fields( row, "name,layout", "preset" );
			var name = SuperuserJson.Text( row, "name", 40, "preset" );
			if ( !ValidName( name ) || !seen.Add( name.ToLowerInvariant() ) ) throw new Exception( "Invalid or repeated preset name." );
			target.Add( name, SBScoreboardLayout.Import( SuperuserJson.Object( row, "layout", "preset" ) ) );
		}
	}

	public void Load( string text )
	{
		if ( text is null ) return;
		if ( text.Length > MaxLength ) throw new Exception( "Layout file exceeds the storage limit." );
		var doc = SuperuserJson.Parse( text );
		SuperuserJson.Fields( doc, "version,revision,rows,active", "layouts" );
		var revision = SuperuserJson.Long( doc, "revision", "layouts" );
		if ( SuperuserJson.Long( doc, "version", "layouts" ) != 1 || revision < 1 || revision > 2147483647 ) throw new Exception( "Unsupported layout file." );
		var next = new Dictionary<string, SBScoreboardLayout>();
		ReadRows( SuperuserJson.Array( doc, "rows", MaxSaved, "layouts" ), next );
		var active = SuperuserJson.Object( doc, "active", "layouts" );
		Active = active.Count == 0 ? null : SBScoreboardLayout.Import( active );
		Revision = (int)revision;
		Saved = next;
	}

	public void Commit( int revision, string operation, string name, SBScoreboardLayout layout, Func<string, string> write )
	{
		if ( revision != Revision ) throw new Exception( SBRecordBook.Conflict );
		var publishing = operation == "apply";
		var deleting = operation == "delete";
		if ( !publishing && !deleting && operation != "save" || deleting != (layout is null) ) throw new Exception( "Invalid layout operation." );
		if ( publishing ? name != "" : !ValidName( name ) ) throw new Exception( "Enter a preset name of 1 to 40 characters." );
		if ( deleting && !Saved.ContainsKey( name ) ) throw new Exception( "Select a saved preset." );
		if ( operation == "save" && !Saved.ContainsKey( name ) )
		{
			if ( Saved.Count >= MaxSaved ) throw new Exception( "Remove a preset first. The server keeps up to 12." );
			foreach ( var other in Saved.Keys ) if ( other.ToLowerInvariant() == name.ToLowerInvariant() ) throw new Exception( "That preset already exists with different capitalization." );
		}
		if ( layout is not null ) layout.Encode();
		var active = publishing ? layout : Active;
		var rows = new JsonArray();
		foreach ( var key in Saved.Keys ) if ( key != name ) Add( rows, key, Saved[key] );
		if ( operation == "save" ) Add( rows, name, layout );
		var next = Revision == 2147483647 ? 1 : Revision + 1;
		var doc = new JsonObject();
		doc["version"] = JsonValue.Create( 1 );
		doc["revision"] = JsonValue.Create( next );
		doc["active"] = active is null ? new JsonObject() : active.Export();
		doc["rows"] = rows;
		var text = doc.ToJsonString();
		if ( text.Length > MaxLength ) throw new Exception( "Layout file exceeds the storage limit." );
		var problem = write( text );
		if ( problem is not null ) throw new Exception( problem );
		if ( deleting ) Saved.Remove( name );
		else if ( publishing ) Active = layout;
		else Saved[name] = layout;
		Revision = next;
	}
}
