/// <summary>One active module's record authority. No file names, map keys, authors or destinations come from clients.</summary>
public sealed class SBRecords
{
	SBInstance _instance;
	SBRecordBook _book;
	string _map;
	string _file;
	string _binding;
	List<JsonObject> _empty = new List<JsonObject>();
	Dictionary<string, string> _centers = new Dictionary<string, string>();
	SuperuserRateLimiter _edits = new SuperuserRateLimiter( 6, 1 );
	SuperuserRateLimiter _travel = new SuperuserRateLimiter( 1, 1 );
	public SBRecordSchema Schema => _instance.Program.Collection;
	public List<JsonObject> Rows => _book is null ? _empty : _book.Rows;
	public int Revision { get; private set; }

	public SBRecords( SBInstance instance )
	{
		_instance = instance;
		if ( Schema is not null ) Tick();
	}

	public void Tick()
	{
		var map = Schema.Scope == "map" ? SuperuserReplayMap.Key( Game.ActiveScene ) : "";
		if ( _map == map ) return;
		_map = map;
		_book = null;
		_centers.Clear();
		var previous = Revision;
		Revision = 0;
		_binding = Guid.NewGuid().ToString( "N" );
		if ( Schema.Scope == "map" && map == "" ) return;
		try
		{
			var next = new SBRecordBook( Schema, map );
			_file = (_instance.Registry ? "" : "local-") + next.FileName;
			var json = _instance.State.ReadModuleData( _instance.Program.Id, _file );
			if ( json is not null ) next.Load( json );
			_book = next;
			// An equal saved revision on a different map still invalidates every compiled contact.
			Revision = previous == next.Revision ? -1 : next.Revision;
		}
		catch ( Exception error )
		{
			// Never replace an unreadable, incompatible or mis-scoped document with an empty one.
			Log.Warning( "[sBreen: " + _instance.Program.Id + "] Cannot load collection: " + error.Message );
		}
	}

	public string Author( string id ) => _book is null ? "" : _book.Author( id );

	public string Center( string id )
	{
		if ( !Schema.Spatial || _book is null ) return "";
		if ( _centers.ContainsKey( id ) ) return _centers[id];
		var row = _book.Find( id );
		if ( row is null ) return "";
		var shape = row["shape"].GetValue<string>();
		var point = SBRecordCenter.Of( shape );
		// On slopes the middle plane can be below the terrain. Resolve the static
		// surface once per revision. Movement still checks the actual standing hull.
		var xyz = SBGeometry.Single( point );
		if ( xyz is not null )
		{
			var volume = SBGeometry.Decode( shape );
			var middle = new Vector3( (float)xyz.X( 0 ), (float)xyz.Y( 0 ), (float)xyz.Z( 0 ) );
			var floor = middle.WithZ( (float)volume.Floor - 1f );
			var trace = Game.ActiveScene.Trace.IgnoreDynamic().IgnoreKeyframed().WithoutTags( "trigger", "player", "sky", "skybox" );
			var hit = trace.Ray( middle, floor ).Run();
			if ( !hit.Hit || hit.StartedSolid )
				hit = trace.Ray( middle.WithZ( (float)volume.Ceiling ), floor ).Run();
			if ( hit.Hit && !hit.StartedSolid && hit.Normal.z >= 0.7f )
			{
				var landing = SBGeometry.Point( xyz.X( 0 ), xyz.Y( 0 ), hit.EndPosition.z + 1f );
				if ( SBGeometry.Contains( shape, landing ) ) point = landing;
			}
		}
		_centers[id] = point;
		return point;
	}

	public static SBRecords Allowed( SuperuserHostState state, Connection caller, string module )
	{
		var actor = SuperuserHostState.PlayerId( caller );
		if ( actor is null || !SuperuserHost.IsHostMachine() || !state.IsReady || state.Resolver is null || state.IsMigrated || state.FindPlayer( actor ) != caller ) return null;
		foreach ( var active in state.Modules.Scripts.Active )
			if ( active.Program.Id == module && !active.Failed && active.Records is not null && state.Has( actor, active.Records.Schema.Perm ) ) return active.Records;
		return null;
	}

	bool CanTravel( SuperuserHost host, string actor ) => Schema.Spatial && host.Adapter is not null && host.State.Has( actor, "admin.players.teleport" );

	// The journal links a durable intent to this exact module-data mutation. No config or free-form text in the audit.
	string Apply( Connection caller, string operation, int revision, JsonObject row, SuperuserHost host )
	{
		var state = _instance.State;
		var actor = SuperuserHostState.PlayerId( caller );
		var travel = operation == "travel";
		var id = SuperuserJson.Text( row, "id", 48, "record" );
		if ( id != "" && !SBParser.IsId( id ) ) throw new Exception( "Invalid record id." );
		if ( travel )
		{
			SuperuserJson.Fields( row, "id", "travel" );
			if ( !CanTravel( host, actor ) || !_travel.Allow( actor, RealTime.Now, 1 ) ) throw new Exception( "Self-teleport unavailable." );
		}
		var audit = Guid.NewGuid().ToString();
		var name = "records." + operation;
		var summary = "[sBreen: " + _instance.Program.Id + "] " + Schema.Id + " " + id;
		var targets = new List<string>();
		if ( travel ) targets.Add( actor );
		var intent = state.Audit( audit, SuperuserAuditStage.Intent, actor, caller.DisplayName, name, summary, targets, "", "" );
		if ( intent is null ) throw new Exception( "Could not audit this change." );
		state.Journal.Begin( intent );
		var success = false;
		try
		{
			if ( travel )
			{
				var center = Center( id );
				if ( center == "" || state.Journal.WriteIntent( state.Store ) is not null || !host.Adapter.ScriptTravel( caller, center ) )
					throw new Exception( "No safe landing at this destination." );
			}
			else
			{
				id = _book.Commit( revision, operation == "delete", row, actor, text => state.WriteModuleData( _instance.Program.Id, _file, text ) );
				_centers.Remove( id );
				Revision = _book.Revision;
			}
			success = true;
			return id;
		}
		finally
		{
			var outcome = state.Audit( audit, SuperuserAuditStage.Outcome, actor, caller.DisplayName, name, summary, targets,
				success ? "success" : "failed", success ? id : "Record operation refused." );
			state.Journal.End( state.Store, outcome );
		}
	}

	public SBValue Change( string name, Connection caller, List<SBValue> args )
	{
		var state = _instance.State;
		var actor = SuperuserHostState.PlayerId( caller );
		if ( !_instance.IsCommand || _instance.Caller != caller || state.Invocation is null || state.Invocation.Caller != caller || state.Invocation.Refusal != ""
			|| Allowed( state, caller, _instance.Program.Id ) != this || !_edits.Allow( actor, RealTime.Now, 1 ) ) return SBDataValue.Bool( false );
		Tick();
		if ( _book is null ) return SBDataValue.Bool( false );
		try
		{
			var draft = _book.Draft( name, args );
			var host = SuperuserHost.Find( Game.ActiveScene );
			if ( host is null || host.State != state ) return SBDataValue.Bool( false );
			Apply( caller, name.Substring( 8 ), _book.Revision, draft, host );
			return SBDataValue.Bool( true );
		}
		catch ( Exception ) { return SBDataValue.Bool( false ); }
	}

	public JsonObject Handle( SuperuserHost host, Connection caller, JsonObject request )
	{
		SuperuserJson.Fields( request, "version,op,revision,binding,row", "records" );
		if ( SuperuserJson.Long( request, "version", "records" ) != 1 ) throw new Exception( "Unsupported record protocol." );
		var op = SuperuserJson.Text( request, "op", 8, "records" );
		var revision = SuperuserJson.Long( request, "revision", "records" );
		var binding = SuperuserJson.Text( request, "binding", 32, "records" );
		var input = SuperuserJson.Object( request, "row", "records" );
		var actor = SuperuserHostState.PlayerId( caller );
		Tick();
		if ( _book is null ) throw new Exception( "Collection unavailable. Check the map and host log." );
		var id = "";
		if ( op == "list" )
		{
			if ( input.Count != 0 ) throw new Exception( "List requests take no record." );
		}
		else
		{
			if ( op != "save" && op != "delete" && op != "travel" ) throw new Exception( "Unknown record operation." );
			if ( binding != _binding || revision != _book.Revision ) throw new Exception( SBRecordBook.Conflict );
			if ( !_edits.Allow( actor, RealTime.Now, 1 ) ) throw new Exception( "Too many changes. Try again shortly." );
			id = Apply( caller, op, (int)revision, input, host );
		}
		var reply = new JsonObject();
		reply["version"] = JsonValue.Create( 1 );
		reply["binding"] = JsonValue.Create( _binding );
		reply["revision"] = JsonValue.Create( _book.Revision );
		reply["error"] = JsonValue.Create( "" );
		reply["id"] = JsonValue.Create( id );
		reply["canTravel"] = JsonValue.Create( CanTravel( host, actor ) );
		if ( op == "list" && Schema.RegisteredTools && host.Adapter is not null ) reply["registeredTools"] = JsonNode.Parse( host.Adapter.RegisteredTools() );
		var rows = new JsonArray();
		foreach ( var saved in Rows )
		{
			var copy = (JsonObject)saved.DeepClone();
			if ( Schema.Spatial ) copy["count"] = JsonValue.Create( _instance.Contacts.Count( SBRecordBook.Id( saved ) ) );
			rows.Add( copy );
		}
		reply["rows"] = rows;
		return reply;
	}
}
