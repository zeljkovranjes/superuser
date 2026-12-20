/// <summary>Private collection channel, independent from owner-only Studio and the shared menu snapshot.</summary>
public sealed class SBRecordClient
{
	const int MaxUpload = 22;
	Dictionary<Guid, SBRecordTransfer> _pending = new Dictionary<Guid, SBRecordTransfer>();
	Dictionary<Guid, SBRecordTransfer> _uploads = new Dictionary<Guid, SBRecordTransfer>();
	double _nextExpiry;

	static JsonObject Failure( string message )
	{
		var reply = new JsonObject();
		reply["version"] = JsonValue.Create( 1 );
		reply["error"] = JsonValue.Create( SBChatText.Clean( message, 256 ) );
		reply["stale"] = JsonValue.Create( message == SBRecordBook.Conflict );
		reply["id"] = JsonValue.Create( "" );
		reply["revision"] = JsonValue.Create( 0 );
		reply["rows"] = new JsonArray();
		return reply;
	}

	public void Request( string module, string op, int revision, JsonObject row, System.Action<JsonObject> done, string binding = "", bool stats = false, bool layouts = false )
	{
		var hub = SBHub.Find();
		if ( hub is null || hub.Records != this ) { done( Failure( "Collection service disconnected." ) ); return; }
		if ( _pending.Count >= 8 ) { done( Failure( "Wait for the previous requests to finish." ) ); return; }
		var request = new JsonObject();
		request["version"] = JsonValue.Create( 1 );
		request["op"] = JsonValue.Create( op );
		request["revision"] = JsonValue.Create( revision );
		// A binding belongs to the editor that obtained its snapshot, not to a module-wide cache.
		request["binding"] = JsonValue.Create( binding );
		request["row"] = row.DeepClone();
		var parts = SBHub.Pieces( request.ToJsonString() );
		if ( parts.Count > MaxUpload ) { done( Failure( "This record is too large." ) ); return; }
		var ticket = Guid.NewGuid();
		_pending[ticket] = new SBRecordTransfer { Module = module, Ticket = ticket, Done = done, Stats = stats, Layouts = layouts };
		for ( int i = 0; i < parts.Count; i++ )
		{
			if ( SuperuserHost.IsHostMachine() ) Ask( hub, Connection.Local, ticket, module, i, parts.Count, parts[i], stats, layouts );
			else if ( layouts ) hub.AskLayouts( ticket, module, i, parts.Count, parts[i] );
			else if ( stats ) hub.AskStats( ticket, module, i, parts.Count, parts[i] );
			else hub.AskRecords( ticket, module, i, parts.Count, parts[i] );
		}
	}

	// Read-only snapshots share the private response channel, never the collection write path.
	public void RequestSnapshot( SBHub hub, string module, string table, System.Action<JsonObject> done, string subject = "" )
	{
		if ( _pending.Count >= 8 ) { done( Failure( "Wait for the previous requests to finish." ) ); return; }
		var ticket = Guid.NewGuid();
		_pending[ticket] = new SBRecordTransfer { Module = module, Ticket = ticket, Done = done, Snapshot = true };
		if ( SuperuserHost.IsHostMachine() ) ReadSnapshot( hub, Connection.Local, ticket, module, table, subject );
		else hub.AskSnapshot( ticket, module, table, subject );
	}

	public void ReadSnapshot( SBHub hub, Connection caller, Guid ticket, string module, string table, string subject )
	{
		if ( !SuperuserHost.IsHostMachine() || caller is null || !SBParser.IsId( module ) || hub.Scene != Game.ActiveScene
			|| table is null || table != "" && !SBParser.IsId( table ) ) return;
		var host = SuperuserHost.Find( hub.Scene );
		if ( host is null || host.State is null ) return;
		JsonObject result;
		try
		{
			if ( !host.State.SpendRequest( caller ) ) result = Failure( "Too many requests. Try again shortly." );
			else if ( table == "" ) result = SBStyles.Read( host.State, caller, module );
			else result = SBTableQuery.Read( host.State, caller, module, table, subject );
		}
		catch ( Exception error ) { result = Failure( error.Message ); }
		Reply( hub, caller, ticket, result );
	}

	public void Receive( Guid ticket, int index, int count, string piece )
	{
		if ( !_pending.ContainsKey( ticket ) ) return;
		var transfer = _pending[ticket];
		var text = transfer.Append( index, count, piece );
		if ( text is null ) return;
		_pending.Remove( ticket );
		JsonObject reply;
		try
		{
			reply = SuperuserJson.Parse( text );
			if ( SuperuserJson.Long( reply, "version", "records" ) != 1 ) throw new Exception( "Unsupported record protocol." );
			if ( SuperuserJson.Text( reply, "error", 256, "records" ) == "" )
			{
				var maximum = transfer.Snapshot ? SuperuserArgumentParser.MaximumOnlinePlayers + SuperuserRanks.MaximumGroups + SBStyleBook.MaxRows + SBStyleBook.MaxExamples + 1 : SBRecordBook.MaxRows;
				SuperuserJson.Array( reply, "rows", transfer.Stats ? SBStatWire.MaximumItems : maximum, "records" );
				if ( !transfer.Snapshot ) SuperuserJson.Text( reply, "binding", 32, "records" );
			}
		}
		catch ( Exception ) { reply = Failure( "Invalid record response." ); }
		transfer.Done.Invoke( reply );
	}

	public void Clear()
	{
		_uploads.Clear();
		if ( _pending.Count == 0 ) return;
		var interrupted = _pending.Values.ToList();
		_pending.Clear();
		foreach ( var transfer in interrupted ) transfer.Done.Invoke( Failure( "Collection service disconnected." ) );
	}

	public void Tick()
	{
		if ( _pending.Count == 0 && _uploads.Count == 0 ) return;
		var now = RealTime.NowDouble;
		if ( now < _nextExpiry ) return;
		_nextExpiry = now + 0.5;
		foreach ( var key in _uploads.Keys.ToList() ) if ( _uploads[key].Deadline < now ) _uploads.Remove( key );
		foreach ( var transfer in _pending.Values.ToList() )
			if ( transfer.Deadline < now && _pending.Remove( transfer.Ticket ) ) transfer.Done.Invoke( Failure( "Collection request timed out." ) );
	}

	public void Ask( SBHub hub, Connection caller, Guid ticket, string module, int index, int count, string piece, bool stats = false, bool layouts = false )
	{
		if ( !SuperuserHost.IsHostMachine() || caller is null || !SBParser.IsId( module ) || index < 0 || index >= count || count > MaxUpload
			|| string.IsNullOrEmpty( piece ) || piece.Length > SBHub.Chunk ) return;
		var host = SuperuserHost.Find( hub.Scene );
		if ( host is null || host.State is null || hub.Scene != Game.ActiveScene ) return;
		if ( index == 0 )
		{
			if ( !host.State.SpendRequest( caller ) ) { Reply( hub, caller, ticket, Failure( "Too many requests. Try again shortly." ) ); return; }
			_uploads.Remove( caller.Id );
			if ( layouts ? SBLayoutStore.Allowed( host.State, caller, module ) is null :
				stats ? SBStatService.Allowed( host.State, caller, module ) is null : SBRecords.Allowed( host.State, caller, module ) is null )
			{
				Reply( hub, caller, ticket, Failure( "Collection access denied." ) );
				return;
			}
			if ( _uploads.Count >= 16 ) { Reply( hub, caller, ticket, Failure( "Collection service is busy." ) ); return; }
			_uploads[caller.Id] = new SBRecordTransfer { Module = module, Ticket = ticket, Stats = stats, Layouts = layouts };
		}
		if ( !_uploads.ContainsKey( caller.Id ) ) return;
		var transfer = _uploads[caller.Id];
		if ( transfer.Ticket != ticket || transfer.Module != module || transfer.Stats != stats || transfer.Layouts != layouts ) return;
		var text = transfer.Append( index, count, piece );
		if ( text is null ) return;
		_uploads.Remove( caller.Id );
		JsonObject result;
		try
		{
			if ( layouts )
			{
				var store = SBLayoutStore.Allowed( host.State, caller, module );
				if ( store is null ) throw new Exception( "Layout access denied." );
				result = store.Handle( host, caller, SuperuserJson.Parse( text ) );
			}
			else if ( stats )
			{
				var service = SBStatService.Allowed( host.State, caller, module );
				if ( service is null ) throw new Exception( "Catalog access denied." );
				result = service.Handle( host, caller, SuperuserJson.Parse( text ) );
			}
			else
			{
				var records = SBRecords.Allowed( host.State, caller, module );
				if ( records is null ) throw new Exception( "Collection access denied." );
				result = records.Handle( host, caller, SuperuserJson.Parse( text ) );
			}
		}
		catch ( Exception error ) { result = Failure( error.Message ); }
		Reply( hub, caller, ticket, result );
	}

	void Reply( SBHub hub, Connection caller, Guid ticket, JsonObject result )
	{
		var parts = SBHub.Pieces( result.ToJsonString() );
		if ( parts.Count > SBHub.MaxParts ) parts = SBHub.Pieces( Failure( "Collection reply exceeds the transfer limit." ).ToJsonString() );
		if ( caller == Connection.Local )
		{
			for ( int i = 0; i < parts.Count; i++ ) Receive( ticket, i, parts.Count, parts[i] );
			return;
		}
		using ( Rpc.FilterInclude( caller ) )
			for ( int i = 0; i < parts.Count; i++ ) hub.RecordReply( ticket, i, parts.Count, parts[i] );
	}
}
