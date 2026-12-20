/// <summary>Compact JSON for admin snapshots, portable deltas and small checked edit batches.</summary>
public static class SBStatWire
{
	public const int MaxImport = 120000;
	public const int MaximumItems = 16384;
	const int MaximumFields = 4096;

	static JsonArray Pairs( Dictionary<string, string> fields )
	{
		var pairs = new JsonArray();
		foreach ( var key in fields.Keys )
		{
			pairs.Add( JsonValue.Create( key ) );
			pairs.Add( JsonValue.Create( fields[key] ) );
		}
		return pairs;
	}

	public static string Patch( Dictionary<string, string> fields )
	{
		var data = new JsonObject();
		data["fields"] = Pairs( fields );
		return data.ToJsonString();
	}

	public static Dictionary<string, string> ReadFields( JsonObject data )
	{
		var fields = new Dictionary<string, string>();
		var pairs = SuperuserJson.Texts( data, "fields", MaximumFields * 2, 512, "stats" );
		if ( pairs.Count == 0 || pairs.Count % 2 != 0 ) throw new Exception( "Expected field/value pairs." );
		for ( int i = 0; i < pairs.Count; i += 2 )
		{
			if ( string.IsNullOrWhiteSpace( pairs[i] ) || fields.ContainsKey( pairs[i] ) ) throw new Exception( "Missing or repeated stat key." );
			fields.Add( pairs[i], pairs[i + 1] );
		}
		return fields;
	}

	public static JsonArray Changes( Dictionary<string, Dictionary<string, string>> overrides )
	{
		var rows = new JsonArray();
		foreach ( var id in overrides.Keys )
		{
			var item = new JsonObject();
			item["id"] = JsonValue.Create( id );
			item["fields"] = Pairs( overrides[id] );
			rows.Add( item );
		}
		return rows;
	}

	public static Dictionary<string, Dictionary<string, string>> ReadChanges( JsonObject data )
	{
		var result = new Dictionary<string, Dictionary<string, string>>();
		var rows = SuperuserJson.Array( data, "changes", MaximumItems, "stats" );
		for ( int i = 0; i < rows.Count; i++ )
		{
			var row = SuperuserJson.Item( rows, i, "stats" );
			SuperuserJson.Fields( row, "id,fields", "stats" );
			var id = SuperuserJson.Text( row, "id", 512, "stats" );
			if ( string.IsNullOrWhiteSpace( id ) || result.ContainsKey( id ) ) throw new Exception( "Missing or repeated catalog ID." );
			result.Add( id, ReadFields( row ) );
		}
		return result;
	}

	public static string Export( Dictionary<string, Dictionary<string, string>> overrides )
	{
		var data = new JsonObject();
		data["version"] = JsonValue.Create( 1 );
		data["changes"] = Changes( overrides );
		return data.ToJsonString();
	}

	public static JsonObject Item( SBStatItem item )
	{
		var row = new JsonObject();
		row["id"] = JsonValue.Create( item.Id );
		row["name"] = JsonValue.Create( item.Name );
		row["category"] = JsonValue.Create( item.Category );
		row["icon"] = JsonValue.Create( item.Icon );
		var fields = new JsonArray();
		foreach ( var field in item.Fields )
		{
			var values = new JsonArray();
			values.Add( JsonValue.Create( field.Id ) );
			values.Add( JsonValue.Create( field.Key ) );
			values.Add( JsonValue.Create( field.Label ) );
			values.Add( JsonValue.Create( field.Kind ) );
			values.Add( JsonValue.Create( field.Default ) );
			values.Add( JsonValue.Create( SuperuserArgumentParser.Format( field.Min ) ) );
			values.Add( JsonValue.Create( SuperuserArgumentParser.Format( field.Max ) ) );
			foreach ( var choice in field.Choices ) values.Add( JsonValue.Create( choice ) );
			fields.Add( values );
		}
		row["fields"] = fields;
		return row;
	}

	static SBStatItem ReadItem( JsonObject row )
	{
		var item = new SBStatItem();
		item.Id = SuperuserJson.Text( row, "id", 512, "stats" );
		item.Name = SuperuserJson.Text( row, "name", 512, "stats" );
		item.Category = SuperuserJson.Text( row, "category", 512, "stats" );
		item.Icon = SuperuserJson.Text( row, "icon", 512, "stats" );
		var fields = SuperuserJson.Array( row, "fields", MaximumFields, "stats" );
		for ( int i = 0; i < fields.Count; i++ )
		{
			if ( fields[i] is not JsonArray values || values.Count < 7 || values.Count > 519 ) throw new Exception( "Invalid field metadata." );
			var field = new SBStatField();
			field.Id = values[0].GetValue<string>();
			field.Key = values[1].GetValue<string>();
			field.Label = values[2].GetValue<string>();
			field.Kind = values[3].GetValue<string>();
			field.Default = values[4].GetValue<string>();
			var low = values[5].GetValue<string>();
			var high = values[6].GetValue<string>();
			if ( !SuperuserArgumentParser.IsNumber( low ) || !SuperuserArgumentParser.IsNumber( high ) ) throw new Exception( "Invalid field range." );
			field.Min = SuperuserArgumentParser.ReadNumber( low );
			field.Max = SuperuserArgumentParser.ReadNumber( high );
			for ( int j = 7; j < values.Count; j++ ) field.Choices.Add( values[j].GetValue<string>() );
			item.Fields.Add( field );
		}
		return item;
	}

	public static int Append( SBStatSnapshot snapshot, JsonObject reply )
	{
		var revision = SuperuserJson.Text( reply, "binding", 32, "stats" );
		if ( snapshot.Revision == "" )
		{
			snapshot.Revision = revision;
			snapshot.Profiles = SuperuserJson.Texts( reply, "profiles", 16, 32, "stats" );
			snapshot.Active = SuperuserJson.Text( reply, "active", 32, "stats" );
			snapshot.Overrides = ReadChanges( reply );
		}
		else if ( snapshot.Revision != revision ) throw new Exception( "Catalog changed. Refresh before continuing." );
		var rows = SuperuserJson.Array( reply, "rows", MaximumItems - snapshot.Items.Count, "stats" );
		for ( int i = 0; i < rows.Count; i++ ) snapshot.Items.Add( ReadItem( SuperuserJson.Item( rows, i, "stats" ) ) );
		var next = SuperuserJson.Long( reply, "next", "stats" );
		if ( next != 0 && (rows.Count == 0 || snapshot.Items.Count != next) ) throw new Exception( "Invalid catalog cursor." );
		return (int)next;
	}
}
