/// <summary>Archive index row. Script arguments are metadata, never storage keys.</summary>
public sealed class SBArchiveEntry
{
	public string Id;
	public string Title;
	public string Event;
	public string Badge;
	public string Target;
	public long Created;
	public double Start;
	public double End;
	public int Bytes;
	public string Group = "";
	public string Events = "";
	/// <summary>The host's own name for the map: a package, a Workshop ID or a file. Never shown to a script.</summary>
	public string Map = "";
	public List<string> Fields = new List<string>();

	// Decode the author's packed values once at commit, not once per viewer or refresh.
	public bool Describe( string group, string fields, string events )
	{
		if ( group != SBChatText.Clean( group, 48 ) || events != SBChatText.Clean( events, 128 ) || fields.Length > SBVm.MaximumText ) return false;
		Group = group;
		Events = events;
		if ( fields == "" ) return true;
		var args = new List<SBValue> { SBDataValue.Text( fields ), null };
		var count = SuperuserArgumentParser.ReadInteger( SBDataText.Call( "text.parts", args ).Text );
		if ( count < 0 || count > 8 ) return false;
		for ( int i = 0; i < count; i++ )
		{
			args[1] = SBDataValue.Int( i );
			Fields.Add( SBChatText.Clean( SBDataText.Call( "text.part", args ).Text, 96 ) );
		}
		return true;
	}

	public string Category( string[] rules )
	{
		if ( Group != "" ) return Group;
		foreach ( var pair in rules )
		{
			var split = pair.IndexOf( ':' );
			if ( split <= 0 ) continue;
			var key = pair.Substring( 0, split );
			if ( key == Badge || key.EndsWith( "*" ) && Badge.StartsWith( key.Substring( 0, split - 1 ), System.StringComparison.Ordinal ) )
				return pair.Substring( split + 1 );
		}
		return Badge;
	}

	public static bool ValidMap( string map )
	{
		if ( map.Length > 200 || map.Contains( ".." ) || map.StartsWith( "/" ) ) return false;
		foreach ( var c in map ) if ( c < ' ' || c > '~' || c == '\\' || c == '"' ) return false;
		return true;
	}

	public static bool ValidId( string id )
	{
		if ( id.Length != 33 || id[0] != 'a' ) return false;
		for ( int i = 1; i < id.Length; i++ )
			if ( !(id[i] >= '0' && id[i] <= '9') && !(id[i] >= 'a' && id[i] <= 'f') ) return false;
		return true;
	}

	public bool Valid() => ValidId( Id ) && Created > 0 && Created <= SuperuserArgumentParser.MaximumMagnitude
		&& Math.Abs( Start ) <= SuperuserArgumentParser.MaximumMagnitude && Math.Abs( End ) <= SuperuserArgumentParser.MaximumMagnitude && Start <= End
		&& !string.IsNullOrWhiteSpace( Title ) && SBChatText.Clean( Title, 160 ) == Title && SBChatText.Clean( Badge, 64 ) == Badge
		&& SBChatText.Clean( Event, 96 ) == Event && (Target == "" || SuperuserSteamId.IsValid( Target ));

	public JsonObject Write( bool includeIndex = true )
	{
		var row = new JsonObject();
		row["id"] = JsonValue.Create( Id );
		row["title"] = JsonValue.Create( Title );
		row["event"] = JsonValue.Create( Event );
		row["badge"] = JsonValue.Create( Badge );
		row["target"] = JsonValue.Create( Target );
		row["created"] = JsonValue.Create( Created );
		row["start"] = JsonValue.Create( Start );
		row["end"] = JsonValue.Create( End );
		row["bytes"] = JsonValue.Create( Bytes );
		if ( Map != "" ) row["map"] = JsonValue.Create( Map );
		if ( includeIndex && (Group != "" || Fields.Count > 0 || Events != "") )
		{
			var fields = new JsonArray();
			foreach ( var field in Fields ) fields.Add( JsonValue.Create( field ) );
			row["group"] = JsonValue.Create( Group );
			row["fields"] = fields;
			row["events"] = JsonValue.Create( Events );
		}
		return row;
	}

	public static SBArchiveEntry Read( JsonObject row )
	{
		var extended = row.ContainsKey( "fields" );
		var mapped = row.ContainsKey( "map" );
		SuperuserJson.Fields( row, "id,title,event,badge,target,created,start,end,bytes" + (mapped ? ",map" : "") + (extended ? ",group,fields,events" : ""), "Archive" );
		var entry = new SBArchiveEntry();
		if ( mapped ) entry.Map = SuperuserJson.Text( row, "map", 200, "Archive" );
		if ( !ValidMap( entry.Map ) ) throw new Exception( "Invalid archive map." );
		if ( extended )
		{
			entry.Group = SuperuserJson.Text( row, "group", 48, "Archive" );
			entry.Events = SuperuserJson.Text( row, "events", 128, "Archive" );
			if ( entry.Group != SBChatText.Clean( entry.Group, 48 ) || entry.Events != SBChatText.Clean( entry.Events, 128 ) ) throw new Exception( "Invalid archive metadata." );
			var fields = SuperuserJson.Array( row, "fields", 8, "Archive" );
			for ( int i = 0; i < fields.Count; i++ )
			{
				var value = fields[i].GetValue<string>();
				if ( value != SBChatText.Clean( value, 96 ) ) throw new Exception( "Invalid archive field." );
				entry.Fields.Add( value );
			}
		}
		entry.Id = SuperuserJson.Text( row, "id", 33, "Archive" );
		entry.Title = SuperuserJson.Text( row, "title", 160, "Archive" );
		entry.Event = SuperuserJson.Text( row, "event", 96, "Archive" );
		entry.Badge = SuperuserJson.Text( row, "badge", 64, "Archive" );
		entry.Target = SuperuserJson.Text( row, "target", 20, "Archive" );
		entry.Created = SuperuserJson.Long( row, "created", "Archive" );
		entry.Start = row["start"].GetValue<double>();
		entry.End = row["end"].GetValue<double>();
		entry.Bytes = row["bytes"].GetValue<int>();
		if ( !entry.Valid() || entry.Bytes < 1 || entry.Bytes > SBArchiveSnapshot.Maximum ) throw new Exception( "Invalid archive entry." );
		return entry;
	}

	public static SBValue Field( string name, SBArchiveEntry entry )
	{
		switch ( name )
		{
			case "archive.title": return SBDataValue.Text( entry?.Title ?? "" );
			case "archive.event": return SBDataValue.Text( entry?.Event ?? "" );
			case "archive.badge": return SBDataValue.Text( entry?.Badge ?? "" );
			case "archive.target": return SBDataValue.Text( entry?.Target ?? "" );
			case "archive.start": return SBDataValue.Number( entry?.Start ?? 0 );
			case "archive.end": return SBDataValue.Number( entry?.End ?? 0 );
			case "archive.created": return SBDataValue.Int( entry?.Created ?? 0 );
			case "archive.bytes": return SBDataValue.Int( entry?.Bytes ?? 0 );
		}
		throw new Exception( "Unknown archive field." );
	}
}
