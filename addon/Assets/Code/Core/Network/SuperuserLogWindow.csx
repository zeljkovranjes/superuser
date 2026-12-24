/// <summary>Sort the authorized matches, cluster repeats around the newest occurrence, then emit only the requested slice.</summary>
public sealed class SuperuserLogWindow
{
	const long RepeatTicks = 50000000L;
	public JsonArray Items { get; private set; } = new JsonArray();
	public int Count { get; private set; }

	public SuperuserLogWindow( List<SuperuserMenuLogEntry> rows, SuperuserLogFilter filter, SuperuserMenuRequest request, int page, int size )
	{
		Count = rows.Count;
		if ( Count == 0 ) return;
		if ( !request.Grouped )
		{
			var start = Math.Min( page, (Count - 1) / size ) * size;
			for ( var i = start; i < Count && i < start + size; i++ ) Items.Add( Entry( rows[i], filter, "", 1, 0 ) );
			return;
		}

		// Stable ties matter: audit times are whole seconds, and several actions may share one.
		var order = new List<int>( rows.Count );
		var sorted = true;
		for ( var i = 0; i < rows.Count; i++ )
		{
			order.Add( i );
			if ( i > 0 && rows[i].AtTicks > rows[i - 1].AtTicks ) sorted = false;
		}
		if ( !sorted ) order.Sort( ( int a, int b ) => rows[a].AtTicks == rows[b].AtTicks ? a.CompareTo( b ) : rows[b].AtTicks.CompareTo( rows[a].AtTicks ) );

		// Count visible rows before slicing. Only expanded groups need to retain individual member indices.
		var latest = new Dictionary<string, int>();
		var counts = new int[rows.Count];
		var expanded = new Dictionary<int, List<int>>();
		for ( var i = 0; i < order.Count; i++ )
		{
			var index = order[i];
			var row = rows[index];
			if ( (i == 0 || rows[order[i - 1]].AtTicks - row.AtTicks > RepeatTicks)
				&& (i + 1 == order.Count || row.AtTicks - rows[order[i + 1]].AtTicks > RepeatTicks) ) continue;
			var key = Key( row );
			var head = latest.ContainsKey( key ) ? latest[key] : -1;
			if ( head < 0 || rows[head].AtTicks - row.AtTicks > RepeatTicks )
			{
				latest[key] = index;
				continue;
			}
			if ( counts[head] == 0 && request.Expanded.Count > 0 && request.Expanded.Contains( rows[head].Kind + ":" + rows[head].Id ) )
				expanded[head] = new List<int> { head };
			counts[head]++;
			counts[index] = -1;
			if ( expanded.ContainsKey( head ) ) expanded[head].Add( index );
			else Count--;
		}

		var first = Math.Min( page, (Count - 1) / size ) * size;
		var end = Math.Min( Count, first + size );
		var offset = 0;
		for ( var i = 0; i < order.Count && offset < end; i++ )
		{
			var index = order[i];
			if ( counts[index] < 0 ) continue;
			var row = rows[index];
			if ( !expanded.ContainsKey( index ) )
			{
				if ( offset >= first ) Items.Add( Entry( row, filter, counts[index] == 0 ? "" : row.Id, counts[index] + 1, 0 ) );
				offset++;
				continue;
			}
			var members = expanded[index];
			for ( var j = Math.Max( 0, first - offset ); j < members.Count && offset + j < end; j++ )
				Items.Add( Entry( rows[members[j]], filter, row.Id, members.Count, j ) );
			offset += members.Count;
		}
	}

	// Length-prefix free text so delimiters in display names cannot merge different identities.
	static string Key( SuperuserMenuLogEntry row )
	{
		var actor = row.ActorSteamId == "" ? "n" + row.ActorName : row.ActorSteamId;
		var target = row.TargetSteamId == "" ? "n" + row.TargetName : row.TargetSteamId;
		var action = row.Command == "" ? row.Text : row.Command;
		return $"{row.Kind}:{actor.Length}:{actor}{target.Length}:{target}{action}";
	}

	static JsonObject Entry( SuperuserMenuLogEntry row, SuperuserLogFilter filter, string group, int count, int index )
	{
		var json = new JsonObject();
		json["kind"] = JsonValue.Create( row.Kind );
		json["id"] = JsonValue.Create( row.Id );
		json["at"] = JsonValue.Create( row.AtTicks );
		json["actorSteamId"] = JsonValue.Create( row.ActorSteamId );
		json["actorName"] = JsonValue.Create( row.ActorName );
		json["targetSteamId"] = JsonValue.Create( row.TargetSteamId );
		json["targetName"] = JsonValue.Create( filter.TargetName( row ) );
		json["command"] = JsonValue.Create( row.Command );
		json["text"] = JsonValue.Create( row.Text );
		json["outcome"] = JsonValue.Create( row.Outcome );
		json["message"] = JsonValue.Create( row.Message );
		if ( row.Origin != "" ) json["origin"] = JsonValue.Create( row.Origin );
		if ( row.Kind == "anticheat" )
		{
			json["clipId"] = JsonValue.Create( row.ClipId );
			if ( row.ArchiveId != "" )
			{
				json["archiveId"] = JsonValue.Create( row.ArchiveId );
				json["archiveCommand"] = JsonValue.Create( row.ArchiveCommand );
			}
			json["review"] = JsonValue.Create( row.Review );
			json["note"] = JsonValue.Create( row.Note );
			json["reviewer"] = JsonValue.Create( row.Reviewer );
		}
		if ( count > 1 )
		{
			json["groupId"] = JsonValue.Create( group );
			json["groupCount"] = JsonValue.Create( count );
			json["groupIndex"] = JsonValue.Create( index );
		}
		return json;
	}
}
