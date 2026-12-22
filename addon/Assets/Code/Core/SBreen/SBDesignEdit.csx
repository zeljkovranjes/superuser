/// <summary>The only client-to-server payload. No permissions, schema, published links or storage paths.</summary>
public sealed class SBDesignEdit
{
	public const int Maximum = SBDesign.Maximum * 2 + 1024;
	public string Op { get; private set; }
	public string Name { get; private set; } = "";
	public string Previous { get; private set; } = "";
	public string List { get; private set; }
	public string Entry { get; private set; }
	public int Revision { get; private set; }
	public int Generation { get; private set; }
	public string Id { get; private set; }
	public SBDesign Value { get; private set; }
	public SBDesign Shared { get; private set; }
	public bool ReplacesSaved => Op == "publish" || Op == "release";
	public bool Publishes => Op == "publish" || Op == "release" || Op == "default" || Op == "apply" || Op == "update";

	public static string Forget( string id, int revision, string list, string entry )
	{
		if ( !SuperuserKey.IsValid( list ) || entry is null || entry.Length > SBDesignMetadata.Length || !SBDatasets.ValidText( entry ) ) throw new Exception( "Invalid server list or entry." );
		var json = new JsonObject();
		json["id"] = JsonValue.Create( id );
		json["revision"] = JsonValue.Create( revision );
		json["op"] = JsonValue.Create( "forget" );
		json["list"] = JsonValue.Create( list );
		json["entry"] = JsonValue.Create( entry );
		return json.ToJsonString();
	}

	public static string Encode( string id, int revision, string op, string name, string previous, SBDesign draft, int generation )
	{
		var json = new JsonObject();
		json["id"] = JsonValue.Create( id );
		json["revision"] = JsonValue.Create( revision );
		json["generation"] = JsonValue.Create( generation );
		json["op"] = JsonValue.Create( op );
		json["name"] = JsonValue.Create( name );
		json["previous"] = JsonValue.Create( op == "rename" ? previous : "" );
		json["value"] = op == "save" || op == "publish" || op == "release" || op == "default" || op == "update" ? draft.Local().Object() : new JsonObject();
		json["shared"] = op == "publish" || op == "release" || op == "apply" ? draft.Assignments().Object() : new JsonObject();
		var text = json.ToJsonString();
		if ( text.Length > Maximum ) throw new Exception( "Document request too large." );
		return text;
	}

	public SBDesignEdit( SBDesignSchema schema, string text )
	{
		if ( text.Length > Maximum ) throw new Exception( "Document request too large." );
		var json = SuperuserJson.Parse( text );
		Id = SuperuserJson.Text( json, "id", 32, "edit" );
		var revision = SuperuserJson.Long( json, "revision", "edit" );
		if ( revision < 0 || revision > 2147483647 || Id.Length != 32 ) throw new Exception( "Invalid document request." );
		Revision = (int)revision;
		Op = SuperuserJson.Text( json, "op", 8, "edit" );
		if ( Op == "forget" )
		{
			SuperuserJson.Fields( json, "id,revision,op,list,entry", "edit" );
			List = SuperuserJson.Text( json, "list", SuperuserKey.MaximumLength, "edit" );
			Entry = SuperuserJson.Text( json, "entry", SBDesignMetadata.Length, "edit" );
			return;
		}
		SuperuserJson.Fields( json, "id,revision,generation,op,name,previous,value,shared", "edit" );
		var generation = SuperuserJson.Long( json, "generation", "edit" );
		if ( generation < 0 || generation > int.MaxValue ) throw new Exception( "Invalid settings version." );
		Generation = (int)generation;
		Name = SuperuserJson.Text( json, "name", 40, "edit" );
		Previous = SuperuserJson.Text( json, "previous", 40, "edit" );
		var value = SuperuserJson.Object( json, "value", "edit" );
		if ( Op == "publish" || Op == "release" || Op == "default" || Op == "save" || Op == "update" )
		{
			Value = schema.ReadObject( value, false );
			if ( schema.Shared && Value.Assignments().Values.Count != 0 ) throw new Exception( "Assignments are separate from documents." );
		}
		else if ( Op != "rename" && Op != "delete" && Op != "apply" || value.Count != 0 ) throw new Exception( "Invalid document operation." );
		var shared = SuperuserJson.Object( json, "shared", "edit" );
		if ( Op == "publish" || Op == "release" || Op == "apply" )
		{
			Shared = schema.ReadObject( shared, false );
			if ( Shared.Local().Values.Count != 0 || Op == "apply" && !schema.Shared ) throw new Exception( "Invalid assignments." );
		}
		else if ( shared.Count != 0 ) throw new Exception( "Only publishing assignments can change them." );
	}
}
