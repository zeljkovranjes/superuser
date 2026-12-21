/// <summary>One catalog per host. Compilation is staggered during startup. No type enumeration, file scanning,
/// background updates, or passing through cloud-synced application data as executable source.</summary>
public sealed class SBRuntime
{
	const int Most = 24;
	const string Folder = "superuser/private/sbreen/";
	SuperuserStore _disk = new SuperuserRemoteDisk();
	SuperuserDocumentFile _index = new SuperuserDocumentFile( "sbreen", 1, Folder + "installed" );
	JsonArray _rows;
	JsonObject _publishers = new JsonObject();
	int _loaded;
	string _obsolete = "";
	string _blocked = "";
	bool _ready;
	public bool Changed;
	public SBBulkQueue Bulk;
	public SBAddons Inventory;
	public SBSubscriptions Subscriptions = new SBSubscriptions();
	SBSignals _signals;
	public SBSignals Signals => _signals ??= new SBSignals();
	public List<SBInstance> Active = new List<SBInstance>();
	public SBPropHost Protection;
	public SBInteractions Interactions;
	public SBMotionFeed MotionFeed;
	public bool RefreshRules;
	public Dictionary<string, SBProject> Projects = new Dictionary<string, SBProject>();
	Dictionary<string, List<string>> _output = new Dictionary<string, List<string>>();

	public bool Prepare()
	{
		if ( _ready ) return true;
		try
		{
			if ( _rows is null )
			{
				_index.Open( _disk, SuperuserHostState.Now() );
				if ( !_index.CanWrite ) throw new Exception( _index.Error ?? "Catalog is read-only." );
				_rows = _index.Document is null ? new JsonArray() : SuperuserJson.Array( _index.Document.Data, "installed", Most, "sBreen" );
				if ( _index.Document is not null && _index.Document.Data.ContainsKey( "retired" ) ) _obsolete = SuperuserJson.Text( _index.Document.Data, "retired", 120, "sBreen" );
				if ( _index.Document is not null && _index.Document.Data.ContainsKey( "publishers" ) )
					_publishers = SuperuserJson.Object( _index.Document.Data, "publishers", "sBreen" );
			}
			if ( _loaded < _rows.Count )
			{
				Load( SuperuserJson.Item( _rows, _loaded++, "sBreen" ) );
				return false;
			}
		}
		catch ( Exception e )
		{
			_blocked = "Can't edit the local module manifest: " + e.Message;
			Log.Warning( _blocked );
		}
		_rows = null;
		_ready = true;
		return true;
	}

	void Load( JsonObject row )
	{
		var id = SuperuserJson.Text( row, "id", 48, "sBreen" );
		var hash = SuperuserJson.Text( row, "hash", 64, "sBreen" );
		if ( !SBProject.LegalId( id ) || Projects.ContainsKey( id ) || hash.Length != 64 ) throw new Exception( "Invalid installed module record." );
		foreach ( var c in hash ) if ( "0123456789abcdef".IndexOf( c ) < 0 ) throw new Exception( "Invalid revision." );
		var reg = row["registry"].GetValue<bool>();
		var project = new SBProject();
		project.Id = id;
		project.Hash = hash;
		project.Registry = reg;
		try
		{
			var text = _disk.Read( Path( project ) );
			if ( text is null || text.Length > 160000 ) throw new Exception( "Invalid or missing project." );
			var input = SuperuserJson.Parse( text );
			if ( SuperuserJson.Text( input, "id", 48, "sBreen" ) != id ) throw new Exception( "Unexpected module id." );
			project = SBProject.Read( input, reg, hash );
			if ( reg )
			{
				var build = SuperuserJson.Text( input, "releaseBuild", 64, "registry" );
				if ( !SBRegistryWire.Version( build ) || SBRegistryWire.Newer( build, SuperuserMenuParts.SuperuserVersion ) )
					throw new Exception( "This release requires Superuser " + build + " or later." );
				project.ReleaseBuild = build;
				var release = SuperuserJson.Text( input, "version", 64, "registry" );
				if ( !SBRegistryWire.Version( release ) || release != SuperuserJson.Text( row, "version", 64, "registry" ) ) throw new Exception( "Restore the matching release from Registry > Versions." );
				project.Program.Version = release;
				project.Follow = row.ContainsKey( "follow" ) && row["follow"].GetValue<bool>();
				if ( project.Follow ) project.Origin = SuperuserJson.Text( row, "origin", 64, "registry" );
			}
		}
		catch ( Exception e )
		{
			project.Program = null;
			project.Error = e.Message + (reg ? " Choose a compatible release under Registry > Versions. Saved data is retained." : " Check the project in Studio." );
		}
		Projects[id] = project;
	}

	static string Path( SBProject project ) => Folder + project.Id + "-" + project.Hash + ".json";

	public string CheckPublisher( string id, string hash )
	{
		var known = _publishers.ContainsKey( id );
		var owner = SBRegistryHost.StorageOwner( id, hash, !known && Projects.ContainsKey( id ) && Projects[id].Registry );
		if ( known && SuperuserJson.Text( _publishers, id, 64, "sBreen" ) != owner )
			throw new Exception( "This ID already has saved data from another registry or publisher. Choose a different module ID." );
		return owner;
	}

	// Write and verify the new revision before committing its pointer. A failed commit never removes the running version.
	public void Commit( SuperuserHostState state, SuperuserHost host, string id, string previous, SBProject next )
	{
		if ( !_ready || _blocked != "" || state.IsMigrated ) throw new Exception( _blocked != "" ? _blocked : "Only the original host can install modules." );
		if ( !SBProject.LegalId( id ) ) throw new Exception( "Reserved module id." );
		var old = Projects.ContainsKey( id ) ? Projects[id] : null;
		if ( previous != (old is null ? "" : old.Hash) ) throw new Exception( "Another owner changed this project. Reopen it before saving." );
		if ( old is null && next is null ) throw new Exception( "Module not found." );
		if ( old is not null && old.Follow && (next is null || !next.Follow) && (next is null || old.Hash != next.Hash) ) throw new Exception( "Unsubscribe before pinning another version or removing the module." );
		// Withdrawing consent only changes the index. Don't require a missing addon or rewrite a
		// release's source for the owner to unsubscribe from that same installed program.
		var withdrawing = next is not null && old is not null && old.Follow && !next.Follow && next.Registry && next.Id == id
			&& old.Hash == next.Hash && old.Program == next.Program && old.Files == next.Files && next.Program is not null;
		// Pins survive removal because module settings, role grants and ledger files also survive it.
		var owners = SuperuserJson.Parse( _publishers.ToJsonString() );
		if ( next is not null && !withdrawing )
		{
			if ( next.Id != id || next.Program is null || next.Program.Id != id ) throw new Exception( "Invalid project." );
			if ( next.Registry )
			{
				var owner = CheckPublisher( id, next.Hash );
				if ( !owners.ContainsKey( id ) ) owners[id] = JsonValue.Create( owner );
			}
			if ( old is null && Projects.Count >= Most ) throw new Exception( "At most 24 installed projects." );
			if ( next.Localizing )
			{
				if ( old is null || !old.Registry || next.Registry || old.Follow || old.Hash == next.Hash ) throw new Exception( "Unsubscribe first, then change the downloaded source before saving a local copy." );
			}
			else if ( old is not null && old.Registry != next.Registry ) throw new Exception( "A different project already uses this ID. Remove it or choose a new ID." );
			if ( !next.Registry )
			{
				var missing = SBAddons.Problem( next.Program, true );
				if ( missing != "" ) throw new Exception( missing );
			}
			SBModule.Validate( state, next.Program );
			var input = next.Export( false );
			input.Remove( "source" );
			var problem = _disk.Write( Path( next ), input.ToJsonString() );
			if ( problem is not null ) throw new Exception( problem );
		}
		var root = new JsonObject();
		var rows = new JsonArray();
		foreach ( var key in Projects.Keys ) if ( key != id ) rows.Add( Projects[key].Export( true ) );
		if ( next is not null ) rows.Add( next.Export( true ) );
		root["installed"] = rows;
		root["publishers"] = owners;
		// The other half of the A/B index still needs its sources until the next successful save.
		var retiring = old is not null && (next is null || next.Hash != old.Hash) ? old.Id + "-" + old.Hash : "";
		root["retired"] = JsonValue.Create( retiring );
		var failed = _index.Save( _disk, root );
		if ( failed is not null ) throw new Exception( failed );
		_publishers = owners;
		if ( next is null ) Projects.Remove( id );
		else Projects[id] = next;
		if ( _obsolete.Length > 65 && _obsolete[_obsolete.Length - 65] == '-' )
		{
			var name = _obsolete.Substring( 0, _obsolete.Length - 65 );
			var hash = _obsolete.Substring( _obsolete.Length - 64 );
			var valid = SBCompiler.LegalId( name );
			foreach ( var c in hash ) if ( "0123456789abcdef".IndexOf( c ) < 0 ) valid = false;
			if ( valid && (!Projects.ContainsKey( name ) || Projects[name].Hash != hash) ) _disk.Delete( Folder + _obsolete + ".json" );
		}
		_obsolete = retiring;
		_output.Remove( id );
		if ( old is null || next is null || old.Hash != next.Hash || old.Program is null ) state.Modules.Reload( state, host, id );
		SBHub.Ensure( host ).CatalogVersion++;
	}

	public void Print( string id, string text )
	{
		if ( !_output.ContainsKey( id ) ) _output[id] = new List<string>();
		var lines = _output[id];
		if ( lines.Count >= 40 ) lines.RemoveAt( 0 );
		lines.Add( text.Length > 256 ? text.Substring( 0, 256 ) : text );
	}

	public JsonArray Console( string id ) => _output.ContainsKey( id ) ? SuperuserJson.TextArray( _output[id] ) : new JsonArray();

	public void Forget( string id )
	{
		SBPicker.Stop( id );
		if ( _signals is not null ) _signals.Forget( id );
		SBHud.Stop( id );
		for ( int i = Active.Count - 1; i >= 0; i-- )
		{
			if ( Active[i].Program.Id != id ) continue;
			Active[i].StopObservations();
			Active[i].Contacts?.Stop();
			Active[i].Stats?.Stop();
			Interactions?.Stop( Active[i] );
			var bound = Active[i].Binding is not null;
			Active.RemoveAt( i );
			if ( bound && Protection is not null ) Protection.Refresh( Active );
		}
	}

	List<SBInstance> _before = new List<SBInstance>();
	List<SBInstance> _after = new List<SBInstance>();
	List<SBHandler> _pre = new List<SBHandler>();
	List<SBHandler> _post = new List<SBHandler>();

	void Collect( string name, List<SBInstance> modules, List<SBHandler> handlers )
	{
		modules.Clear();
		handlers.Clear();
		foreach ( var module in Active )
		{
			// Retain the static priority index across setting changes. Run checks the individual handler's switch.
			if ( module.Failed ) continue;
			foreach ( var handler in module.Program.Events )
			{
				if ( handler.Name != name ) continue;
				var index = 0;
				while ( index < handlers.Count && handlers[index].Priority >= handler.Priority ) index++;
				handlers.Insert( index, handler );
				modules.Insert( index, module );
			}
		}
	}

	public void Bind( SuperuserHostState state )
	{
		Collect( "command.before", _before, _pre );
		Collect( "command.after", _after, _post );
		SBChat.Refresh( state );
	}

	public bool Intercept( Connection caller, string command, string outcome )
	{
		if ( outcome == "" )
		{
			foreach ( var script in Active )
				if ( script.Contacts is not null && script.Listens( "contact.attempt" ) && script.Contacts.Attempt( caller, "command", command, "", null ) ) return true;
		}
		var modules = outcome == "" ? _before : _after;
		var handlers = outcome == "" ? _pre : _post;
		for ( int i = 0; i < modules.Count; i++ )
		{
			var instance = modules[i];
			if ( !instance.Listens( handlers[i].Name ) ) continue;
			instance.CommandEvent( handlers[i], caller, command, outcome );
			if ( instance.Cancelled && outcome == "" ) return true;
		}
		return false;
	}

	int _nextMotion;
	bool _deferredMotion;

	// RealTime is fixed within a frame. Measure actual work and yield between players.
	// Avoid stacking expensive samples on top of a busy tick; always resume next frame.
	void SampleMotion( long deadline )
	{
		if ( !_deferredMotion && DateTime.UtcNow.Ticks >= deadline ) { _deferredMotion = true; return; }
		_deferredMotion = false;
		var idle = 0;
		while ( idle < Active.Count )
		{
			if ( _nextMotion >= Active.Count ) _nextMotion = 0;
			var script = Active[_nextMotion++];
			idle++;
			if ( script.Failed || script.Motion is null || !script.Motion.Pending ) continue;
			try
			{
				if ( script.Motion.Sample() ) idle = 0;
			}
			catch ( Exception error ) { script.Fail( "Motion sample: " + error.Message ); }
			if ( DateTime.UtcNow.Ticks >= deadline ) return;
		}
	}

	int _nextTimer;
	int _settings = -1;
	public void Tick( SuperuserHostState state, SuperuserHost host )
	{
		// Fail before queued signals or timers can run. SuperuserModules tears down the affected
		// registrations and dependent modules at the end of this tick.
		foreach ( var instance in Active )
		{
			if ( instance.Failed || instance.Program.RequiredAddons.Count == 0 ) continue;
			var problem = SBAddons.LiveProblem( instance.Program );
			if ( problem != "" ) instance.Fail( problem );
		}
		if ( RefreshRules && Protection is not null )
		{
			RefreshRules = false;
			Protection.Refresh( Active );
		}
		Bulk?.Tick( state, host );
		SBChat.Update( host );
		SBRegistryHost.Tick();
		if ( !state.IsMigrated ) Subscriptions.Tick( host );
		if ( _settings != state.Settings.Version )
		{
			_settings = state.Settings.Version;
			SBHub.Ensure( host ).Publish( state );
		}
		if ( Active.Count == 0 ) return;
		if ( _signals is not null ) _signals.Flush( Active );
		var deadline = DateTime.UtcNow.Ticks + 10000; // 1 ms soft budget; one player's handlers are atomic.
		var pending = false;
		var now = RealTime.Now;
		for ( int i = 0; i < Active.Count; i++ )
		{
			var script = Active[i];
			script.Tick( now );
			if ( script.Motion is not null && script.Motion.Pending ) pending = true;
			if ( script.Stats is not null && !script.Failed )
			{
				try { script.Stats.Tick( now ); }
				catch ( Exception error ) { script.Fail( "Catalog update: " + error.Message ); }
			}
			if ( script.Contacts is null || script.Failed ) continue;
			try
			{
				script.Records.Tick();
				script.Contacts.Tick( now );
			}
			catch ( Exception error ) { script.Fail( "Contact update: " + error.Message ); }
		}
		if ( pending ) SampleMotion( deadline );
		// Leave excess work scheduled. Resume after the last serviced module, not at slot zero.
		var clock = RealTime.NowDouble;
		var remaining = 8;
		for ( int i = 0; i < Active.Count && remaining > 0; i++ )
		{
			if ( _nextTimer >= Active.Count ) _nextTimer = 0;
			if ( Active[_nextTimer++].TickTimer( clock ) ) remaining--;
		}
	}

	public static void Flag( string steamId, string detector )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || host.State is null ) return;
		var scripts = host.State.Modules.Scripts;
		foreach ( var module in scripts.Active )
			if ( module.Listens( "canticheat.flag" ) ) module.Event( "canticheat.flag", new List<SBValue> { new SBValue( "player", steamId ), new SBValue( "string", detector ) } );
	}
}
