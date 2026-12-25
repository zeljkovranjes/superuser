/// <summary>A stream payload is independent of the index. JSON's default encoder escapes non-ASCII, so its length is also the stored byte count.</summary>
public sealed class SBArchiveSnapshot
{
	public const int Maximum = 4194304;
	const int MaximumStreams = 512;
	public SBArchiveEntry Entry;
	public double Cursor;
	public List<SBArchiveStream> Streams = new List<SBArchiveStream>();
	/// <summary>The host's fingerprint of the map being played now. A client can know the same map by another name.</summary>
	public string Place = "";
	/// <summary>Set by the surface that draws the scenery.</summary>
	public string Scenery = "";
	Dictionary<string, SBMotionPath> _paths = new Dictionary<string, SBMotionPath>();
	Dictionary<string, SBArchiveStream> _keys = new Dictionary<string, SBArchiveStream>();
	public SBArchiveStream Stream( string key ) => _keys.ContainsKey( key ) ? _keys[key] : null;

	static bool Matches( string key, List<string> prefixes )
	{
		foreach ( var prefix in prefixes ) if ( key.StartsWith( prefix, System.StringComparison.Ordinal ) ) return true;
		return false;
	}

	public static string Encode( SBBuffers buffers, SBArchiveEntry entry, string keys )
	{
		if ( buffers is null || !entry.Valid() || keys.Length > SBVm.MaximumText ) return null;
		var exact = new HashSet<string>();
		var prefixes = new List<string>();
		if ( keys != "" ) foreach ( var item in keys.Split( ',' ) )
		{
			if ( item == "" ) continue;
			if ( !item.EndsWith( "*" ) ) exact.Add( item );
			else if ( prefixes.Count >= 128 ) return null;
			else prefixes.Add( item.Substring( 0, item.Length - 1 ) );
		}
		// Serialize one ring at a time. An oversized range fails whole, never as a partial snapshot.
		var rows = new List<string>();
		var header = "{\"id\":\"" + entry.Id + "\",\"streams\":[";
		var length = header.Length + 2;
		for ( int i = 0; i < buffers.Size; i++ )
		{
			var key = buffers.Key( i );
			if ( keys != "" && !exact.Contains( key ) && !Matches( key, prefixes ) ) continue;
			var ring = buffers.Ring( key );
			JsonArray row = null;
			for ( int j = 0; j < ring.Count; j++ )
			{
				var time = ring.Time( j );
				if ( time < entry.Start || time > entry.End ) continue;
				if ( row is null ) { row = new JsonArray(); row.Add( JsonValue.Create( key ) ); }
				row.Add( JsonValue.Create( time ) );
				row.Add( JsonValue.Create( ring.At( j ) ) );
			}
			if ( row is null ) continue;
			var text = row.ToJsonString();
			length += text.Length + (rows.Count == 0 ? 0 : 1);
			if ( length > Maximum || rows.Count >= MaximumStreams ) return null;
			rows.Add( text );
		}
		if ( rows.Count == 0 ) return null;
		return header + string.Join( ",", rows ) + "]}";
	}

	static JsonArray Rows( SBArchiveEntry entry, string text )
	{
		if ( string.IsNullOrEmpty( text ) || text.Length > Maximum || text.Length != entry.Bytes ) throw new Exception( "Invalid archive size." );
		var root = SuperuserJson.Parse( text );
		SuperuserJson.Fields( root, "id,streams", "Archive data" );
		if ( SuperuserJson.Text( root, "id", 33, "Archive data" ) != entry.Id ) throw new Exception( "Wrong archive data." );
		var rows = SuperuserJson.Array( root, "streams", MaximumStreams, "Archive data" );
		if ( rows.Count == 0 ) throw new Exception( "Empty archive." );
		return rows;
	}

	// Resolve only the selected clip on demand. A trigger need not be a fixed pre-roll from the first retained pose.
	public static double CueOffset( SBArchiveEntry entry, string text, string cue )
	{
		var rows = Rows( entry, text );
		for ( int i = 0; i < rows.Count; i++ )
		{
			var row = (JsonArray)rows[i];
			if ( row[0].GetValue<string>() == cue ) return new SBArchiveStream( row, entry ).Time( 0 ) - entry.Start;
		}
		return -1;
	}

	public static SBArchiveSnapshot Decode( SBArchiveEntry entry, string text )
	{
		var rows = Rows( entry, text );
		var snapshot = new SBArchiveSnapshot { Entry = entry };
		var count = 0;
		for ( int i = 0; i < rows.Count; i++ )
		{
			var stream = new SBArchiveStream( rows[i] as JsonArray, entry );
			count += stream.Count;
			if ( count > SBBuffers.MaxSlots || snapshot._keys.ContainsKey( stream.Key ) ) throw new Exception( "Invalid archive stream list." );
			snapshot.Streams.Add( stream );
			snapshot._keys.Add( stream.Key, stream );
		}
		return snapshot;
	}

	// Requested only for the selected range. No sample data leaves the host except these bounded labels and times.
	public static JsonArray Events( SBArchiveEntry entry, string text, string fallback, string cue )
	{
		var events = new JsonArray();
		var key = entry.Events == "" ? fallback.Replace( "{target}", entry.Target ) : entry.Events;
		if ( key == "" && cue == "" ) return events;
		var rows = Rows( entry, text );
		SBArchiveStream stream = null;
		var mark = false;
		double time = 0;
		for ( int i = 0; i < rows.Count; i++ )
		{
			var row = rows[i] as JsonArray;
			var name = row[0].GetValue<string>();
			if ( name != key && name != cue ) continue;
			var selected = new SBArchiveStream( row, entry );
			if ( name == key ) stream = selected;
			if ( name == cue && entry.Badge != "" ) { mark = true; time = selected.Time( 0 ); }
		}
		if ( stream is not null )
		{
			var labelIndex = SBDataValue.Int( 0 );
			var toneIndex = SBDataValue.Int( 1 );
			var args = new List<SBValue> { null, null };
			for ( int i = 0; i < stream.Count && events.Count < 128; i++ )
			{
				var at = stream.Time( i );
				args[0] = SBDataValue.Text( stream.At( i ) );
				args[1] = labelIndex;
				var label = SBChatText.Clean( SBDataText.Call( "text.part", args ).Text, 80 );
				if ( label == "" ) continue;
				if ( mark && at == time && label == entry.Badge ) mark = false;
				if ( mark && events.Count == 127 ) break; // Reserve the last slot for the cue.
				if ( mark && at > time ) { AddEvent( events, time - entry.Start, entry.Badge, "" ); mark = false; }
				args[1] = toneIndex;
				AddEvent( events, at - entry.Start, label, SBChatText.Clean( SBDataText.Call( "text.part", args ).Text, 12 ) );
			}
		}
		if ( mark ) AddEvent( events, time - entry.Start, entry.Badge, "" );
		return events;
	}

	static void AddEvent( JsonArray events, double offset, string label, string tone )
	{
		var item = new JsonObject();
		item["offset"] = JsonValue.Create( offset );
		item["label"] = JsonValue.Create( label );
		item["tone"] = JsonValue.Create( tone );
		events.Add( item );
	}

	SBMotionPath Path( SBArchiveStream stream, int index, SBValue field )
	{
		if ( index < 0 || index >= stream.Count ) return null;
		var id = stream.Key + "\n" + index + "\n" + field.Text;
		if ( _paths.ContainsKey( id ) ) return _paths[id];
		if ( _paths.Count >= 1024 ) _paths.Clear();
		return _paths[id] = SBMotionPath.Read( SBDataText.Call( "text.part", new List<SBValue> { SBDataValue.Text( stream.At( index ) ), field } ).Text );
	}

	// A row holds what happened since the row before it, so the next one is needed as well.
	string Motion( SBArchiveStream stream, SBValue field, double at )
	{
		var index = stream.Index( at );
		var pose = SBMotionPath.At( Path( stream, index, field ), Path( stream, index + 1, field ), at );
		if ( pose is null ) return "";
		var first = SBDataText.Call( "text.pack", new List<SBValue> { SBDataValue.Text( "" ), SBDataValue.Text( SBGeometry.Point( pose[0], pose[1], pose[2] ) ) } );
		return SBDataText.Call( "text.pack", new List<SBValue> { first, SBDataValue.Text( SBGeometry.Point( pose[3], pose[4], 0 ) ) } ).Text;
	}

	public SBValue Call( string name, List<SBValue> args )
	{
		if ( name == "archive.current" ) return SBDataValue.Text( Entry.Id );
		if ( name == "archive.cursor" ) return SBDataValue.Number( Cursor );
		if ( name == "archive.map" ) return SBDataValue.Text( Scenery );
		if ( name == "archive.streams" ) return SBDataValue.Int( Streams.Count );
		var key = args[0].Text;
		if ( SBArchiveCatalog.Metadata( name ) ) return SBArchiveEntry.Field( name, key == Entry.Id ? Entry : null );
		if ( name == "archive.key" )
		{
			var offset = SuperuserArgumentParser.ReadInteger( key );
			return SBDataValue.Text( offset >= 0 && offset < Streams.Count ? Streams[(int)offset].Key : "" );
		}
		var stream = Stream( key );
		if ( name == "archive.motion" ) return SBDataValue.Text( stream is null ? "" : Motion( stream, args[1], SuperuserArgumentParser.ReadNumber( args[2].Text ) ) );
		if ( name == "archive.count" ) return SBDataValue.Int( stream is null ? 0 : stream.Count );
		if ( name == "archive.index" ) return SBDataValue.Int( stream is null ? -1 : stream.Index( SuperuserArgumentParser.ReadNumber( args[1].Text ) ) );
		var index = SuperuserArgumentParser.ReadInteger( args[1].Text );
		var found = stream is not null && index >= 0 && index < stream.Count;
		if ( name == "archive.time" ) return SBDataValue.Number( found ? stream.Time( (int)index ) : 0 );
		if ( name == "archive.at" ) return SBDataValue.Text( found ? stream.At( (int)index ) : "" );
		throw new Exception( "Unknown archive read." );
	}
}
