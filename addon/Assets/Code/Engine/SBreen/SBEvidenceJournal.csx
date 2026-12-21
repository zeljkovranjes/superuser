/// <summary>Version-scoped journal. IDs are generated here; scripts cannot supply a file name or edit another module's rows.</summary>
public sealed class SBEvidenceJournal
{
	const int MaximumEntries = 128;
	public JsonArray Entries => _rows;
	Dictionary<string, long> _arrival = new Dictionary<string, long>();
	public long Arrival( string id ) => _arrival.ContainsKey( id ) ? _arrival[id] : 0;
	const int MaximumClips = 48;
	const long Lifetime = 7 * 86400;
	SBInstance _script;
	string _module;
	string _file;
	JsonObject _root;
	JsonArray _rows;
	List<string> _obsolete = new List<string>();
	long _sweep;
	SuperuserRateLimiter _writes = new SuperuserRateLimiter( 12, 2 );
	SuperuserRateLimiter _views = new SuperuserRateLimiter( 2, 0.5 );
	SuperuserRateLimiter _captures = new SuperuserRateLimiter( 4, 4.0 / 60.0 );

	public SBEvidenceJournal( SBInstance script )
	{
		_script = script;
		_module = script.Program.Id;
		_file = (script.Registry ? "" : "local-") + "sbreen-events-" + script.Program.Version.Replace( '.', '_' );
		var text = script.State.ReadModuleData( _module, _file );
		if ( text is null )
		{
			_root = new JsonObject();
			_root["schema"] = JsonValue.Create( 1 );
			_rows = new JsonArray();
			_root["rows"] = _rows;
		}
		else
		{
			_root = SuperuserJson.Parse( text );
			if ( _root["schema"].GetValue<int>() != 1 ) throw new Exception( "Unsupported observation journal version." );
			_rows = SuperuserJson.Array( _root, "rows", MaximumEntries, "Observation journal" );
		}
		var clips = new HashSet<string>();
		for ( int i = 0; i < _rows.Count; i++ )
		{
			var row = SuperuserJson.Item( _rows, i, "Observation journal" );
			if ( !SBParser.IsId( Get( row, "id" ) ) || !SuperuserSteamId.IsValid( Get( row, "target" ) ) ) throw new Exception( "Invalid observation record." );
			var clip = Get( row, "clip" );
			if ( clip == "" ) continue;
			if ( !SBParser.IsId( clip ) ) throw new Exception( "Invalid recording key." );
			clips.Add( File( clip ) );
		}
		// Interrupted writes cannot orphan a recording indefinitely. Never sweep other versions or a damaged index.
		foreach ( var name in script.State.Data.ModuleData.Names( script.State.Store, _module ) )
			if ( name.StartsWith( _file + ".c" ) && !clips.Contains( name ) ) _obsolete.Add( name );
	}

	static string Id( string prefix ) => prefix + Guid.NewGuid().ToString().Replace( "-", "" );
	string File( string id ) => _file + "." + id;
	public static string Get( JsonObject row, string key ) => row[key] is null ? "" : row[key].GetValue<string>();
	public static bool Current( JsonObject row ) => Get( row, "clip" ) != "" && row["until"].GetValue<long>() > SuperuserHostState.Now();
	public bool Writable() => !_script.State.IsMigrated && _writes.Allow( "writes", RealTime.NowDouble, 1 );
	bool Visible( JsonObject row ) => !_script.State.Vanish.IsVanished( Get( row, "target" ) );

	public JsonObject Find( string id )
	{
		for ( int i = _rows.Count - 1; i >= 0; i-- )
		{
			var row = (JsonObject)_rows[i];
			if ( Get( row, "id" ) == id ) return Visible( row ) ? row : null;
		}
		return null;
	}

	public SBValue Query( bool count, List<SBValue> args )
	{
		var start = count ? 0 : 1;
		var index = count ? -1L : SuperuserArgumentParser.ReadInteger( args[0].Text );
		var category = args.Count > start ? args[start].Text : "";
		var target = args.Count > start + 1 ? args[start + 1].Text : "";
		var since = args.Count > start + 2 ? SuperuserArgumentParser.ReadInteger( args[start + 2].Text ) : 0L;
		var search = args.Count > start + 3 ? args[start + 3].Text.Trim() : "";
		var matched = 0;
		for ( int i = _rows.Count - 1; i >= 0; i-- )
		{
			var row = (JsonObject)_rows[i];
			if ( row["at"].GetValue<long>() < since || (category != "" && category != Get( row, "category" ))
				|| (target != "" && target != Get( row, "target" )) || !Visible( row ) ) continue;
			if ( search != "" && Get( row, "summary" ).IndexOf( search, System.StringComparison.OrdinalIgnoreCase ) < 0
				&& Get( row, "name" ).IndexOf( search, System.StringComparison.OrdinalIgnoreCase ) < 0 ) continue;
			if ( matched++ == index ) return SBDataValue.Text( Get( row, "id" ) );
		}
		return count ? SBDataValue.Int( matched ) : SBDataValue.Text( "" );
	}

	bool Commit( string text = null )
	{
		text ??= _root.ToJsonString();
		return text.Length <= SuperuserModuleData.MaximumLength && _script.State.WriteModuleData( _module, _file, text ) is null;
	}

	void Retire( string clip )
	{
		if ( clip == "" ) return;
		var name = File( clip );
		if ( _script.State.WriteModuleData( _module, name, null ) is not null && _obsolete.Count < SuperuserModuleData.MaximumFiles ) _obsolete.Add( name );
	}

	public string Append( Connection target, string category, string summary, string detail )
	{
		if ( !SBParser.IsId( category ) || string.IsNullOrWhiteSpace( summary ) || !Writable() ) return "";
		var id = Id( "e" );
		var row = new JsonObject();
		row["id"] = JsonValue.Create( id );
		row["target"] = JsonValue.Create( target.SteamId.ToString() );
		row["name"] = JsonValue.Create( SBChatText.Clean( target.DisplayName, 64 ) );
		row["at"] = JsonValue.Create( SuperuserHostState.Now() );
		row["actor"] = JsonValue.Create( _script.IsCommand ? SuperuserHostState.PlayerId( _script.Caller ) : "" );
		row["category"] = JsonValue.Create( category );
		row["summary"] = JsonValue.Create( SBChatText.Clean( summary, 256 ) );
		row["details"] = JsonValue.Create( SBChatText.Clean( detail, 1024 ) );
		_rows.Add( row );
		List<JsonObject> removed = null;
		var text = _root.ToJsonString();
		while ( _rows.Count > MaximumEntries || text.Length > SuperuserModuleData.MaximumLength - 4096 )
		{
			removed ??= new List<JsonObject>();
			removed.Add( (JsonObject)_rows[0] );
			_rows.RemoveAt( 0 );
			text = _root.ToJsonString();
		}
		if ( !Commit( text ) )
		{
			_rows.RemoveAt( _rows.Count - 1 );
			if ( removed is not null ) for ( int i = removed.Count - 1; i >= 0; i-- ) _rows.Insert( 0, removed[i] );
			return "";
		}
		if ( removed is not null ) foreach ( var old in removed )
		{
			_arrival.Remove( Get( old, "id" ) );
			Retire( Get( old, "clip" ) );
		}
		_arrival[id] = _script.State.Menu.Audit.NextArrival;
		_script.State.Menu.Bump( "audit" );
		_script.State.Menu.Bump( "profile" );
		return id;
	}

	// At most one notification receipt per successful append. Leave the original observation intact on storage failure.
	public void Subtitle( string id, string value )
	{
		var row = Find( id );
		if ( row is null || _script.State.IsMigrated || value == "" || row["subtitle"] is not null ) return;
		row["subtitle"] = JsonValue.Create( SBChatText.Clean( value, 48 ) );
		if ( !Commit() ) row.Remove( "subtitle" );
	}

	public bool Replace( JsonObject row, JsonObject next )
	{
		var index = _rows.IndexOf( row );
		if ( next is null ) _rows.RemoveAt( index );
		else _rows[index] = next;
		if ( !Commit() )
		{
			if ( next is null ) _rows.Insert( index, row );
			else _rows[index] = row;
			return false;
		}
		var clip = Get( row, "clip" );
		if ( next is null || clip != Get( next, "clip" ) ) Retire( clip );
		_script.State.Menu.Bump( "audit" );
		_script.State.Menu.Bump( "profile" );
		return true;
	}

	public bool DeleteClip( JsonObject row )
	{
		if ( Get( row, "clip" ) == "" ) return false;
		var next = (JsonObject)row.DeepClone();
		next.Remove( "clip" );
		next.Remove( "until" );
		return Replace( row, next );
	}

	public bool ReserveClip() => Writable() && _captures.Allow( "capture", RealTime.NowDouble, 1 );

	public bool SaveClip( JsonObject row, JsonObject payload )
	{
		if ( payload is null || Current( row ) ) return false;
		var text = payload.ToJsonString();
		var clip = Id( "c" );
		if ( text.Length > SBEvidenceTransfer.Maximum - 512 || _script.State.WriteModuleData( _module, File( clip ), text ) is not null ) return false;
		var next = (JsonObject)row.DeepClone();
		next["clip"] = JsonValue.Create( clip );
		next["until"] = JsonValue.Create( SuperuserHostState.Now() + Lifetime );
		if ( !Replace( row, next ) ) { Retire( clip ); return false; }
		_sweep = 0;
		return true;
	}

	public bool Open( JsonObject row, SuperuserHost host )
	{
		if ( !Current( row ) || !_views.Allow( "viewer", RealTime.NowDouble, 1 ) ) return false;
		var text = _script.State.ReadModuleData( _module, File( Get( row, "clip" ) ) );
		if ( string.IsNullOrEmpty( text ) || text.Length > SBEvidenceTransfer.Maximum ) return false;
		var payload = SuperuserJson.Parse( text );
		if ( Get( payload, "map" ) != SuperuserReplayMap.Key( host.Scene ) ) return false;
		var actors = SuperuserJson.Array( payload, "actors", 32, "Recording" );
		for ( int i = actors.Count - 1; i >= 0; i-- )
		{
			var actor = (JsonObject)actors[i];
			if ( !Visible( actor ) ) actors.RemoveAt( i );
			else actor.Remove( "target" );
		}
		return SBEvidenceTransfer.Send( host, _script.Caller, _script.Permission, payload );
	}

	public void Sweep()
	{
		var now = SuperuserHostState.Now();
		if ( now < _sweep || _script.State.IsMigrated ) return;
		_sweep = now + 60;
		if ( _obsolete.Count != 0 )
		{
			var i = _obsolete.Count - 1;
			if ( _script.State.WriteModuleData( _module, _obsolete[i], null ) is null ) { _obsolete.RemoveAt( i ); _sweep = now + 1; }
		}
		var kept = 0;
		for ( int i = _rows.Count - 1; i >= 0; i-- )
		{
			var row = (JsonObject)_rows[i];
			if ( Get( row, "clip" ) == "" || Current( row ) && ++kept <= MaximumClips ) continue;
			if ( DeleteClip( row ) ) _sweep = now + 1;
			break;
		}
	}
}
