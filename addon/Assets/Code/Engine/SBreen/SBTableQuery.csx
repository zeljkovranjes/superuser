/// <summary>Private, read-only projection. The caller picks a declared table, never a script or a permission.</summary>
public sealed class SBTableQuery
{
	const int Page = 8;
	const int TablePage = 20;
	const int MaxZones = 16;
	const int Limit = 128;
	const int DisplayBudget = 120000;
	const double CacheTtl = 1.5;
	const int CacheMax = 128;
	sealed class CacheEntry { public double Expires; public string Json; }
	static readonly Dictionary<string, CacheEntry> _cache = new Dictionary<string, CacheEntry>();

	// Answers live for seconds, so what expired makes room long before a full cache has to be thrown away.
	static void Remember( string key, double now, string json )
	{
		if ( _cache.Count >= CacheMax )
		{
			var expired = new List<string>();
			foreach ( var k in _cache.Keys ) if ( now >= _cache[k].Expires ) expired.Add( k );
			foreach ( var k in expired ) _cache.Remove( k );
			if ( _cache.Count >= CacheMax ) _cache.Clear();
		}
		_cache[key] = new CacheEntry { Expires = now + CacheTtl, Json = json };
	}

	public static void ClearCache( string module )
	{
		if ( _cache.Count == 0 ) return;
		if ( string.IsNullOrEmpty( module ) ) { _cache.Clear(); return; }
		var prefix = module + "\u001f";
		List<string> drop = null;
		foreach ( var k in _cache.Keys ) if ( k.StartsWith( prefix, System.StringComparison.Ordinal ) ) (drop ??= new List<string>()).Add( k );
		if ( drop is not null ) foreach ( var k in drop ) _cache.Remove( k );
	}
	JsonArray _rows = new JsonArray();
	JsonArray _zones;
	JsonObject _metrics = new JsonObject();
	HashSet<string> _ids = new HashSet<string>();
	int _count;
	int _size;
	bool _more;
	string _subject;
	string _filter = "";
	string _kind = "ui.records";
	int _pageIndex;
	int _columns;
	SuperuserHostState _state;
	string _actor = "";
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
				var declaration = new SBViewWire { Spec = spec };
				if ( spec.Kind == "ui.records" || spec.Kind == "ui.zoneMap" )
				{
					if ( declaration.Arg( "key", 0, "" ) != key ) continue;
				}
				else if ( spec.Kind == "ui.table" )
				{
					if ( declaration.Arg( "query", -1, "" ) != key ) continue;
				}
				else continue;
				if ( !state.Has( actor, declaration.Arg( "perm", -1, "" ) ) ) break;
				var filter = "";
				var pageIndex = 0;
				var target = subject ?? "";
				if ( (spec.Kind == "ui.table" || spec.Kind == "ui.zoneMap") && target.IndexOf( '\u001f' ) >= 0 )
				{
					var parts = target.Split( '\u001f' );
					if ( parts.Length > 3 ) break;
					target = parts[0];
					if ( parts.Length >= 2 && parts[1] != "" )
					{
						var allow = spec.Kind == "ui.table" && declaration.Arg( "filter", -1, "" ) != ""
							|| spec.Kind == "ui.zoneMap" && declaration.Arg( "bind", -1, "" ) != "";
						if ( !allow ) break;
						filter = SBChatText.Clean( parts[1], 128 );
					}
					if ( parts.Length == 3 && parts[2] != "" )
					{
						if ( spec.Kind != "ui.table" || !SuperuserArgumentParser.IsInteger( parts[2] ) ) break;
						pageIndex = (int)Math.Clamp( SuperuserArgumentParser.ReadInteger( parts[2] ), 0, 9 );
					}
				}
				// Only the inspector accepts a selection. Keep the optional profile scope and validate it independently.
				var layout = spec.Kind == "ui.records" ? declaration.Arg( "layout", -1, "" ) : "";
				if ( (layout == "feed" || layout == "summary") && string.IsNullOrEmpty( target ) ) break;
				var inspector = spec.Kind == "ui.records" && declaration.Arg( "archive", -1, "" ) != "" && layout == "inspector";
				var selection = "";
				if ( inspector )
				{
					if ( target.Length > 54 ) break;
					var slash = target.IndexOf( '/' );
					if ( slash >= 0 )
					{
						selection = target.Substring( slash + 1 );
						if ( !SBArchiveEntry.ValidId( selection ) || declaration.Arg( "events", -1, "" ) == "" ) break;
						target = target.Substring( 0, slash );
					}
				}
				if ( target != "" && (!state.SeesPlayers( actor ) || !SuperuserSteamId.IsValid( target ) || SuperuserMenuPlayerLists.Hidden( state, actor, target )) ) break;
				var table = new SBTableQuery { Permission = declaration.Arg( "perm", -1, "" ), _subject = target, _filter = filter, _kind = spec.Kind, _pageIndex = pageIndex, _state = state, _actor = actor };
				if ( spec.Kind == "ui.table" ) table._columns = declaration.Arg( "columns", 0, "" ).Split( ',' ).Length;
				if ( spec.Kind == "ui.zoneMap" ) table._zones = new JsonArray();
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
				if ( journal == "" )
				{
					var seesVanished = state.Vanish.Count == 0 || state.Vanish.MayFind( state, actor );
					// The handler is told who asks, so its answer belongs to that viewer alone.
					var cacheKey = module + "\u001f" + actor + "\u001f" + key + "\u001f" + target + "\u001f" + filter + "\u001f" + pageIndex + "\u001f" + (seesVanished ? "1" : "0");
					var now = RealTime.NowDouble;
					if ( _cache.ContainsKey( cacheKey ) && now < _cache[cacheKey].Expires ) return SuperuserJson.Parse( _cache[cacheKey].Json );
					var fresh = table.Project( script, caller, actor, key );
					Remember( cacheKey, now, fresh.ToJsonString() );
					return fresh;
				}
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
			if ( _kind == "ui.table" || _kind == "ui.zoneMap" )
			{
				_start = _kind == "ui.table" ? _pageIndex * TablePage : 0;
				_count = 0;
				_more = false;
				args[2] = SBDataValue.Int( _start );
				script.Observer( "ui.query", args, caller );
				if ( script.Failed ) throw new Exception( "Table query failed." );
			}
			else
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
		if ( _zones is not null ) result["zones"] = _zones;
		result["metrics"] = _metrics;
		if ( _meter is not null ) result["meter"] = _meter;
		if ( _kind == "ui.table" )
		{
			result["page"] = JsonValue.Create( _pageIndex );
			result["hasMore"] = JsonValue.Create( _more );
		}
		else if ( _more ) result["truncated"] = JsonValue.Create( true );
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

	static string CleanTone( string tone )
	{
		switch ( tone )
		{
			case "muted": case "info": case "ok": case "success": case "warn": case "warning": case "error": case "danger": case "accent": return tone;
			default: return "";
		}
	}

	public SBValue Emit( string name, List<SBValue> args )
	{
		if ( name == "ui.subject" ) return SBDataValue.Text( _subject );
		if ( name == "ui.filter" ) return SBDataValue.Text( _filter );
		if ( name == "ui.entry" ) return SBDataValue.Text( Entry( SuperuserArgumentParser.ReadInteger( args[0].Text ), args[1].Text ) );
		if ( name == "ui.more" ) { _more = true; return null; }
		if ( name == "ui.zone" )
		{
			if ( _zones is null || _zones.Count >= MaxZones ) return null;
			var zoneId = Field( args, 0, 32 );
			var label = Field( args, 1, 48 );
			if ( zoneId == "" || label == "" || !_ids.Add( zoneId ) ) return null;
			var intensity = SuperuserArgumentParser.IsNumber( args[2].Text ) ? Math.Clamp( SuperuserArgumentParser.ReadNumber( args[2].Text ), 0.0, 1.0 ) : 0.0;
			var zone = new JsonObject();
			zone["id"] = JsonValue.Create( zoneId );
			zone["label"] = JsonValue.Create( label );
			zone["intensity"] = JsonValue.Create( Math.Round( intensity, 6 ) );
			if ( args.Count > 3 ) zone["detail"] = JsonValue.Create( Field( args, 3, 64 ) );
			if ( args.Count > 4 ) zone["tip"] = JsonValue.Create( Field( args, 4, 160 ) );
			_zones.Add( zone );
			return null;
		}
		if ( name == "ui.tableRow" )
		{
			if ( _kind != "ui.table" || _count >= TablePage || _size > DisplayBudget ) return null;
			var rowId = Field( args, 0, 128 );
			if ( rowId == "" || rowId != args[0].Text || rowId.Contains( ',' ) || !_ids.Add( rowId ) ) return null;
			if ( SuperuserSteamId.IsValid( rowId ) && _state is not null && SuperuserMenuPlayerLists.Hidden( _state, _actor, rowId ) ) return null;
			var fields = SBDatasets.Unpack( args[1].Text, 128 );
			if ( fields is null || fields.Count == 0 ) return null;
			var cells = new JsonArray();
			for ( int i = 0; i < _columns; i++ ) cells.Add( JsonValue.Create( i < fields.Count ? SBChatText.Clean( fields[i], 128 ) : "" ) );
			var item = new JsonObject();
			item["id"] = JsonValue.Create( rowId );
			item["cells"] = cells;
			var tone = args.Count > 2 ? CleanTone( Field( args, 2, 12 ) ) : "";
			if ( tone != "" ) item["tone"] = JsonValue.Create( tone );
			if ( args.Count > 3 && SuperuserArgumentParser.IsInteger( args[3].Text ) )
			{
				var col = (int)SuperuserArgumentParser.ReadInteger( args[3].Text );
				if ( col >= 0 && col < _columns ) item["badge"] = JsonValue.Create( col );
			}
			if ( args.Count > 4 )
			{
				var tip = Field( args, 4, 160 );
				if ( tip != "" ) item["tip"] = JsonValue.Create( tip );
			}
			_size += item.ToJsonString().Length;
			if ( _size > DisplayBudget ) throw new Exception( "Table exceeds its display budget." );
			_rows.Add( item );
			_count++;
			return null;
		}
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
