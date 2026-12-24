/// <summary>
/// The audit log as the menu's Logs section reads it, on the host: the latest entries kept in memory (loaded from the
/// day files across frames at start, then kept current as entries are written), answered a filtered page at a time
/// (all entries for admin.audit.read, else only the asker's own). How many days are kept is the owners'
/// audit.retention_days setting (the host deletes older day files; kept entries older than it go here too). Owners
/// export a range of days to superuser/exports/, a part a frame.
/// </summary>
public sealed class SuperuserMenuAudit
{
	const int KeptEntries = 5000;
	const int MaximumParts = 2000;
	const float SweepSeconds = 600f;
	const string Folder = "superuser/audit";
	const string ExportFolder = "superuser/exports";

	List<SuperuserMenuLogEntry> _entries = new List<SuperuserMenuLogEntry>();
	Dictionary<string, long> _intents = new Dictionary<string, long>();
	// Advance only when serving a snapshot. A batch can share a stamp, even with whole-second event times.
	long _snapshot;
	public long NextArrival => _snapshot + 1;
	HashSet<string> _outcomes = new HashSet<string>();
	List<string> _parts;
	int _next;
	SuperuserDocumentFile _file;
	SuperuserAuditReader _reader;
	SuperuserDocumentFile _settingsFile = SuperuserDocumentFile.OfKind( "logs", 2 );
	bool _settingsLoaded;
	long _lastExportTicks;
	int _lastExportFiles;
	List<string> _exportParts;
	int _exported;
	string _exportFolder = "";
	Connection _exportFor;
	float _sweptAt = -1000f;
	long _bytes;
	bool _daily;
	string _dayText;
	int _end;
	bool _damaged;
	public bool Exporting => _exportParts is not null;

	public void Converted( SuperuserHostState state )
	{
		_daily = true;
		List( state.Store );
		_next = _parts.Count;
	}

	public string LastExport { get; private set; } = "";

	/// <summary>Whether the kept entries are still loading from disk.</summary>
	public bool IsLoading => _parts is null || _next < _parts.Count || _reader is not null || _dayText is not null;

	public void Update( SuperuserHostState state, SuperuserHost host, SuperuserMenuHost menu )
	{
		if ( !state.IsReady ) return;
		if ( !_settingsLoaded ) LoadSettings( state );
		if ( IsLoading )
		{
			if ( LoadStep( state, host ) ) menu.Bump( "audit" );
			return;
		}

		if ( _exportParts is not null ) ExportStep( state, host, menu );
		else if ( RealTime.Now - _sweptAt >= SweepSeconds )
		{
			_sweptAt = RealTime.Now;
			Sweep( state, menu );
		}
	}

	/// <summary>An entry was written: kept at the front (an outcome hides its intent).</summary>
	public void Audited( SuperuserAuditEntry entry )
	{
		if ( entry is null || !Keep( entry, NextArrival ) ) return;
		var row = SuperuserMenuLogEntry.Audit( entry, 0 );
		// Completing an already visible request is not another event.
		row.Arrival = _intents.ContainsKey( entry.Id ) ? _intents[entry.Id] : NextArrival;
		_entries.Insert( 0, row );
		Trim();
	}

	bool Keep( SuperuserAuditEntry entry, long arrival )
	{
		if ( entry.Stage == SuperuserAuditStage.Outcome ) return _outcomes.Add( entry.Id );
		if ( _intents.ContainsKey( entry.Id ) ) return false;
		_intents[entry.Id] = arrival;
		return true;
	}

	void Trim()
	{
		while ( _entries.Count > KeptEntries )
		{
			var last = _entries[_entries.Count - 1];
			_entries.RemoveAt( _entries.Count - 1 );
			if ( last.Outcome != "" ) _outcomes.Remove( last.Id );
			else _intents.Remove( last.Id );
		}
	}

	// ---- Loading, newest part first, one reader step a frame

	bool LoadStep( SuperuserHostState state, SuperuserHost host )
	{
		if ( _parts is null )
		{
			_daily = state.Storage.Buffered is not null;
			List( state.Store );
			_next = 0;
			return false;
		}

		if ( _daily ) return ReadDay( state, host );
		if ( _reader is null )
		{
			if ( _entries.Count >= KeptEntries ) _next = _parts.Count;
			if ( _next >= _parts.Count ) return true;
			var path = _parts[_next++];
			_file = new SuperuserDocumentFile( SuperuserAuditFormat.Kind, SuperuserAuditFormat.Schema, path );
			_file.Open( state.Store, SuperuserHostState.Now() );
			foreach ( var warning in _file.TakeWarnings() ) state.NotifyStaff( host, warning );
			if ( _file.Error is not null ) state.NotifyStaff( host, $"An audit log file couldn't be read: {_file.Error}" );
			if ( _file.Document is not null ) _reader = new SuperuserAuditReader( _file.Document.Data, Day( path ) );
			return false;
		}

		if ( !_reader.Step() ) return false;
		if ( _reader.Error is not null ) state.NotifyStaff( host, $"An audit log file couldn't be read: {_reader.Error}" );
		else if ( _reader.Skipped > 0 ) state.NotifyStaff( host, $"{_reader.Skipped} damaged entries of the {Day( _file.PathOf( SuperuserDocumentCopies.CopyA ) )} audit log were left out: {string.Join( " ", _reader.Problems )}" );
		var entries = _reader.Error is null ? _reader.Entries : new List<SuperuserAuditEntry>();
		_reader = null;
		// Older than everything kept: appended, the file's newest first
		for ( var i = entries.Count - 1; i >= 0 && _entries.Count < KeptEntries; i-- )
			if ( Keep( entries[i], 0 ) ) _entries.Add( SuperuserMenuLogEntry.Audit( entries[i], 0 ) );
		return !IsLoading;
	}

	// Parse newest first, one bounded batch per frame. A malformed line never hides the rest of the day.
	bool ReadDay( SuperuserHostState state, SuperuserHost host )
	{
		if ( _dayText is null )
		{
			if ( _next >= _parts.Count ) return true;
			_dayText = state.Store.Read( _parts[_next++] ) ?? "";
			_end = _dayText.Length;
			_damaged = false;
		}
		var path = _parts[_next - 1];
		var day = Day( path );
		for ( var i = 0; i < 64 && _end > 0 && _entries.Count < KeptEntries; i++ )
		{
			var start = _dayText.LastIndexOf( '\n', _end - 1 ) + 1;
			var length = _end - start;
			_end = start - 1;
			if ( length == 0 ) continue;
			try
			{
				var entry = SuperuserAuditFormat.ReadEntry( SuperuserJson.Parse( _dayText.Substring( start, length ) ), path );
				if ( SuperuserUtc.Day( entry.Time ) != day ) throw new Exception( "Entry on the wrong day." );
				if ( Keep( entry, 0 ) ) _entries.Add( SuperuserMenuLogEntry.Audit( entry, 0 ) );
			}
			catch ( Exception e )
			{
				if ( _damaged ) continue;
				_damaged = true;
				var failed = state.Store.Write( path + ".corrupt", _dayText );
				state.NotifyStaff( host, $"Damaged log entries in {path} were skipped: {e.Message} {failed}" );
			}
		}
		if ( _entries.Count >= KeptEntries ) _next = _parts.Count;
		if ( _end <= 0 || _entries.Count >= KeptEntries ) _dayText = null;
		return !IsLoading;
	}

	void List( SuperuserStore store )
	{
		_parts = Parts( store );
		_bytes = 0;
		foreach ( var part in _parts ) _bytes += _daily ? store.Size( part ) : store.Size( part + ".a.json" ) + store.Size( part + ".b.json" );
	}

	// Every day part's base path (superuser/audit/2026-12-05.1), newest first
	List<string> Parts( SuperuserStore store )
	{
		if ( _daily ) return SuperuserDailyLog.Parts( store );
		var bases = new List<string>();
		var seen = new HashSet<string>();
		var files = store.Files( Folder );
		for ( var i = 0; i < files.Count && i < SuperuserDayParts.MaximumListed; i++ )
		{
			var name = files[i];
			if ( !name.EndsWith( ".a.json" ) && !name.EndsWith( ".b.json" ) ) continue;
			var path = Folder + "/" + name.Substring( 0, name.Length - ".a.json".Length );
			if ( seen.Add( path ) ) bases.Add( path );
		}

		bases.Sort( ( a, b ) => Compare( b, a ) );
		if ( bases.Count > MaximumParts ) bases.RemoveRange( MaximumParts, bases.Count - MaximumParts );
		return bases;
	}

	// By day, then by part number (2026-12-05 < 2026-12-05.2 < 2026-12-05.10)
	public static int Compare( string a, string b )
	{
		var day = string.CompareOrdinal( Day( a ), Day( b ) );
		return day != 0 ? day : Part( a ).CompareTo( Part( b ) );
	}

	static string Day( string path )
	{
		var name = path.Substring( path.LastIndexOf( '/' ) + 1 );
		return name.Length >= 10 ? name.Substring( 0, 10 ) : name;
	}

	static int Part( string path )
	{
		var name = path.Substring( path.LastIndexOf( '/' ) + 1 );
		if ( name.Length <= 11 ) return 0;
		var part = 0;
		for ( var i = 11; i < name.Length && i < 14; i++ ) part = part * 10 + (name[i] - '0');
		return part;
	}

	// Built once per flag revision, never on Tick. Keep only exact enforcement links, not bundles or replay data.
	int _banVersion = -1;
	Dictionary<string, SuperuserMenuLogEntry> _banFlags = new Dictionary<string, SuperuserMenuLogEntry>();

	public Dictionary<string, SuperuserMenuLogEntry> BanFlags( SuperuserHostState state )
	{
		var version = state.Menu.Version( "canticheat.flags" );
		if ( _banVersion == version ) return _banFlags;
		_banVersion = version;
		_banFlags.Clear();
		var flags = new List<SuperuserMenuLogEntry>();
		state.Modules.InvestigationLogs( flags );
		foreach ( var flag in flags )
		{
			if ( flag.BanId == "" ) continue;
			if ( !_banFlags.ContainsKey( flag.BanId ) || (_banFlags[flag.BanId].ClipId == "" && flag.ClipId != "") )
				_banFlags[flag.BanId] = flag;
		}
		return _banFlags;
	}

	// One pass over the retained, throttled audit. Only the newest blocked account per punishment is displayed.
	public Dictionary<string, SuperuserMenuLogEntry> BlockedJoins( SuperuserHostState state, string actor )
	{
		var matches = new Dictionary<string, SuperuserMenuLogEntry>();
		foreach ( var entry in _entries )
		{
			var refused = entry.Command == "join" && entry.Outcome == "denied";
			var removed = entry.Command == "evasion" && entry.ActorSteamId == "" && entry.Outcome == "success" && entry.MultiTarget is not null;
			if ( (!refused && !removed) || entry.Text == "" || matches.ContainsKey( entry.Text ) ) continue;
			var ban = state.Data.Ledger.ById( entry.Text );
			if ( ban is null || ban.Kind != SuperuserModerationKind.Ban || entry.TargetSteamId == ban.Target ) continue;
			if ( refused ? ban.Ip == "" : entry.MultiTarget.TargetAt( 1 ) != ban.Target ) continue;
			if ( !SuperuserMenuPlayerLists.Hidden( state, actor, entry.TargetSteamId ) ) matches[ban.Id] = entry;
		}
		return matches;
	}

	// ---- Pages

	/// <summary>One page of permitted log streams. No names, counts or group boundaries come from unauthorized rows.</summary>
	public JsonObject Answer( SuperuserHostState state, string actor, SuperuserMenuRequest request )
	{
		var audit = state.Has( actor, SuperuserPermissions.AuditRead );
		var chat = state.Has( actor, SuperuserPermissions.ChatRead );
		var view = audit && state.Has( actor, "canticheat.view" );
		var native = view && state.Menu.ListOwner( "canticheat.flags" ) == "canticheat";
		var flags = native || SBEvidence.Stream( state, actor, "anticheat", null );
		if ( !SuperuserLogFilter.CanRead( request.List, audit, chat, flags ) )
			return SuperuserMenuJson.Failed( "You can't read this log." );
		if ( request.Since > _snapshot || request.Through > _snapshot )
			return SuperuserMenuJson.Failed( "That log snapshot is no longer available." );

		var filter = new SuperuserLogFilter( request, ( string id ) => SuperuserMenuJson.Name( state, id ) );
		var matches = new List<SuperuserMenuLogEntry>();
		if ( filter.Includes( "audit" ) )
		{
			var reports = state.ReportAccess( actor );
			foreach ( var entry in _entries )
			{
				if ( entry.Outcome == "" && _outcomes.Contains( entry.Id ) ) continue;
				if ( !SuperuserLogFilter.CanReadAudit( actor, entry.ActorSteamId, entry.Command, audit, view ) ) continue;
				if ( !reports.AuditVisible( entry.Command, entry.ActorSteamId, entry.TargetSteamId ) ) continue;
				var row = filter.Match( entry );
				if ( row is not null ) matches.Add( row );
			}
		}
		// The other servers' staff actions, tagged with their server. This one's are in its own audit log
		if ( audit && filter.Includes( "network" ) ) AddNetwork( state, matches, filter, "", request.List == "network" );
		state.Activity.Append( matches, filter, audit, chat );
		if ( flags && filter.Includes( "anticheat" ) )
		{
			var findings = new List<SuperuserMenuLogEntry>();
			if ( native ) state.Modules.InvestigationLogs( findings );
			SBEvidence.Stream( state, actor, "anticheat", findings );
			foreach ( var finding in findings )
			{
				if ( SuperuserMenuPlayerLists.Hidden( state, actor, finding.TargetSteamId )
					|| (finding.ActorSteamId != "" && SuperuserMenuPlayerLists.Hidden( state, actor, finding.ActorSteamId )) ) continue;
				var row = filter.Match( finding );
				if ( row is not null ) matches.Add( row );
			}
		}

		if ( request.Through == 0 ) _snapshot++;
		if ( request.Since != 0 )
		{
			// Count individual authorized matches, without sorting, grouping or sending rows.
			var count = new JsonObject();
			count["ok"] = JsonValue.Create( true );
			count["snapshot"] = JsonValue.Create( _snapshot );
			count["new"] = JsonValue.Create( matches.Count );
			return count;
		}
		var window = new SuperuserLogWindow( matches, filter, request, request.Page, SuperuserMenuHost.PageSize );
		// Enrich only the outgoing page, never the shared log index or count-only replies.
		if ( state.SeesPlayers( actor ) )
		{
			foreach ( var item in window.Items )
			{
				if ( item is not JsonObject row ) continue;
				AddRank( state, actor, row, "actorSteamId", "actorRank" );
				AddRank( state, actor, row, "targetSteamId", "targetRank" );
			}
		}
		var answer = SuperuserMenuJson.Page( window.Items, window.Count );
		answer["snapshot"] = JsonValue.Create( request.Through != 0 ? request.Through : _snapshot );
		answer["loading"] = JsonValue.Create( IsLoading && filter.Includes( "audit" ) );
		return answer;
	}

	/// <summary>What the network recorded of server <paramref name="server"/>, and what counts on all of them, for a panel on that server.</summary>
	public JsonObject AnswerNetwork( SuperuserHostState state, SuperuserMenuRequest request, string server )
	{
		var filter = new SuperuserLogFilter( request, ( string id ) => SuperuserMenuJson.Name( state, id ) );
		var matches = new List<SuperuserMenuLogEntry>();
		if ( filter.Includes( "network" ) ) AddNetwork( state, matches, filter, server, true );
		if ( request.Since != 0 )
		{
			var count = new JsonObject();
			count["ok"] = JsonValue.Create( true );
			count["snapshot"] = JsonValue.Create( _snapshot );
			count["new"] = JsonValue.Create( 0 );
			return count;
		}
		var window = new SuperuserLogWindow( matches, filter, request, request.Page, SuperuserMenuHost.PageSize );
		var answer = SuperuserMenuJson.Page( window.Items, window.Count );
		answer["snapshot"] = JsonValue.Create( request.Through != 0 ? request.Through : _snapshot );
		return answer;
	}

	static void AddNetwork( SuperuserHostState state, List<SuperuserMenuLogEntry> matches, SuperuserLogFilter filter, string server, bool own )
	{
		var net = state.Network;
		if ( !net.IsLinked ) return;
		foreach ( var entry in net.Book.Entries() )
		{
			if ( !own && entry.Origin == net.Here ) continue;
			if ( server != "" && entry.Origin != server && !entry.Summary.StartsWith( "Whole network" ) && entry.Action != "config" && entry.Action != "ranks" && entry.Action != "staff" && entry.Action != "unstaff" ) continue;
			var row = filter.Match( SuperuserMenuLogEntry.Network( entry, entry.Origin == server ? "" : entry.Origin == "" ? "Network" : SUNetMenu.Name( net, entry.Origin ) ) );
			if ( row is not null ) matches.Add( row );
		}
	}

	static void AddRank( SuperuserHostState state, string actor, JsonObject row, string idKey, string rankKey )
	{
		var id = row[idKey].GetValue<string>();
		if ( !SuperuserSteamId.IsValid( id ) || SuperuserMenuPlayerLists.Hidden( state, actor, id ) ) return;
		row[rankKey] = JsonValue.Create( SuperuserMenuJson.Title( state, state.Resolver.RankGroup( id ) ) );
	}

	/// <summary>What owners see of the audit log's storage.</summary>
	public JsonObject Store( SuperuserHostState state )
	{
		var json = new JsonObject();
		json["retention"] = JsonValue.Create( state.LogRetentionDays );
		json["minimum"] = JsonValue.Create( SuperuserAuditFormat.MinimumKeptDays );
		json["maximum"] = JsonValue.Create( SuperuserAuditFormat.MaximumKeptDays );
		json["oldest"] = JsonValue.Create( _parts is null || _parts.Count == 0 ? 0 : SuperuserMenuJson.Ticks( DaySeconds( Day( _parts[_parts.Count - 1] ) ) ) );
		json["bytes"] = JsonValue.Create( _bytes );
		ExportFacts( json, LastExport, _lastExportTicks, _lastExportFiles );
		json["exporting"] = JsonValue.Create( Exporting );
		return json;
	}

	// The start of a day file's UTC day; 0 for a name that isn't a date
	static long DaySeconds( string day )
	{
		var parts = day.Split( '-' );
		if ( parts.Length != 3 || parts[0].Length != 4 || parts[1].Length != 2 || parts[2].Length != 2 ) return 0;
		var numbers = new List<int>();
		foreach ( var part in parts )
		{
			var number = 0;
			foreach ( var character in part )
			{
				if ( character < '0' || character > '9' ) return 0;
				number = number * 10 + (character - '0');
			}

			numbers.Add( number );
		}

		if ( numbers[1] < 1 || numbers[1] > 12 || numbers[2] < 1 || numbers[2] > DateTime.DaysInMonth( numbers[0], numbers[1] ) ) return 0;
		return SuperuserUtc.Seconds( new DateTime( numbers[0], numbers[1], numbers[2], 0, 0, 0, DateTimeKind.Utc ) );
	}

	// ---- Retention and export (owners; the commands check that)

	void LoadSettings( SuperuserHostState state )
	{
		_settingsLoaded = true;
		var now = SuperuserHostState.Now();
		_settingsFile.Open( state.Store, now );
		while ( _settingsFile.Document is not null )
		{
			var document = _settingsFile.Document;
			try
			{
				var legacy = document.Schema == 1;
				SuperuserJson.Fields( document.Data, legacy ? "lastExport" : "lastExport,lastExportTicks,lastExportFiles", "logs" );
				var folder = SuperuserJson.Text( document.Data, "lastExport", 256, "logs" );
				var ticks = legacy ? 0 : SuperuserJson.Long( document.Data, "lastExportTicks", "logs" );
				var files = legacy ? 0 : SuperuserJson.Long( document.Data, "lastExportFiles", "logs" );
				if ( ticks < 0 || ticks > DateTime.MaxValue.Ticks || files < 0 || files > int.MaxValue )
					throw new Exception( "Invalid audit export time or file count." );
				LastExport = folder;
				_lastExportTicks = ticks;
				_lastExportFiles = (int)files;
				return;
			}
			catch ( Exception e )
			{
				Log.Warning( "Superuser: the audit export record couldn't be read: " + e.Message );
				if ( !_settingsFile.Reject( state.Store, e.Message, now ) ) return;
			}
		}
	}

	static void ExportFacts( JsonObject json, string folder, long ticks, int files )
	{
		json["lastExport"] = JsonValue.Create( folder );
		json["lastExportTicks"] = JsonValue.Create( ticks );
		json["lastExportFiles"] = JsonValue.Create( files );
	}

	void RecordExport( SuperuserHostState state )
	{
		var ticks = DateTime.UtcNow.Ticks;
		var data = new JsonObject();
		ExportFacts( data, _exportFolder, ticks, _exported );
		if ( _settingsFile.Save( state.Store, data ) is not null ) return;
		LastExport = _exportFolder;
		_lastExportTicks = ticks;
		_lastExportFiles = _exported;
	}

	// Entries kept in memory older than the retention go (the host's cleanup deletes the files), and the files are
	// listed again (after loading), so Logs and its storage facts follow what is on disk
	void Sweep( SuperuserHostState state, SuperuserMenuHost menu )
	{
		var forgot = Forget( SuperuserHostState.Now() - state.LogRetentionDays * SuperuserDuration.Day );
		var parts = _parts.Count;
		var bytes = _bytes;
		List( state.Store );
		_next = _parts.Count;
		if ( forgot ) menu.Bump( "audit" );
		else if ( parts != _parts.Count || bytes != _bytes ) menu.Changed();
	}

	// Kept entries older than the retention go too, so Logs never shows what the files no longer hold
	bool Forget( long cutoff )
	{
		var ticks = SuperuserMenuJson.Ticks( cutoff );
		var any = false;
		for ( var i = _entries.Count - 1; i >= 0; i-- )
		{
			var entry = _entries[i];
			if ( entry.AtTicks >= ticks ) continue;
			_entries.RemoveAt( i );
			if ( entry.Outcome != "" ) _outcomes.Remove( entry.Id );
			else _intents.Remove( entry.Id );
			any = true;
		}

		return any;
	}

	/// <summary>Starts writing the audit of <paramref name="range"/> (24h, 7d, 30d, all) to a new folder under superuser/exports/, a part a frame.</summary>
	public SuperuserCommandResult Export( SuperuserHostState state, Connection caller, string range )
	{
		if ( _exportParts is not null ) return SuperuserCommandResult.Refused( "conflict", "An export is already being written; try again when it's done." );
		var days = range == "24h" ? 1 : range == "7d" ? 7 : range == "30d" ? 30 : range == "all" ? SuperuserAuditFormat.MaximumKeptDays : 0;
		if ( days == 0 ) return SuperuserCommandResult.Refused( "invalid", "Export 24h, 7d, 30d or all." );
		if ( _daily )
		{
			var failed = state.Storage.Buffered.Logs.Flush();
			if ( failed is not null ) return SuperuserCommandResult.Refused( "storage", failed );
		}
		var now = SuperuserHostState.Now();
		var from = SuperuserUtc.Day( now - (long)(days - 1) * 86400 );
		var parts = new List<string>();
		foreach ( var part in Parts( state.Store ) )
			if ( string.CompareOrdinal( Day( part ), from ) >= 0 ) parts.Add( part );
		if ( parts.Count == 0 ) return SuperuserCommandResult.Refused( "nochange", "There is no audit in that range." );
		_exportParts = parts;
		_exported = 0;
		_exportFolder = $"{ExportFolder}/audit-{SuperuserUtc.Day( now )}-{now % 86400}";
		_exportFor = caller;
		state.Menu.Changed();
		return SuperuserCommandResult.Success( $"Exporting {parts.Count} audit file(s) to {_exportFolder}; you'll get a line here when it's written." );
	}

	// One part a frame: its good copy's text, as it is on disk
	void ExportStep( SuperuserHostState state, SuperuserHost host, SuperuserMenuHost menu )
	{
		if ( _exported < _exportParts.Count )
		{
			var path = _exportParts[_exported++];
			if ( path.EndsWith( ".ndjson" ) )
			{
				var text = state.Store.Read( path );
				var error = string.IsNullOrEmpty( text ) ? "it couldn't be read" : state.Store.Write( _exportFolder + "/" + path.Substring( path.LastIndexOf( '/' ) + 1 ), text );
				if ( error is not null ) Finish( state, host, menu, $"The export stopped at {path}: {error}" );
				return;
			}
			var file = new SuperuserDocumentFile( SuperuserAuditFormat.Kind, SuperuserAuditFormat.Schema, path );
			file.Open( state.Store, SuperuserHostState.Now() );
			var failed = file.Text is null ? "it couldn't be read" : state.Store.Write( _exportFolder + "/" + path.Substring( path.LastIndexOf( '/' ) + 1 ) + ".json", file.Text );
			if ( failed is null ) return;
			Finish( state, host, menu, $"The export stopped at {path}: {failed}" );
			return;
		}

		RecordExport( state );
		Finish( state, host, menu, $"Exported {_exportParts.Count} audit file(s) to {_exportFolder}." );
	}

	void Finish( SuperuserHostState state, SuperuserHost host, SuperuserMenuHost menu, string text )
	{
		Log.Info( "Superuser: " + text );
		state.Notify( host, _exportFor, text );
		_exportParts = null;
		_exportFor = null;
		menu.Changed();
	}
}
