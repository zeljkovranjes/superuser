/// <summary>Only literal metadata is shared with the renderer. Rows, authors and permissions stay host-authoritative.</summary>
public sealed class SBRecordSchema
{
	public string Id;
	public string Singular;
	public string Parts;
	public string Perm;
	public string Scope;
	public bool Spatial;
	public string EditorSource;
	public bool Templates;
	public bool RegisteredTools;
	public List<SBRecordVariant> Variants = new List<SBRecordVariant>();
	Dictionary<string, SBRecordVariant> _types = new Dictionary<string, SBRecordVariant>();

	public static bool ShortText( string value ) => !string.IsNullOrWhiteSpace( value ) && value.Trim() == value && SBChatText.Clean( value, 64 ) == value;

	public static string Label( SBViewWire node, string field, int position )
	{
		var value = node.Arg( field, position, "" );
		if ( !ShortText( value ) ) throw new Exception( "Use a single-line " + field + " of 1–64 characters." );
		return value;
	}

	public static SBRecordSchema Read( SBViewWire node )
	{
		var schema = new SBRecordSchema();
		schema.Id = node.Arg( "id", 0, "" );
		schema.Singular = Label( node, "singular", 1 );
		schema.Parts = Label( node, "parts", 2 );
		schema.Perm = node.Arg( "perm", -1, "" );
		schema.Spatial = node.Arg( "spatial", 3, "false" ) == "true";
		schema.EditorSource = node.Arg( "editor", -1, "" );
		schema.Scope = node.Arg( "scope", 4, "server" );
		schema.Templates = node.Arg( "templates", 5, "false" ) == "true";
		if ( node.Kind != "ui.collection" || !SBParser.IsId( schema.Id ) || !SuperuserKey.IsValid( schema.Perm ) || !schema.Perm.StartsWith( node.Module + "." ) )
			throw new Exception( "A collection needs a local id and a management permission in this module." );
		if ( schema.Scope != "server" && schema.Scope != "map" ) throw new Exception( "Choose server or map scope." );
		if ( node.Children is not null ) foreach ( var child in node.Children ) schema.Add( child );
		return schema;
	}

	public SBRecordVariant Variant( string id ) => _types.ContainsKey( id ) ? _types[id] : null;

	public void Add( SBViewWire node )
	{
		if ( node.Spec.Args.ContainsKey( "perm" ) ) throw new Exception( "Set the permission on the collection, not its children." );
		if ( node.Kind == "ui.variant" )
		{
			var variant = new SBRecordVariant( node );
			if ( Variants.Count >= 48 || _types.ContainsKey( variant.Id ) ) throw new Exception( "Use up to 48 unique variant keys." );
			_types.Add( variant.Id, variant );
			Variants.Add( variant );
			return;
		}
		var parent = Variant( node.Arg( "variant", 0, "" ) );
		if ( node.Kind != "ui.attribute" || parent is null ) throw new Exception( "Declare the variant before its attributes." );
		if ( parent.Fields.Count >= 8 ) throw new Exception( "A variant accepts up to eight attributes." );
		var field = new SBRecordField( node );
		foreach ( var other in parent.Fields ) if ( other.Id == field.Id ) throw new Exception( "Duplicate attribute: " + field.Id );
		parent.Fields.Add( field );
		if ( field.Kind == "list" && field.Options == "registered_tools" ) RegisteredTools = true;
	}

	public void Validate( JsonObject row )
	{
		SuperuserJson.Fields( row, "id,name,color,priority,shape,parts", Singular );
		if ( !SBParser.IsId( SuperuserJson.Text( row, "id", 48, Singular ) ) ) throw new Exception( "Invalid record id." );
		if ( !ShortText( SuperuserJson.Text( row, "name", 64, Singular ) ) ) throw new Exception( "Use a name of 1–64 characters, without surrounding spaces." );
		var color = SuperuserJson.Text( row, "color", 7, Singular );
		if ( color.Length != 7 || SuperuserPrefixColor.ParseHex( color ) < 0 ) throw new Exception( "Use a #rrggbb color." );
		var priority = SuperuserJson.Long( row, "priority", Singular );
		if ( priority < -1000000 || priority > 1000000 ) throw new Exception( "Priority must be between -1000000 and 1000000." );
		var shape = SuperuserJson.Text( row, "shape", 1024, Singular );
		if ( Spatial ? !SBGeometry.Valid( shape ) : shape != "" ) throw new Exception( "Invalid shape for this collection." );
		var parts = SuperuserJson.Array( row, "parts", 48, Singular );
		var seen = new HashSet<string>();
		for ( int i = 0; i < parts.Count; i++ )
		{
			var part = SuperuserJson.Item( parts, i, Parts );
			var variant = Variant( SuperuserJson.Text( part, "type", 48, Parts ) );
			if ( variant is null ) throw new Exception( "Unknown variant." );
			if ( !variant.Repeatable && !seen.Add( variant.Id ) ) throw new Exception( variant.Title + " cannot be repeated." );
			variant.Validate( part );
		}
	}
}
