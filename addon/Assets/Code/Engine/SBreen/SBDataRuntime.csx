/// <summary>Owns a single module's documents. Registry and local modules cannot shadow one another's saves.
/// Writes coalesce until the next second, explicit checkpoint or unload. A refused save remains dirty.</summary>
public sealed class SBDataRuntime
{
	SBInstance _script;
	Dictionary<string, SBDataBook> _books = new Dictionary<string, SBDataBook>();
	SBWindowLimit _writes = new SBWindowLimit( 256, 5 );
	SBWindowLimit _queries = new SBWindowLimit( 32, 5 );
	SBWindowLimit _uiQueries = new SBWindowLimit( 64, 5 );
	SBDataQuota _quota;
	public SBDataQuota Quota { get { Account(); return _quota; } }
	HashSet<string> _reported = new HashSet<string>();
	SBSyncHost _sync;
	HashSet<string> _changes = new HashSet<string>();
	HashSet<string> _changesBefore;
	List<string> _events = new List<string>();
	double _due;
	string _failure;
	bool _stopped;

	public SBDataRuntime( SBInstance script )
	{
		_script = script;
		_sync = new SBSyncHost( script );
	}

	string File( string scope ) => (_script.Registry ? "" : "local-") + "sbreen-data-" + scope;

	SBDataBook Book( string scope )
	{
		if ( _books.ContainsKey( scope ) ) return _books[scope];
		var module = _script.Program.Id;
		var book = new SBDataBook( _script.Program.Data, scope, _script.State.ReadModuleData( module, File( scope ) ) );
		book.Store = _script.State.Store;
		book.Over = _script.Over;
		_books.Add( scope, book );
		if ( _quota is not null )
		{
			book.Quota = _quota;
			_quota.Account( scope, book.Size );
		}
		foreach ( var name in book.Resets ) Log.Warning( $"sBreen: {module}.{scope}.{name} changed type; using the default unless restoring an earlier value of this type." );
		return book;
	}

	/// <summary>Before publishing a staged start, reject unreadable or newer documents while rollback is still possible.</summary>
	public void Validate()
	{
		var schema = _script.Program.Data;
		if ( !schema.Any ) return;
		if ( schema.Player.Count > 0 ) Book( "player" );
		if ( schema.Server.Count > 0 ) Book( "server" );
		foreach ( var table in schema.Tables.Keys ) Book( table );
		Account();
		if ( _quota.OverLimit ) Report( "Saved module data exceeds 2097152 characters. Reduce it before adding more." );
	}

	void Account()
	{
		if ( _quota is not null ) return;
		var quota = new SBDataQuota();
		var module = _script.Program.Id;
		var files = _script.State.Data.ModuleData;
		var store = _script.State.Store;
		var prefix = File( "" );
		// Include unopened tables, even those no longer declared. Count just one logical copy.
		foreach ( var name in files.Names( store, module ) )
		{
			if ( !name.StartsWith( prefix ) ) continue;
			var path = SuperuserModuleData.BasePath( module, name );
			quota.Account( name.Substring( prefix.Length ), Math.Max( store.Size( path + ".a.json" ), store.Size( path + ".b.json" ) ) );
		}
		var documents = _script.State.ReadModuleData( module, SBDesignBook.File( _script.Registry ) );
		if ( documents is not null ) quota.Account( SBDesignBook.Scope, documents.Length );
		foreach ( var book in _books.Values )
		{
			quota.Account( book.Scope, book.Size );
			book.Quota = quota;
		}
		_quota = quota;
	}

	void Report( string message )
	{
		if ( message is not null && _reported.Add( message ) ) _script.State.Modules.Scripts.Print( _script.Program.Id, message );
	}

	SBValue Transient( string name, List<SBValue> args, bool limited )
	{
		if ( name == "sync.setFor" )
		{
			var id = SBDataValue.Handle( args[0] );
			var player = _script.State.FindPlayer( id );
			if ( player is null ) return SBDataValue.Bool( false );
			_sync.Feed.Connect( id, player.Id );
		}
		var result = limited ? SBDataValue.Bool( false ) : _sync.Feed.Set( name, args );
		if ( result.Text == "false" ) Report( "Transient sync quota reached (64 keys, 512 characters, 256 writes per five seconds)." );
		return result;
	}

	public SBValue Call( string name, List<SBValue> args )
	{
		if ( _stopped || _script.Failed || !SuperuserHost.IsHostMachine() ) throw new Exception( "Inactive data host." );
		var db = name.StartsWith( "db." );
		var sync = name.StartsWith( "sync." );
		var query = name == "db.top" || name == "db.find" || name == "db.next";
		var write = sync || name == "db.insert" || name == "db.set" || name == "db.delete" || name == "db.clear"
			|| name.StartsWith( "data.set" ) || name.StartsWith( "data.add" ) || name == "data.reset";
		var stopping = _script.EventName == "stop";
		var ui = _script.EventName == "ui.query";
		var limited = !stopping && (write && !_writes.Allow( RealTime.NowDouble ) || query && !(ui ? _uiQueries : _queries).Allow( RealTime.NowDouble ));
		if ( sync ) return Transient( name, args, limited );
		if ( db && !_script.Program.Data.Tables.ContainsKey( args[0].Text ) ) throw new Exception( "Undeclared table." );
		var server = name == "data.server" || name == "data.setServer" || name == "data.addServer";
		var book = Book( db ? args[0].Text : server ? "server" : "player" );
		if ( write ) Account();
		var revision = book.Revision;
		SBValue result;
		if ( limited ) result = book.Refuse( name, args, "Module data rate quota reached (256 writes or 32 queries per five seconds)." );
		else result = db ? book.Db( name, args ) : book.Data( name, args );
		Report( book.Problem );
		if ( db || revision == book.Revision ) return result;
		_sync.Feed.Changed( book.ChangedId, book.ChangedField );
		if ( _script.ListensAfterRun( server ? "data.serverChanged" : "data.changed" ) ) _changes.Add( book.ChangedId + "/" + book.ChangedField );
		return result;
	}

	void Dispatch()
	{
		if ( _changes.Count == 0 ) return;
		_events.Clear();
		foreach ( var key in _changes )
		{
			_events.Add( key );
			if ( _events.Count == 16 ) break;
		}
		foreach ( var key in _events ) _changes.Remove( key );
		foreach ( var key in _events )
		{
			var split = key.IndexOf( '/' );
			var id = key.Substring( 0, split );
			var field = SBDataValue.Text( key.Substring( split + 1 ) );
			if ( id == "" ) _script.Event( "data.serverChanged", new List<SBValue> { field } );
			else _script.Event( "data.changed", new List<SBValue> { new SBValue( "player", id ), field } );
			if ( _stopped || _script.Failed ) return;
		}
	}

	public void Mounted( Connection player ) => _sync.Mounted( player );

	public void Tick()
	{
		if ( _stopped ) return;
		Dispatch();
		if ( _stopped || _script.Failed ) return;
		var now = RealTime.NowDouble;
		var feed = _sync.Feed;
		if ( feed.Active )
		{
			if ( feed.Schema.Player.Count > 0 ) feed.Players ??= Book( "player" );
			if ( feed.Schema.Server.Count > 0 ) feed.Server ??= Book( "server" );
			_sync.Tick( now );
		}
		if ( now < _due ) return;
		_due = now + 1.0;
		var error = Flush();
		if ( error is not null && error != _failure ) Log.Warning( "sBreen: retrying module data save: " + error );
		_failure = error;
	}

	public string Flush()
	{
		string problem = null;
		foreach ( var book in _books.Values )
		{
			if ( !book.Dirty ) continue;
			var error = _script.State.WriteModuleData( _script.Program.Id, File( book.Scope ), book.Document.ToJsonString() );
			if ( error is null ) book.Dirty = false;
			else problem ??= _script.Program.Id + "." + book.Scope + ": " + error;
		}
		return problem;
	}

	/// <summary>Remember which changes nobody was told about yet. The values themselves were just saved.</summary>
	public void BeforeStop() => _changesBefore = new HashSet<string>( _changes );

	/// <summary>Forget what a stop handler changed: its writes were staged with an update that failed, so the files still hold the values from before.</summary>
	public void UndoStop()
	{
		var scopes = new List<string>( _books.Keys );
		_books.Clear();
		foreach ( var scope in scopes ) Book( scope );
		var feed = _sync.Feed;
		if ( feed.Players is not null ) feed.Players = Book( "player" );
		if ( feed.Server is not null ) feed.Server = Book( "server" );
		_changes = _changesBefore;
		_changesBefore = null;
	}

	/// <summary>A rejected staged start must not write its new values when stopped.</summary>
	public void Discard()
	{
		_stopped = true;
		_books.Clear();
		_changes.Clear();
	}

	public void Stop()
	{
		_stopped = true;
		try
		{
			var error = Flush();
			var state = _script.State;
			if ( error is not null && state.Journal.Live > 0 )
				error = state.Data.Checkpoint( state.Store, state.Journal, SuperuserHostState.Now(), Flush ) ?? state.Data.ModuleProblem;
			if ( error is not null ) Log.Warning( "sBreen: module data save failed: " + error );
		}
		finally { _sync.Stop(); }
	}
}
