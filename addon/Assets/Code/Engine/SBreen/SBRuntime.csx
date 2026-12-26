/// <summary>One catalog per host. Compilation is staggered during startup. No type enumeration, file scanning,
/// background updates, or passing through cloud-synced application data as executable source.</summary>
public sealed class SBRuntime
{
	const int Most = 24;
	const string Folder = SBReleasePlan.Folder;
	SuperuserStore _disk = new SuperuserRemoteDisk();
	SuperuserDocumentFile _index = new SuperuserDocumentFile( "sbreen", 1, Folder + "installed" );
	JsonArray _rows;
	JsonObject _publishers = new JsonObject();
	int _loaded;
	List<string> _obsolete = new List<string>();
	public SBStartupStore Startup;
	public bool FailedStart;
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
				if ( _index.Document is not null && _index.Document.Data.ContainsKey( "retiredSet" ) )
					_obsolete = SuperuserJson.Texts( _index.Document.Data, "retiredSet", Most, 120, "sBreen" );
				else if ( _index.Document is not null && _index.Document.Data.ContainsKey( "retired" ) )
					_obsolete.Add( SuperuserJson.Text( _index.Document.Data, "retired", 120, "sBreen" ) );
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
		var project = SBProject.Installed( row, _disk.Read( SBReleasePlan.Path( id, hash ) ) );
		project.Follow = reg && row["follow"] is not null && row["follow"].GetValue<bool>();
		if ( project.Follow ) project.Origin = SuperuserJson.Text( row, "origin", 64, "registry" );
		if ( row["failedVersion"] is not null )
		{
			if ( row["updateError"] is not null ) project.UpdateError = SuperuserJson.Text( row, "updateError", 512, "registry" );
			project.FailedVersion = SuperuserJson.Text( row, "failedVersion", 20, "registry" );
			project.FailedHash = SuperuserJson.Text( row, "failedHash", 64, "registry" );
		}
		if ( row["security"] is not null && row["security"].GetValue<bool>() )
		{
			project.Security = true;
			project.Removal = SuperuserJson.Text( row, "reason", 512, "registry" );
		}
		Projects[id] = project;
	}

	static string Path( SBProject project ) => SBReleasePlan.Path( project.Id, project.Hash );

	public string CheckPublisher( string id, string hash )
	{
		var known = _publishers.ContainsKey( id );
		var owner = SBRegistryHost.StorageOwner( id, hash, !known && Projects.ContainsKey( id ) && Projects[id].Registry );
		if ( known && SuperuserJson.Text( _publishers, id, 64, "sBreen" ) != owner )
			throw new Exception( "This ID already has saved data from another registry or publisher. Choose a different module ID." );
		return owner;
	}

	public SBReleasePlan Plan( SuperuserHostState state )
	{
		var plan = new SBReleasePlan();
		foreach ( var project in Projects.Values )
		{
			if ( project.Program is not null ) plan.Installed.Add( project.Id, project.Program );
			if ( state.Data.Modules.IsKnown( project.Id ) && !state.Data.Modules.IsEnabled( project.Id ) ) plan.Disabled.Add( project.Id );
		}
		// Running external addons count as installed: a module may import them, and no release can replace them
		foreach ( var entry in state.Modules.Entries() )
			if ( entry.External && state.Modules.Addons.Program( entry.Id ) is SBProgram addon && !plan.Installed.ContainsKey( entry.Id ) ) plan.Installed.Add( entry.Id, addon );
		return plan;
	}

	void Writable( SuperuserHostState state )
	{
		if ( !_ready || _blocked != "" || state.IsMigrated || Startup is not null || !SuperuserHost.IsHostMachine() )
			throw new Exception( _blocked != "" ? _blocked : "Only the original host can install modules." );
	}

	public void Previous( string id, string previous )
	{
		if ( !SBProject.LegalId( id ) ) throw new Exception( "Reserved module ID." );
		if ( previous != (Projects.ContainsKey( id ) ? Projects[id].Hash : "") ) throw new Exception( "Another owner changed this project. Reopen it before saving." );
	}

	public void Remove( SuperuserHostState state, SuperuserHost host, string id, string previous )
	{
		Previous( id, previous );
		if ( !Projects.ContainsKey( id ) ) throw new Exception( "Module not found." );
		if ( Projects[id].Follow ) throw new Exception( "Unsubscribe before removing this module." );
		var problem = SBReleasePlan.Needs( Plan( state ).Installed, id );
		if ( problem != "" ) throw new Exception( problem );
		CommitSet( state, host, new List<SBProject>(), id );
	}

	void Check( SBProject project, JsonObject owners )
	{
		var id = project.Id;
		var old = Projects.ContainsKey( id ) ? Projects[id] : null;
		if ( old is not null && old.Program == project.Program && old.Files == project.Files && old.Hash == project.Hash ) return;
		if ( !SBProject.LegalId( id ) || project.Program is null || project.Program.Id != id ) throw new Exception( "Invalid project." );
		if ( project.Localizing )
		{
			if ( old is null || !old.Registry || project.Registry || old.Follow || old.Hash == project.Hash )
				throw new Exception( "Unsubscribe first, then change the downloaded source before saving a local copy." );
		}
		else if ( old is not null && old.Registry != project.Registry && !(project.Replacing && project.Registry) )
			throw new Exception( "A different project already uses this ID. Remove it or choose a new ID." );
		if ( project.Registry && old is not null && old.Registry && old.Program is null && old.Hash == project.Hash && old.Recorded != "" && old.Recorded != project.Program.Version )
			throw new Exception( "Release metadata changed. Review a different version." );
		if ( project.Registry && old?.Program is not null )
		{
			if ( old.Registry && project.Program.Version == old.Program.Version && project.Hash != old.Hash )
				throw new Exception( "Registry content changed without a new version." );
			var broken = SBHooks.Contract( old.Program, project.Program );
			if ( broken != "" ) throw new Exception( broken );
		}
		if ( project.Registry )
		{
			var owner = CheckPublisher( id, project.Hash );
			if ( !owners.ContainsKey( id ) ) owners[id] = JsonValue.Create( owner );
		}
		else
		{
			var missing = SBAddons.Problem( project.Program, true );
			if ( missing != "" ) throw new Exception( missing );
		}
	}

	bool Cached( SBProject project, string path )
	{
		var text = _disk.Read( path );
		if ( text is null || text.Length > 640000 ) return false;
		try
		{
			var row = SuperuserJson.Parse( text );
			if ( row["id"]?.ToString() != project.Id || row["hash"]?.ToString() != project.Hash || row["version"]?.ToString() != project.Program.Version
				|| row["registry"].GetValue<bool>() != project.Registry || project.Registry && row["releaseBuild"]?.ToString() != project.ReleaseBuild
				|| project.Registry && row["legacy"] is not null && row["legacy"].GetValue<bool>() != project.Legacy ) return false;
			var files = Json.Deserialize<Dictionary<string, string>>( SuperuserJson.Object( row, "files", "release" ).ToJsonString() );
			return files.Count <= SBCompiler.MaximumFiles && SBCompiler.Join( files ) == project.Source;
		}
		catch ( Exception ) { return false; }
	}

	void WriteRelease( SBProject project, Dictionary<string, SBProject> previous, List<string> created )
	{
		var path = Path( project );
		// Keep a verified A/B reference untouched. A broken one may be rebuilt only from
		// the fully checked release and must not be deleted if activation later fails.
		var referenced = _obsolete.Contains( project.Id + "-" + project.Hash ) || previous.ContainsKey( project.Id ) && previous[project.Id].Hash == project.Hash;
		if ( referenced && Cached( project, path ) ) return;
		var input = project.Export( false );
		input.Remove( "source" );
		if ( !referenced ) created.Add( path );
		SBReleasePlan.Write( _disk, path, input.ToJsonString() );
	}

	// No callbacks, network waits or frame boundaries between preparation and publication.
	public void CommitSet( SuperuserHostState state, SuperuserHost host, List<SBProject> releases, string remove = "" )
	{
		FailedStart = false;
		Writable( state );
		var previous = Projects;
		var next = new Dictionary<string, SBProject>( previous );
		var owners = SuperuserJson.Parse( _publishers.ToJsonString() );
		var changed = new List<string>();
		var retiring = new List<string>();
		if ( remove != "" ) { next.Remove( remove ); changed.Add( remove ); }
		foreach ( var p in releases )
		{
			Check( p, owners );
			if ( !next.ContainsKey( p.Id ) || next[p.Id].Program != p.Program ) changed.Add( p.Id );
			next[p.Id] = p;
		}
		if ( next.Count > Most ) throw new Exception( "At most 24 installed projects." );
		foreach ( var id in changed )
			if ( previous.ContainsKey( id ) && (!next.ContainsKey( id ) || previous[id].Hash != next[id].Hash) ) retiring.Add( id + "-" + previous[id].Hash );
		var created = new List<string>();
		var generation = _index.NextGeneration;
		var publishing = false;
		var completed = false;
		Projects = next;
		try
		{
			if ( releases.Count != 0 && changed.Count != 0 )
			{
				var plan = Plan( state );
				foreach ( var id in changed ) plan.Changing.Add( id );
				if ( !plan.Resolve( next[changed[0]].Program ) ) throw new Exception( plan.Reason );
				foreach ( var p in releases ) SBModule.Validate( state, p.Program );
				foreach ( var p in releases ) if ( changed.Contains( p.Id ) ) WriteRelease( p, previous, created );
			}
			System.Action commit = () => { publishing = true; SaveIndex( owners, retiring ); completed = true; };
			if ( changed.Count == 0 ) commit();
			else state.Modules.Switch( state, host, changed, commit );
		}
		catch ( Exception e )
		{
			if ( _index.NextGeneration != generation )
			{
				Log.Warning( "sBreen post-install delivery: " + e.Message );
				return;
			}
			throw;
		}
		finally
		{
			if ( !completed && _index.NextGeneration == generation )
			{
				Projects = previous;
				// A failed read-back cannot prove the pointer wasn't durably written.
				if ( !publishing ) foreach ( var path in created ) _disk.Delete( path );
			}
		}
		SBHub.Ensure( host ).CatalogVersion++;
	}

	public void Remember( SuperuserHostState state, SBProject project, string reason, string version, string hash )
	{
		Writable( state );
		if ( !Projects.ContainsKey( project.Id ) || Projects[project.Id] != project ) return;
		if ( reason.Length > 512 ) reason = reason.Substring( 0, 512 );
		if ( project.UpdateError == reason && project.FailedVersion == version && project.FailedHash == hash ) return;
		project.UpdateError = reason;
		project.FailedVersion = version;
		project.FailedHash = hash;
		SaveIndex( SuperuserJson.Parse( _publishers.ToJsonString() ), new List<string>() );
	}

	public void SaveNotice( SuperuserHostState state )
	{
		Writable( state );
		SaveIndex( SuperuserJson.Parse( _publishers.ToJsonString() ), new List<string>() );
	}
	void SaveIndex( JsonObject owners, List<string> retiring )
	{
		var rows = new JsonArray();
		foreach ( var project in Projects.Values ) rows.Add( project.Export( true ) );
		SBReleasePlan.Save( _disk, _index, rows, owners, retiring );
		_publishers = owners;
		// Only the generation before the still-valid fallback can be collected.
		foreach ( var old in _obsolete )
		{
			if ( old.Length <= 65 || old[old.Length - 65] != '-' ) continue;
			var name = old.Substring( 0, old.Length - 65 );
			var hash = old.Substring( old.Length - 64 );
			if ( SBProject.LegalId( name ) && SBRegistryWire.Digest( hash ) && (!Projects.ContainsKey( name ) || Projects[name].Hash != hash) )
				_disk.Delete( Folder + old + ".json" );
		}
		_obsolete = retiring;
	}

	public void Print( string id, string text )
	{
		if ( !_output.ContainsKey( id ) ) _output[id] = new List<string>();
		var lines = _output[id];
		if ( lines.Count >= 40 ) lines.RemoveAt( 0 );
		lines.Add( text.Length > 256 ? text.Substring( 0, 256 ) : text );
	}

	public JsonArray Console( string id ) => _output.ContainsKey( id ) ? SuperuserJson.TextArray( _output[id] ) : new JsonArray();

	public void Forget( SBInstance script )
	{
		var id = script.Program.Id;
		Active.Remove( script );
		_signals?.Forget( script );
		// A rejected candidate never owned external leases under this ID.
		if ( script.Starting )
		{
			SBHub.Find()?.Pages.FinishStart( script, false );
			script.DiscardStart();
			return;
		}
		SBTableQuery.ClearCache( id );
		script.RunStop();
		SBPicker.Stop( id );
		SBHud.Stop( id );
		script.StopObservations();
		script.Contacts?.Stop();
		script.Stats?.Stop();
		Interactions?.Stop( script );
		if ( script.Binding is not null && Protection is not null ) Protection.Refresh( Active );
	}

	public void StopAll()
	{
		SBTableQuery.ClearCache( "" );
		var list = new List<SBInstance>( Active );
		foreach ( var script in list ) script.RunStop();
	}

	SBStartupStore _pending;
	public SBStartupStore PendingWrites => _pending;
	List<SBInstance> _leaving;

	/// <summary>Save what happened up to now, then stage what the stop handlers save together with the new modules' start.
	/// A failed update discards both, and the modules that go on still hold everything.</summary>
	public void Begin( SuperuserHostState state, List<string> changed )
	{
		if ( Startup is not null || _pending is not null ) throw new Exception( "Wait for the last module changes to finish saving." );
		var leaving = new List<SBInstance>();
		foreach ( var script in Active ) if ( changed.Contains( script.Program.Id ) ) leaving.Add( script );
		foreach ( var script in leaving )
		{
			SBTableQuery.ClearCache( script.Program.Id );
			script.FlushCombat();
		}
		foreach ( var script in leaving ) Save( script );
		Startup = new SBStartupStore( state.Store, changed );
		_leaving = leaving;
		var saved = false;
		try
		{
			foreach ( var script in leaving )
			{
				script.RunStop( true );
				Save( script );
			}
			saved = true;
		}
		finally { if ( !saved ) Revert(); }
	}

	static void Save( SBInstance script )
	{
		var failed = script.Data?.Flush();
		if ( failed is not null ) throw new Exception( failed );
	}

	/// <summary>The change failed: drop everything it staged. The modules it would have replaced go on.</summary>
	public void Revert()
	{
		Startup = null;
		if ( _leaving is null ) return;
		var leaving = _leaving;
		_leaving = null;
		foreach ( var script in leaving ) script.UndoStop();
	}

	public void Prepared()
	{
		foreach ( var script in Active )
		{
			if ( !script.Starting ) continue;
			var failed = script.Data?.Flush();
			if ( failed is not null ) throw new Exception( failed );
		}
		if ( Startup.Problem is not null ) throw new Exception( Startup.Problem );
	}

	public void Accept( SuperuserHostState state )
	{
		foreach ( var id in _output.Keys.ToList() ) if ( Startup.Owns( id ) ) _output.Remove( id );
		_pending = Startup;
		Startup = null;
		_leaving = null;
		if ( _pending.Audit is not null ) foreach ( var entry in _pending.Audit ) state.AuditMade( entry, true );
		Drain( state );
	}

	float _retry;
	void Drain( SuperuserHostState state )
	{
		if ( _pending is null || state.IsMigrated ) return;
		try
		{
			state.GrantModuleDefaults( _pending.Grants );
			foreach ( var id in _pending.Documents.Keys )
			{
				var files = _pending.Documents[id];
				foreach ( var key in files.Keys.ToList() )
				{
					var generation = state.Data.ModuleData.NextGeneration( state.Store, id, key, SuperuserHostState.Now() );
					if ( _pending.Current( id, key, generation ) )
					{
						var failed = state.WriteModuleData( id, key, files[key] );
						if ( failed is not null ) throw new Exception( failed );
					}
					files.Remove( key );
				}
			}
			var error = _pending.Publish();
			if ( error is not null ) throw new Exception( error );
			_pending = null;
		}
		catch ( Exception e )
		{
			_retry = RealTime.Now + 5f;
			Log.Warning( "sBreen: retrying startup writes: " + e.Message );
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
		if ( _pending is not null && RealTime.Now >= _retry ) Drain( state );
		// Fail before queued signals or timers can run. SuperuserModules tears down the affected
		// registrations and dependent modules at the end of this tick.
		foreach ( var instance in Active )
		{
			if ( instance.Failed || instance.Program.RequiredAddons.Count == 0 ) continue;
			var problem = SBAddons.LiveProblem( instance.Program );
			if ( problem == "" ) continue;
			instance.MissingAddon = true;
			instance.Fail( problem );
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
