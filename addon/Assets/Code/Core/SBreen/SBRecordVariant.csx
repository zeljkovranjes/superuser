public sealed class SBRecordVariant
{
	public string Id;
	public string Title;
	public string Category;
	public string Trigger;
	public string Icon;
	public string Description;
	public bool Repeatable;
	public bool Quick;
	public List<SBRecordField> Fields = new List<SBRecordField>();

	public SBRecordVariant( SBViewWire node )
	{
		Id = node.Arg( "id", 0, "" );
		Title = SBRecordSchema.Label( node, "title", 1 );
		Category = SBRecordSchema.Label( node, "category", 2 );
		Trigger = SBRecordSchema.Label( node, "trigger", 3 );
		Icon = SBRecordSchema.Label( node, "icon", 4 );
		Description = node.Arg( "description", 5, null );
		Repeatable = node.Arg( "repeatable", 6, "false" ) == "true";
		Quick = node.Arg( "quick", 7, "false" ) == "true";
		if ( !SBParser.IsId( Id ) || SBChatText.Clean( Description, 512 ) != Description ) throw new Exception( "Use a local variant key and single-line description of up to 512 characters." );
		if ( Quick && Repeatable ) throw new Exception( "Only non-repeatable variants can be quick choices." );
	}

	public JsonObject Create()
	{
		var part = new JsonObject();
		part["type"] = JsonValue.Create( Id );
		part["enabled"] = JsonValue.Create( true );
		var config = new JsonObject();
		foreach ( var field in Fields ) config[field.Id] = JsonValue.Create( field.Initial );
		part["config"] = config;
		return part;
	}

	public void Validate( JsonObject part )
	{
		SuperuserJson.Fields( part, "type,enabled,config", Title );
		if ( part["enabled"] is not JsonValue ) throw new Exception( "Specify whether " + Title + " is enabled." );
		part["enabled"].GetValue<bool>();
		var config = SuperuserJson.Object( part, "config", Title );
		if ( config.Count != Fields.Count ) throw new Exception( "Unexpected attributes for " + Title + "." );
		foreach ( var field in Fields ) field.Validate( SuperuserJson.Text( config, field.Id, 4096, Title ) );
	}
}
