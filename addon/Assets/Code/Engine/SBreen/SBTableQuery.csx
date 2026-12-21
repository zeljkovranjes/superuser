/// <summary>Private, read-only projection. The caller picks a declared table, never a script or a permission.</summary>
public sealed class SBTableQuery
{
	const int Page = 8;
	const int Limit = 128;
	const int DisplayBudget = 120000;
	JsonArray _rows = new JsonArray();
	JsonObject _metrics = new JsonObject();
	HashSet<string> _ids = new HashSet<string>();
	int _count;
	int _size;
	bool _more;
	string _subject;
	public string Permission;
	JsonObject _meter;
	List<JsonObject> _entries;
	Dictionary<string, SBArchiveLinks> _links;
	int _start;

	public static JsonObject Read( SuperuserHostState state, Connection caller, string module, string key, string subject )
	{
		var actor = SuperuserHostState.PlayerId( caller );
		if ( actor is null || !state.IsReady || state.FindPlayer( actor ) != caller || !state.IsStaff( actor ) ) throw new Exception( "Staff access required." );
		foreach ( var script in state.Modules.Scripts.Active )
		{
			if ( script.Program.Id != module || !script.Enabled( "" ) ) continue;
			foreach ( var spec in script.Program.Ui )
			{
				if ( spec.Kind != "ui.records" ) continue;
				var declaration = new SBViewWire { Spec = spec };
				if ( declaration.Arg( "key", 0, "" ) != key ) continue;
				if ( !state.Has( actor, declaration.Arg( "perm", -1, "" ) ) ) break;
				// Only the inspector accepts a selection. Keep the optional profile scope and validate it independently.
				var layout = declaration.Arg( "layout", -1, "" );
				if ( (layout == "feed" || layout == "summary") && string.IsNullOrEmpty( subject ) ) break;
				var inspector = declaration.Arg( "archive", -1, "" ) != "" && layout == "inspector";
				var selection = "";
				if ( inspector )
				{
					if ( subject is null || subject.Length > 54 ) break;
					var slash = subject.IndexOf( '/' );
					if ( slash >= 0 )
					{
						selection = subject.Substring( slash + 1 );
						if ( !SBArchiveEntry.ValidId( selection ) || declaration.Arg( "events", -1, "" ) == "" ) break;
						subject = subject.Substring( 0, slash );
					}
				}
				if ( subject != "" && (!state.SeesPlayers( actor ) || !SuperuserSteamId.IsValid( subject ) || SuperuserMenuPlayerLists.Hidden( state, actor, subject )) ) break;
				var table = new SBTableQuery { Permission = declaration.Arg( "perm", -1, "" ) };
				table._subject = subject;
				if ( declaration.Arg( "archive", -1, "" ) != "" )
				{
					if ( script.Archive is null || !state.Has( actor, SuperuserPermissions.AuditRead ) ) break;
					if ( selection != "" )
					{
						table._rows = script.Archive.Events( caller, table.Permission, subject, selection, declaration.Arg( "eventSource", -1, "" ), declaration.Arg( "cue", -1, "" ) );
						return table.Result();
					}
					var rules = declaration.Arg( "groups", -1, "" ).Split( ',' );
					var columns = new HashSet<int>();
					if ( inspector ) foreach ( var pair in declaration.Arg( "fields", -1, "" ).Split( ',' ) )
					{
						var parts = pair.Split( ':' );
						if ( parts.Length == 2 && parts[1].Length == 1 && parts[1][0] >= '0' && parts[1][0] <= '7' ) columns.Add( parts[1][0] - '0' );
					}
					int used = 0;
					foreach ( var entry in script.Archive.List( caller, table.Permission ) )
					{
						if ( subject != "" && entry.Target != subject ) continue;
						var row = new JsonObject();
						row["id"] = JsonValue.Create( entry.Id );
						row["label"] = JsonValue.Create( entry.Title );
						row["avatar"] = JsonValue.Create( entry.Target );
						row["badge"] = JsonValue.Create( entry.Badge );
						row["group"] = JsonValue.Create( entry.Category( rules ) );
						if ( inspector )
						{
							row["created"] = JsonValue.Create( entry.Created );
							row["duration"] = JsonValue.Create( entry.End - entry.Start );
							row["bytes"] = JsonValue.Create( entry.Bytes );
							var fields = new JsonArray();
							for ( int i = 0; i < entry.Fields.Count; i++ ) fields.Add( JsonValue.Create( columns.Contains( i ) ? entry.Fields[i] : "" ) );
							row["fields"] = fields;
						}
						else
						{
							row["subtitle"] = JsonValue.Create( SuperuserUtc.ToDateTime( entry.Created ).ToString( "yyyy-MM-dd HH:mm:ss" ) + " UTC" );
							row["detail"] = JsonValue.Create( Math.Round( entry.End - entry.Start, 1 ) + "s   " + ((entry.Bytes + 1023) / 1024) + " KiB" );
						}
						table._rows.Add( row );
						used += entry.Bytes;
					}
					var result = table.Result();
					if ( declaration.Arg( "storage", -1, "" ) != "" && script.Archive.Capacity > 0 )
					{
						result["used"] = JsonValue.Create( used );
						result["capacity"] = JsonValue.Create( script.Archive.Capacity );
					}
					return result;
				}
				if ( !script.Listens( "ui.query" ) ) break;
				var journal = declaration.Arg( "journal", -1, "" );
				if ( journal == "" ) return table.Project( script, caller, actor, key );
				if ( script.Evidence is null || !state.Has( actor, SuperuserPermissions.AuditRead ) ) break;
				if ( layout == "feed" )
				{
					table._entries = script.Evidence.Feed( actor, subject, journal );
					if ( table._entries.Count == 0 ) return table.Result();
					table._links = SBArchiveLinks.For( state, caller, module, true );
					return table.Project( script, caller, actor, key );
				}
				table._rows = script.Evidence.Rows( actor, subject, journal );
				return table.Result();
			}
		}
		throw new Exception( "Table access denied." );
	}

	JsonObject Project( SBInstance script, Connection caller, string actor, string key )
	{
		var args = new List<SBValue> { new SBValue( "player", actor ), SBDataValue.Text( key ), SBDataValue.Int( 0 ) };
		script.Query = this;
		try
		{
			for ( _start = 0; _start < Limit; _start += Page )
			{
				_count = 0;
				_more = false;
				args[2] = SBDataValue.Int( _start );
				script.Observer( "ui.query", args, caller );
				if ( script.Failed ) throw new Exception( "Table query failed." );
				if ( !_more || _size > DisplayBudget ) break;
			}
		}
		finally
		{
			script.Query = null;
			script.Appearance?.EndRun();
		}
		return Result();
	}

	JsonObject Result()
	{
		var result = new JsonObject();
		result["version"] = JsonValue.Create( 1 );
		result["error"] = JsonValue.Create( "" );
		result["rows"] = _rows;
		result["metrics"] = _metrics;
		if ( _meter is not null ) result["meter"] = _meter;
		if ( _more ) result["truncated"] = JsonValue.Create( true );
		return result;
	}

	static string Field( List<SBValue> args, int index, int limit ) => index < args.Count ? SBChatText.Clean( args[index].Text, limit ) : "";

	string Entry( long index, string field )
	{
		if ( _entries is null || index < 0 || index >= _entries.Count ) return "";
		var entry = _entries[(int)index];
		switch ( field )
		{
			case "id": case "actor": case "summary": case "details": case "status": case "subtitle":
				return SBEvidenceJournal.Get( entry, field );
		}
		if ( !field.StartsWith( "detail:" ) ) return "";
		var key = field.Substring( 7 );
		if ( !SBParser.IsId( key ) ) return "";
		var text = SBEvidenceJournal.Get( entry, "details" );
		var token = key + "=";
		var start = 0;
		while ( start < text.Length )
		{
			var at = text.IndexOf( token, start, System.StringComparison.Ordinal );
			if ( at < 0 ) break;
			start = at + token.Length;
			if ( at > 0 && text[at - 1] != ' ' ) continue;
			var end = text.IndexOf( ' ', start );
			return end < 0 ? text.Substring( start ) : text.Substring( start, end - start );
		}
		return "";
	}

	// A script may format or skip an observation, not invent its time, replay command or subject.
	bool Attach( JsonObject row, string id )
	{
		for ( int i = _start; i < _entries.Count && i < _start + Page; i++ )
		{
			var entry = _entries[i];
			if ( SBEvidenceJournal.Get( entry, "id" ) != id ) continue;
			row["at"] = JsonValue.Create( SuperuserMenuJson.Ticks( entry["at"].GetValue<long>() ) );
			if ( _links is not null && _links.ContainsKey( id ) && _links[id].Target == _subject )
			{
				row["archiveId"] = JsonValue.Create( _links[id].Id );
				row["archiveCommand"] = JsonValue.Create( _links[id].Command );
			}
			return true;
		}
		return false;
	}

	public SBValue Emit( string name, List<SBValue> args )
	{
		if ( name == "ui.subject" ) return SBDataValue.Text( _subject );
		if ( name == "ui.entry" ) return SBDataValue.Text( Entry( SuperuserArgumentParser.ReadInteger( args[0].Text ), args[1].Text ) );
		if ( name == "ui.more" ) { _more = true; return null; }
		if ( name == "ui.meter" )
		{
			var amount = SuperuserArgumentParser.ReadNumber( args[1].Text );
			var max = SuperuserArgumentParser.ReadNumber( args[2].Text );
			if ( max <= 0 ) return null;
			_meter = new JsonObject();
			_meter["label"] = JsonValue.Create( Field( args, 0, 32 ) );
			_meter["value"] = JsonValue.Create( args[1].Text );
			_meter["maximum"] = JsonValue.Create( args[2].Text );
			_meter["percent"] = JsonValue.Create( (int)Math.Clamp( 100 * amount / max, 0, 100 ) );
			_meter["tone"] = JsonValue.Create( Field( args, 3, 12 ) );
			return null;
		}
		if ( name == "ui.metric" )
		{
			var key = Field( args, 0, 32 );
			if ( key == "" || _metrics.Count >= 8 && !_metrics.ContainsKey( key ) ) return null;
			var value = Field( args, 1, 48 );
			if ( _metrics.ContainsKey( key ) && args[1].Kind == "int" )
			{
				var previous = _metrics[key].GetValue<string>();
				if ( SuperuserArgumentParser.IsNumber( previous ) ) value = SuperuserArgumentParser.Format( SuperuserArgumentParser.ReadNumber( previous ) + SuperuserArgumentParser.ReadNumber( value ) );
			}
			_metrics[key] = JsonValue.Create( value );
			return null;
		}
		var id = Field( args, 0, 128 );
		if ( name != "ui.item" || id == "" || id != args[0].Text || id.Contains( ',' ) || _count >= Page || _size > DisplayBudget || !_ids.Add( id ) ) return null;
		var row = new JsonObject();
		if ( _entries is not null && !Attach( row, id ) ) return null;
		row["id"] = JsonValue.Create( id );
		row["label"] = JsonValue.Create( Field( args, 1, 128 ) );
		row["subtitle"] = JsonValue.Create( Field( args, 2, 512 ) );
		row["badge"] = JsonValue.Create( Field( args, 3, 80 ) );
		row["group"] = JsonValue.Create( Field( args, 4, 48 ) );
		row["detail"] = JsonValue.Create( Field( args, 5, _entries is null ? 256 : 1024 ) );
		if ( _entries is null )
		{
			row["avatar"] = JsonValue.Create( Field( args, 6, 20 ) );
			row["thumbnail"] = JsonValue.Create( SBAppearanceInfo.Image( Field( args, 7, 256 ) ) );
			row["actions"] = JsonValue.Create( Field( args, 8, 320 ) );
		}
		if ( args.Count > 9 ) row["tone"] = JsonValue.Create( Field( args, 9, 12 ) );
		_size += row.ToJsonString().Length;
		if ( _size > DisplayBudget )
		{
			if ( _entries is null ) throw new Exception( "Table exceeds its display budget." );
			// Long snapshots should truncate older observations, never disable the producing module.
			_more = true;
			return null;
		}
		_rows.Add( row );
		_count++;
		return null;
	}
}
