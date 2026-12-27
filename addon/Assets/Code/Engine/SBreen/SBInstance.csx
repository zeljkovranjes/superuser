/// <summary>One VM's host boundary. The VM never receives a Connection, a scene object, a dispatch token or a C# delegate.</summary>
public sealed class SBInstance : SBHost
{
	public SBProgram Program;
	public SBPerfHooks Profiler = new SBPerfHooks();
	public bool Starting;
	List<System.Action> _afterStart;
	List<string> _legacy;
	public SBRuleBinding Binding;
	public SBRecords Records;
	public SBTableQuery Query;
	public SBStatService Stats;
	public SBAppearance Appearance;
	public SBMotion Motion;
	public SBWorldSignal World;
	public SBEvidence Evidence;
	SBBuffers _buffers;
	SBBuffers _samples;
	public void DropSamples() => _samples = null;
	public SBArchive Archive;
	public SBDataRuntime Data;
	public SBPublicValues Public;
	public List<SBCombatPull> CombatBatch;
	public List<SBCombatSummary> CombatSummary;
	SBDocumentStore _designs;
	public SBDocumentStore Designs => Program.Gui?.Designs is null ? null : (_designs ??= new SBDocumentStore( this ));
	public SBGuiHost Gui;
	public string ReleaseHash = "";
	public string ReleaseBuild = "";
	SBLedgerPage[] _ledger;
	List<SBValue> _staged;
	string _operation = "";
	public string EventName => _running && !_command ? _event : "";
	public string Permission => _command ? _permission : "";
	string _statAction;
	List<SBValue> _statValues;
	SBStyles _styles;
	public SBStyles Styles => _styles ??= new SBStyles( this );
	SBLayoutStore _layouts;
	public SBLayoutStore Layouts => _layouts ??= new SBLayoutStore( this );
	public SBContacts Contacts;
	public int IncludeActivity;
	public string Gate = "";
	public List<string> Declarations;
	HashSet<string> _closed = new HashSet<string>();
	SBTimers _timers;
	SBPageBundle _reader;
	SBWindowLimit _reads;
	SBWindowLimit _offers;
	public bool AdmitRead() => (_reads ??= new SBWindowLimit( 12, 60 )).Allow( RealTime.NowDouble );
	string _propAction;
	public SuperuserHostState State;
	public bool Failed;
	public bool MissingAddon;
	public string Problem = "";
	public Connection Caller;
	public SBChatMessage Chat;
	public bool Cancelled;
	public bool IsJoin => !_command && _event == "join";
	public bool IsCommand => _command;
	public bool Registry;
	public List<string> People;
	public GameObject Subject;
	public string EventPoint = "";
	public string EventAsset = "";
	public string EventTool = "";
	public Dictionary<string, string> Shared = new Dictionary<string, string>();
	string _permission;
	Dictionary<string, List<SBHandler>> _events = new Dictionary<string, List<SBHandler>>();
	HashSet<SBHandler> _trainingOnly;
	readonly Dictionary<string, SBValue> _locals = new Dictionary<string, SBValue>();
	SBFields _kv;
	string _from;
	JsonObject _previous;
	bool _running;
	bool _retired;
	bool _stopRan;
	bool _undoable;
	SBBuffers _buffersBefore;
	SBBuffers _samplesBefore;
	bool _command;
	bool _cancel;
	string _event;
	List<SBValue> _explicit;
	List<string> _action;
	SBBulkPlan _batch;
	string _owner;
	string _target;
	SBWindowLimit _messages;
	SBWindowLimit _writes;
	SBWindowLimit _prints;
	SBWindowLimit _records;

	bool SpendWrite() => (_writes ??= new SBWindowLimit( 12, 5 )).Allow( RealTime.NowDouble );
	int _calls;

	public SBInstance( SuperuserHostState state, SBProgram program )
	{
		State = state;
		Program = program;
		ReadGates();
		if ( program.NeedsAppearance ) Appearance = new SBAppearance( this );
		foreach ( var handler in program.Events )
		{
			if ( handler.Name.StartsWith( "editor." ) || handler.Name.StartsWith( "preview." ) || SBGuiCatalog.ClientEvent( handler.Name ) ) continue;
			if ( !_events.ContainsKey( handler.Name ) ) _events[handler.Name] = new List<SBHandler>();
			_events[handler.Name].Add( handler );
			if ( SBTrainingHost.Guarded( handler ) ) (_trainingOnly ??= new HashSet<SBHandler>()).Add( handler );
		}
		foreach ( var name in _events.Keys ) _events[name].Sort( ( a, b ) => b.Priority.CompareTo( a.Priority ) );
		foreach ( var capability in program.Capabilities )
		{
			var key = capability.StartsWith( "events." ) ? capability.Substring( 7 ) : capability;
			if ( Motion is null && SBMotionCatalog.Uses( key ) ) Motion = new SBMotion( this );
			if ( World is null && (SBWorldSignalCatalog.Uses( key ) || SBMenuCatalog.Combat( key )) ) World = new SBWorldSignal( this );
			if ( Evidence is null && SBEvidenceCatalog.Uses( key ) ) Evidence = new SBEvidence( this );
			if ( Archive is null && SBArchiveCatalog.Uses( key ) ) Archive = new SBArchive( this );
			if ( Data is null && (key.StartsWith( "data" ) || key.StartsWith( "db." ) || key.StartsWith( "sync." ) || key.StartsWith( "table:" )) ) Data = new SBDataRuntime( this );
		}
		if ( program.Gui?.Designs is not null ) Data ??= new SBDataRuntime( this );
		if ( program.Gui is not null && program.Gui.Surfaces.Count > 0 ) Gui = new SBGuiHost( this );
	}

	void ReadGates()
	{
		_closed.Clear();
		foreach ( var setting in Program.Settings )
			if ( setting.Type == "bool" && State.Settings.Registry.Value( Program.Id + "." + setting.Name ) != "true" ) _closed.Add( setting.Name );
		foreach ( var handler in Program.Commands ) Pair( handler.Gate );
		foreach ( var handler in Program.Events ) Pair( handler.Gate );
	}

	void Pair( string gate )
	{
		if ( !gate.Contains( "&" ) ) return;
		foreach ( var key in gate.Split( '&' ) ) if ( _closed.Contains( key ) ) _closed.Add( gate );
	}

	public bool Enabled( string key ) => !_retired && !Failed && (key == "" || !_closed.Contains( key ));
	public bool Listens( string name ) => !_running && ListensAfterRun( name );
	public bool ListensAfterRun( string name )
	{
		if ( Failed || !_events.ContainsKey( name ) ) return false;
		foreach ( var handler in _events[name] ) if ( Enabled( handler.Gate ) ) return true;
		return false;
	}

	// Revoke effects scoped to the edited component, not unrelated components in the same VM.
	string _editedGroup = "";
	public bool Reconfigured( string gate )
	{
		if ( !Enabled( gate ) ) return true;
		if ( _editedGroup == "" || gate == "" ) return false;
		foreach ( var key in gate.Split( '&' ) )
			foreach ( var setting in Program.Settings ) if ( setting.Name == key && setting.Group == _editedGroup ) return true;
		return false;
	}

	public void SettingsChanged( string key )
	{
		ReadGates();
		SBPeerPulse.Forget( this );
		SBTrainingHost.Refresh( this );
		_timers?.Revoke( _closed );
		RevokePages();
		var changed = false;
		foreach ( var rule in Program.Commands )
		{
			var command = State.Dispatcher.Find( rule.QualifiedName );
			var disabled = !Enabled( rule.Gate );
			if ( command is null || command.Disabled == disabled ) continue;
			command.Disabled = disabled;
			changed = true;
		}
		if ( changed ) State.CatalogsChanged();
		foreach ( var item in Program.Settings )
			if ( Program.Id + "." + item.Name == key ) _editedGroup = item.Group;
		try
		{
			State.Modules.Scripts.Interactions?.Refresh( this );
			Motion?.Refresh();
			World?.Refresh();
		}
		catch ( Exception error ) { Fail( "Settings update: " + error.Message ); }
		finally { _editedGroup = ""; }
	}
	public List<SBHandler> Rules( string name ) => _events[name];

	// A rejected candidate never owned the old release's id-scoped panels, keys or tags.
	// It can still have registered instance-scoped observers during a read in start.
	public void DiscardStart()
	{
		_retired = true;
		_afterStart = null;
		SBTrainingHost.Stop( this );
		var hub = SBHub.Find();
		if ( hub is not null ) hub.Menus.Tags.Forget( hub, this );
		Data?.Discard();
		try { World?.Stop(); }
		catch ( Exception error ) { Log.Warning( "sBreen world cleanup: " + error.Message ); }
		try { Motion?.Stop(); }
		catch ( Exception error ) { Log.Warning( "sBreen motion cleanup: " + error.Message ); }
		try { Contacts?.Stop(); }
		catch ( Exception error ) { Log.Warning( "sBreen contact cleanup: " + error.Message ); }
		Stats?.Stop();
	}

	// Disconnect sources before tearing down their resources. A failed instance remains in
	// the host catalog for diagnostics, so it cannot rely on collection to release data.
	public void StopObservations()
	{
		SBPeerPulse.Forget( this );
		Profiler = null;
		_retired = true;
		SBTrainingHost.Stop( this );
		var gui = Gui;
		var data = Data;
		Gui = null;
		Data = null;
		// A failing cleanup must not leave another module service on screen.
		try { gui?.Stop(); }
		catch ( Exception error ) { Log.Warning( "sBreen panel cleanup: " + error.Message ); }
		try { SBMenuService.Stop( this ); }
		catch ( Exception error ) { Log.Warning( "sBreen menu cleanup: " + error.Message ); }
		if ( Starting ) data?.Discard();
		try { data?.Stop(); }
		catch ( Exception error ) { Log.Warning( "sBreen data cleanup: " + error.Message ); }
		DropSamples();
		Archive = null;
		var motion = Motion;
		var world = World;
		var evidence = Evidence;
		var appearance = Appearance;
		Appearance = null;
		Motion = null;
		World = null;
		Evidence = null;
		_buffers = null;
		_buffersBefore = null;
		_samplesBefore = null;
		_ledger = null;
		_staged = null;
		_timers = null;
		RevokePages();
		appearance?.Stop();
		try { motion?.Stop(); }
		catch ( Exception error ) { Log.Warning( "sBreen motion cleanup: " + error.Message ); }
		try { world?.Stop(); }
		catch ( Exception error ) { Log.Warning( "sBreen world cleanup: " + error.Message ); }
		try { evidence?.Stop(); }
		catch ( Exception error ) { Log.Warning( "sBreen evidence cleanup: " + error.Message ); }
	}

	public void Fail( string reason )
	{
		if ( Failed ) return;
		Failed = true;
		Problem = reason.Length > 220 ? reason.Substring( 0, 220 ) : reason;
		if ( Starting )
		{
			var scripts = State.Modules.Scripts;
			scripts.FailedStart = scripts.Startup?.Problem is null;
			Data?.Discard();
			return;
		}
		if ( Binding is not null ) State.Modules.Scripts.RefreshRules = true;
		StopObservations();
		Contacts?.Stop();
		Stats?.Stop();
		State.Modules.Scripts.Interactions?.Stop( this );
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is not null && host.State == State && host.Adapter is not null ) host.Adapter.ScriptStop( Program.Id );
		SBHud.Stop( Program.Id );
		SBPicker.Stop( Program.Id );
		State.Modules.Scripts.Print( Program.Id, Problem );
		State.Modules.Scripts.Changed = true;
		Log.Warning( "[sBreen: " + Program.Id + "] " + Problem );
	}

	public void Command( SBHandler handler, Connection caller, List<SBValue> args )
	{
		var actor = SuperuserHostState.PlayerId( caller );
		if ( actor is null || !State.Has( actor, handler.Perm ) || !Enabled( handler.Gate ) || _running )
		{
			Superuser.Refuse( "denied", "An authorized player must run this command." );
			return;
		}
		_statAction = null;
		_statValues = null;
		_staged = null;
		if ( handler.Bulk )
		{
			var plan = new SBBulkPlan( this, handler, caller, actor );
			if ( !plan.Authorized() )
			{
				Superuser.Refuse( "denied", "Bulk actions require " + SuperuserPermissions.ScriptBulk + " and an active staff caller." );
				return;
			}
			_batch = plan;
			try { Run( handler, caller, args, true ); }
			finally { _batch = null; }
			if ( Failed ) Superuser.Refuse( "failed", Problem );
			else if ( State.Invocation.Refusal == "" )
			{
				var queue = State.Modules.Scripts.Bulk ??= new SBBulkQueue();
				queue.Submit( plan, Superuser.HasArg( "confirm" ) ? Superuser.ArgText( "confirm" ) : "" );
			}
			return;
		}
		_operation = handler.ObservationAction;
		Run( handler, caller, args, true );
		var staged = _staged;
		_staged = null;
		_operation = "";
		if ( Failed ) { Superuser.Refuse( "failed", Problem ); return; }
		if ( State.Invocation.Refusal != "" ) return;
		if ( staged is not null )
		{
			if ( handler.ObservationAction == "evidence.screenshot" ) Evidence.Screenshot( caller, handler.Perm, staged );
			else
			{
				var change = handler.ObservationAction.StartsWith( "appearance." ) ? Appearance.Execute( caller, handler, staged )
					: World.Execute( handler.ObservationAction, staged, caller, handler.Perm );
				if ( change.Outcome != "success" ) Superuser.Refuse( change.Outcome, change.Message );
				else Superuser.Reply( change.Message );
			}
			return;
		}
		if ( handler.WritesStats )
		{
			if ( Stats is null || _statAction is null )
			{
				Superuser.Refuse( "denied", "Choose a single stat operation." );
				return;
			}
			try { Stats.Execute( caller, handler, _statAction, _statValues ); }
			catch ( Exception error ) { Superuser.Refuse( "failed", SBChatText.Clean( error.Message, 220 ) ); }
			finally { _statAction = null; _statValues = null; }
			return;
		}
		if ( _propAction != "" )
		{
			State.Modules.Scripts.Protection.Execute( _propAction, args, caller, Program );
			return;
		}
		if ( _action is null ) return;
		var action = _action;
		_action = null;
		var invocation = State.Invocation;
		SuperuserCommandResult result;
		try { result = SuperuserCommandRunner.ScriptAction( State, caller, Program.Id, _owner, _target, action ); }
		finally { State.BeginInvocation( invocation ); }
		if ( result.Outcome != "success" ) Superuser.Refuse( result.Outcome, result.Message );
		else Superuser.Reply( result.Message );
	}

	public void Event( string name, List<SBValue> args )
	{
		if ( Observer( name, args ) ) State.Cancel();
	}

	public void FlushCombat()
	{
		if ( Failed || Starting || _retired ) return;
		try { World?.FlushCombat(); }
		catch { }
	}

	/// <summary>Before an update, keep what the handler can change: this instance goes on when the update fails.</summary>
	public void RunStop( bool undoable = false )
	{
		if ( _stopRan || Failed || Starting || _retired ) return;
		_stopRan = true;
		FlushCombat();
		if ( Failed || !Listens( "stop" ) ) return;
		if ( undoable )
		{
			_undoable = true;
			_buffersBefore = _buffers?.Copy();
			_samplesBefore = _samples?.Copy();
			Data?.BeforeStop();
		}
		try { Observer( "stop", new List<SBValue>() ); }
		catch { }
	}

	/// <summary>The update failed. A stop handler saves what it still held without clearing it, so its work has to go or the next stop would count it again.</summary>
	public void UndoStop()
	{
		if ( Failed || _retired ) return;
		_stopRan = false;
		if ( !_undoable ) return;
		_undoable = false;
		_buffers = _buffersBefore;
		_samples = _samplesBefore;
		_buffersBefore = null;
		_samplesBefore = null;
		_kv = null;
		_previous = null;
		try { Data?.UndoStop(); }
		catch ( Exception error ) { Fail( "Update rollback: " + error.Message ); }
	}

	// Native event adapters can veto their own event without cancelling an outer dispatch.
	public bool Observer( string name, List<SBValue> args, Connection viewer = null, SBVm budget = null )
	{
		if ( !Listens( name ) ) return false;
		budget ??= SBEventBudget.Begin( name );
		var skipTraining = _trainingOnly is not null && (name == "motion.sample" || name == "motion.tick") && !SBTrainingHost.Available( this );
		foreach ( var handler in _events[name] )
		{
			if ( skipTraining && _trainingOnly.Contains( handler ) ) continue;
			Run( handler, viewer, args, false, budget );
			if ( Failed || budget is not null && _aborted ) break;
			if ( Cancelled ) return true;
		}
		return false;
	}

	public void ChatEvent( SBHandler handler, Connection sender ) => Run( handler, sender, new List<SBValue> { new SBValue( "msg", "" ) }, false );

	public void CommandEvent( SBHandler handler, Connection caller, string name, string outcome )
	{
		var values = new List<SBValue> { new SBValue( "string", name ), new SBValue( "player", caller.SteamId.ToString() ) };
		if ( handler.Name == "command.after" ) values.Add( new SBValue( "string", outcome ) );
		Run( handler, caller, values, false );
	}

	int _asks;
	public int Runs { get; private set; }
	public long Steps { get; private set; }
	/// <summary>Script calls another module already has open while it waits for this one.</summary>
	public int Open;
	bool _aborted;
	bool _over;
	string _reported = "";

	/// <summary>A spent quota ends the current handler. It never disables the module: a player or another module could cause it.</summary>
	public Exception Over( string message )
	{
		_over = true;
		return new Exception( message );
	}

	// Players and other modules choose the values these handlers receive, so an error in one must not switch the module off.
	static bool Outside( string name ) => name == "gui.message" || name == "ui.query" || name == "hooks.request" || name == "http.response"
		|| name == "exports.request" || name == "exports.requestFor";

	void Stopped( string name, string message )
	{
		_aborted = true;
		if ( Starting || !_over && !Outside( name ) ) { Fail( name + ": " + message ); return; }
		var problem = SBChatText.Clean( name + ": " + message, 220 );
		State.Modules.Scripts.Print( Program.Id, problem );
		if ( _reported == problem ) return;
		_reported = problem;
		Log.Warning( "[sBreen: " + Program.Id + "] " + problem );
	}

	void Run( SBHandler handler, Connection caller, List<SBValue> args, bool command, SBVm budget = null )
	{
		Cancelled = false;
		if ( _running || !Enabled( handler.Gate ) ) return;
		if ( Program.RequiredAddons.Count > 0 )
		{
			var problem = SBAddons.LiveProblem( Program );
			if ( problem != "" ) { Fail( problem ); return; }
		}
		_running = true;
		Gate = handler.Gate;
		_command = command;
		_action = null;
		_propAction = "";
		_explicit = args;
		Caller = caller;
		_event = handler.Name;
		_permission = command ? handler.Perm : "";
		_calls = 0;
		_asks = 0;
		_cancel = false;
		_over = false;
		_aborted = false;
		Runs++;
		var vm = SBEventBudget.Handler( budget );
		if ( Open > 0 ) vm.Seed = Open;
		var before = vm.Used;
		var ended = false;
		var nested = State.Performance.ScriptMs;
		var started = RealTime.NowDouble;
		try
		{
			// Run is non-reentrant. Reuse the table, never its contents or execution counters.
			if ( command ) _locals["caller"] = new SBValue( "player", caller.SteamId.ToString() );
			for ( int i = 0; i < handler.Args.Count; i++ ) _locals[handler.Args[i].Name] = args[i];
			vm.Execute( handler, _locals, this );
			Cancelled = _cancel;
			ended = true;
		}
		catch ( Exception e )
		{
			ended = true;
			// The waiting module used up the room, so this one must not be switched off for it.
			if ( vm.TooDeep && vm.Seed > 0 ) _over = true;
			Stopped( handler.Name, e.Message );
		}
		finally
		{
			var own = Math.Max( 0.0, (RealTime.NowDouble - started) * 1000.0 - (State.Performance.ScriptMs - nested) );
			State.Performance.ScriptMs += own;
			Profiler?.Record( handler.Name, own, State.Performance.Frame );
			Steps += vm.Used - before;
			_locals.Clear();
			Caller = null;
			Gate = "";
			People = null;
			_explicit = null;
			_reader = null;
			_command = false;
			_running = false;
			Motion?.ClearTrace();
			if ( Query is null ) Appearance?.EndRun();
			// An error the engine lets nobody catch still has to switch the module off, or it would return every frame.
			if ( !ended ) Fail( handler.Name + ": the script engine stopped this handler." );
		}
	}

	public void SpendMessage()
	{
		if ( !SpendSignal() ) throw Over( "Chat/notification quota exceeded." );
	}

	public bool SpendSignal() => (_messages ??= new SBWindowLimit( 8, 5 )).Allow( RealTime.NowDouble );

	void RevokePages()
	{
		if ( _offers is null ) return;
		var hub = SBHub.Find();
		if ( hub is not null ) hub.Pages.Stop( hub, this );
	}

	public void Tick( float now )
	{
		if ( Failed ) return;
		try
		{
			Appearance?.Refresh();
			Motion?.Tick( now );
			World?.Tick( now );
			Evidence?.Tick( now );
			Archive?.Tick();
			Data?.Tick();
		}
		catch ( Exception error ) { Fail( "Observation update: " + error.Message ); return; }
	}

	public bool TickTimer( double now )
	{
		if ( Failed || _timers is null ) return false;
		var due = _timers.Take( now );
		if ( due is null || !Listens( "timer" ) ) return false;
		var args = new List<SBValue> { Text( due ) };
		var budget = new SBVm();
		foreach ( var handler in _events["timer"] )
		{
			Run( handler, null, args, false, budget );
			if ( Failed ) break;
		}
		return true;
	}

	SBValue Page( string name, List<SBValue> args )
	{
		if ( name == "pages.trusted" ) return SBDataValue.Bool( SBPageBundle.Allowed( args[0].Text, SBTrustedDomains.Read( State ) ) );
		if ( !IsJoin && (!_command || Caller is null || State.Invocation is null || State.Invocation.Caller != Caller
			|| State.Invocation.Refusal != "" || !State.Has( SuperuserHostState.PlayerId( Caller ), _permission )) )
			throw new Exception( "A reader needs a joining player or an authorized command caller." );
		if ( name == "pages.begin" )
		{
			_reader = new SBPageBundle();
			_reader.Start( args[0].Text, SuperuserArgumentParser.ReadInteger( args[1].Text ), SBTrustedDomains.Read( State ) );
		}
		else if ( name == "pages.show" )
		{
			if ( _reader is null || !_reader.Ready() ) throw new Exception( "Complete the reader before showing it." );
			var reader = _reader;
			_reader = null;
			var player = IsJoin ? State.FindPlayer( _explicit[0].Text ) : Caller;
			var hub = SBHub.Find();
			return SBDataValue.Bool( hub is not null && player is not null && (_offers ??= new SBWindowLimit( 32, 5 )).Allow( RealTime.NowDouble )
				&& hub.Pages.Send( hub, this, player, reader ) );
		}
		else
		{
			if ( _reader is null )
			{
				_reader = new SBPageBundle();
				_reader.Start( Program.Title, 0, SBTrustedDomains.Read( State ) );
			}
			if ( name == "pages.tab" ) _reader.Tab( args[0].Text );
			else if ( name == "ui.web_view" && Program.Grants.Contains( "ui.web_view" ) )
				_reader.Add( args[0].Text, args.Count > 1 ? args[1].Text : "", args.Count > 2 ? args[2].Text : "markdown" );
			else if ( name == "pages.website" && Program.Grants.Contains( "ui.web_view" ) ) _reader.Website( args[0].Text );
			else if ( name == "ui.html_view" ) _reader.Add( null, args[0].Text, args.Count > 1 ? args[1].Text : "html" );
			else throw new Exception( "Document capability denied." );
		}
		return new SBValue( "nil", "" );
	}

	public SuperuserStore ArchiveStore()
	{
		if ( Starting && State.Modules.Scripts.Startup is not null ) return State.Modules.Scripts.Startup;
		return State.Store;
	}

	// No outside observer sees a candidate. Buffers, timers, data, sync and queued hooks are private to
	// the running instance until the next tick. Durable writes are intercepted by SBStartupStore.
	static bool Defer( string name )
	{
		return name == "print" || name == "chat.broadcast" || name == "chat.sendTo" || name.StartsWith( "gui." );
	}

	public void AfterStart( System.Action deliver )
	{
		_afterStart ??= new List<System.Action>();
		if ( _afterStart.Count >= SBVm.MaximumHostCalls ) throw new Exception( "Startup effects limit reached." );
		_afterStart.Add( deliver );
	}

	SBValue Hold( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		if ( SBCatalog.Find( name ).Result != "void" ) throw new Exception( "A result must be checked during startup." );
		if ( name == "chat.broadcast" || name == "chat.sendTo" )
		{
			SpendMessage();
			SBChatText.Validate( args[args.Count - 1], "" );
		}
		if ( name == "print" && !(_prints ??= new SBWindowLimit( 40, 5 )).Allow( RealTime.NowDouble ) ) throw Over( "Console quota exceeded." );
		var gate = Gate;
		System.Action apply = () =>
		{
			Gate = gate;
			_calls = 0;
			Call( name, args, named );
		};
		AfterStart( apply );
		return new SBValue( "nil", "" );
	}

	public void Activated()
	{
		Starting = false;
		SBHub.Find()?.Pages.FinishStart( this, true );
		if ( _afterStart is null ) return;
		_event = "start";
		_running = true;
		var messages = _messages;
		_messages = null;
		_prints = null;
		try
		{
			foreach ( var apply in _afterStart )
			{
				try { apply(); }
				catch ( Exception e ) { State.Modules.Scripts.Print( Program.Id, "Startup delivery: " + e.Message ); }
			}
		}
		finally { _afterStart = null; _messages = messages; _running = false; Gate = ""; }
	}

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		var callLimit = !_command && _event == "stop" ? SBVm.MaximumStopCalls : SBVm.MaximumHostCalls;
		if ( !_running || Failed || _retired || ++_calls > callLimit ) throw new Exception( "Host-call limit reached." );
		if ( !_command && _event == "stop" )
		{
			var allowed = name.StartsWith( "text." ) || name.StartsWith( "math." )
				|| name.StartsWith( "data." ) || name.StartsWith( "db." ) || name.StartsWith( "kv." )
				|| name.StartsWith( "buffer." ) || name == "server.now" || name == "server.clock";
			if ( !allowed ) throw new Exception( "Only data operations are permitted in stop." );
		}
		if ( name == "combat.pull" || name == "combat.pullNum" )
		{
			if ( _command || _event != "combat.batch" || CombatBatch is null ) return name == "combat.pullNum" ? SBDataValue.Number( 0 ) : Text( "" );
			var index = SuperuserArgumentParser.ReadInteger( args[0].Text );
			if ( index < 0 || index >= CombatBatch.Count ) return name == "combat.pullNum" ? SBDataValue.Number( 0 ) : Text( "" );
			var pull = CombatBatch[(int)index];
			return name == "combat.pullNum" ? SBDataValue.Number( pull.NumberField( args[1].Text ) ) : Text( pull.Field( args[1].Text ) );
		}
		if ( name == "combat.group" || name == "combat.groupNum" )
		{
			if ( _command || _event != "combat.summary" || CombatSummary is null ) return name == "combat.groupNum" ? SBDataValue.Number( 0 ) : Text( "" );
			var index = SuperuserArgumentParser.ReadInteger( args[0].Text );
			if ( index < 0 || index >= CombatSummary.Count ) return name == "combat.groupNum" ? SBDataValue.Number( 0 ) : Text( "" );
			var group = CombatSummary[(int)index];
			return name == "combat.groupNum" ? SBDataValue.Number( group.NumberField( args[1].Text ) ) : Text( group.Field( args[1].Text ) );
		}
		if ( Starting && Defer( name ) ) return Hold( name, args, named );
		// An unstaged provider might write or send on a synchronous request. Never give it a
		// candidate's identity. Ordinary calls resolve the live provider afresh on every invocation.
		if ( Starting && (name == "exports.call" || name == "exports.callFor") ) return Text( "" );
		if ( name.StartsWith( "profiler." ) ) return Profiler.Call( this, name, args );
		if ( name.StartsWith( "text." ) ) return SBDataText.Call( name, args );
		if ( name.StartsWith( "math." ) ) return SBMath.Call( name, args );
		if ( Data is not null && (name.StartsWith( "data." ) || name.StartsWith( "db." ) || name.StartsWith( "sync." )) ) return Data.Call( name, args );
		if ( name.StartsWith( "gui." ) ) return SBGuiHost.Call( this, name, args, named );
		if ( name.StartsWith( "tag." ) ) return SBTagHost.Call( this, name, args );
		if ( name == "game.property" ) return SBMenuProperty.Read( this, args );
		if ( name.StartsWith( "pages." ) || name == "ui.web_view" || name == "ui.html_view" ) return Page( name, args );
		if ( name == "http.get" || name == "http.head" )
		{
			var hub = SBHub.Find();
			if ( hub is null || (!_command && _event != "start") || args[1].Text.Length > 64 ) return SBDataValue.Bool( false );
			return SBDataValue.Bool( hub.Pages.Read( new SBPageRequest { Script = this, Gate = Gate, Key = args[1].Text, Url = args[0].Text },
				name == "http.head" ? "HEAD" : "GET" ) );
		}
		if ( Query is not null && name.StartsWith( "ui." ) ) return Query.Emit( name, args );
		if ( name.StartsWith( "msg." ) || name.StartsWith( "chat." ) ) return SBChat.Call( this, name, args, named );
		if ( name == "permission.declare" && _event == "permissions" && !_command )
		{
			var key = args[0].Text;
			if ( !SBDataValue.LocalPermission( Program, key ) || Program.PermissionRanks[key] != args[3].Text )
				throw new Exception( "Invalid permission declaration." );
			if ( (key == SBPropContract.Owner || key == SBPropContract.Clean) && args[3].Text == "player"
				|| key == SBPropContract.Bypass && args[3].Text != "" && args[3].Text != "admin" ) throw new Exception( "Unsafe permission default." );
			Superuser.Permission( key, args[1].Text, args[2].Text, args[3].Text, Program.Title );
			Declarations ??= new List<string>();
			Declarations.Add( key );
			return null;
		}
		if ( name == "stats.publish" || name == "stats.expose" ) return SBPublicValues.Call( this, name, args, named );
		if ( name.StartsWith( "stats." ) )
		{
			if ( !_command || Caller is null ) throw new Exception( "Stat calls require a command." );
			if ( SBCatalog.Find( name ).Result != "void" ) return SBStatService.Read( this, name, args );
			if ( Stats is null || _permission != Program.Stats.Perm || _statAction is not null || !Named( args[0] ) )
			{
				Superuser.Refuse( "denied", "Choose one stat action for an explicit ID." );
				return null;
			}
			_statAction = name;
			_statValues = args;
			return null;
		}
		if ( name.StartsWith( "session." ) || name.StartsWith( "grip." ) )
		{
			if ( State.Modules.Scripts.Interactions is null || (name.StartsWith( "session." ) ? !_command : _command || _event != "grip.input") )
				throw new Exception( "No active interaction." );
			return State.Modules.Scripts.Interactions.Call( this, name, args, _permission );
		}
		if ( name == "command.reject" && _command )
		{
			Superuser.Refuse( "denied", SBChatText.Clean( args[0].Text, 180 ) );
			return null;
		}
		if ( SBPropContract.Operation( name ) )
		{
			if ( !_command || Caller is null || _propAction != "" || _action is not null || Binding is null )
				throw new Exception( "One explicit, caller-bound operation is required." );
			SBOwnershipGate.Authorize( this, name, args, _explicit );
			_propAction = name;
			return null;
		}
		if ( !_command && Binding is not null && SBRuleBinding.Hook( _event ) && !name.StartsWith( "settings." ) )
			return Binding.Call( _event, name, args );
		if ( name == "training.key" || name == "training.size" )
		{
			if ( _samples is null ) return name == "training.key" ? SBDataValue.Text( "" ) : SBDataValue.Int( 0 );
			return _samples.Call( name == "training.key" ? "buffer.key" : "buffer.size", args, RealTime.NowDouble );
		}
		if ( name.StartsWith( "training." ) ) return SBTrainingHost.Call( this, name, args );
		if ( name.StartsWith( "buffer." ) )
		{
			if ( args.Count > 0 && args[0].Text.StartsWith( "training:" ) && Program.Capabilities.Contains( "training.enabled" ) )
			{
				_samples ??= new SBBuffers();
				return _samples.Call( name, args, RealTime.NowDouble );
			}
			_buffers ??= new SBBuffers( Program.Capabilities.Contains( "archive.save" ) );
			return _buffers.Call( name, args, RealTime.NowDouble );
		}
		if ( Archive is not null && SBArchiveCatalog.Uses( name ) ) return Archive.Call( name, args, _buffers );
		if ( name == "pulse.send" ) return SBPeerPulse.Send( this, args );
		if ( Motion is not null && SBMotionCatalog.Uses( name ) ) return Motion.Call( name, args, named );
		if ( SBCatalog.JournalOperation( name ) )
		{
			if ( !_command || Caller is null || _operation != name || _staged is not null || _action is not null || _propAction != "" )
				throw new Exception( "One explicit, caller-bound journaled action is required." );
			if ( name == "appearance.revalidate" )
			{
				_staged = args;
				return null;
			}
			if ( SBCatalog.TargetOperation( name ) )
			{
				if ( args[0].Kind != "player" || !Named( args[0] ) ) throw new Exception( "Select a player explicitly." );
				if ( name != "replay.save" )
				{
					_staged = args;
					return null;
				}
			}
		}
		if ( Appearance is not null && name.StartsWith( "appearance." ) ) return Appearance.Call( name, args );
		if ( name == "people.hasPerm" && !_command && _event == "appearance.applying" && Appearance?.Decision is not null )
		{
			var subject = SBDataValue.Handle( args[0] );
			var key = args[1].Text;
			return SBDataValue.Bool( subject == Appearance.Decision.Subject && SBDataValue.LocalPermission( Program, key ) && State.Has( subject, key ) );
		}
		if ( World is not null && SBWorldSignalCatalog.Uses( name ) ) return World.Call( name, args, named );
		if ( Evidence is not null && SBEvidenceCatalog.Uses( name ) ) return Evidence.Call( name, args, named );
		if ( name.StartsWith( "ledger." ) ) return Ledger( name, args );
		if ( name.StartsWith( "kv." ) ) return Storage( name, args );
		if ( name == "hooks.player" )
		{
			var reference = args[0].Text;
			if ( !Program.LabelImports.Contains( reference ) ) throw new Exception( "Undeclared player label." );
			var label = SBLabelBinding.Find( State, reference );
			return Text( label is null ? "" : label.Resolve( SBDataValue.Handle( args[1] ), Stack + 8 ) );
		}
		if ( name.StartsWith( "ranks." ) ) return SBStyles.Rank( State, name, args[0].Text );
		if ( name == "label.show" && !_command && _event == "label.resolve" ) return Styles.Answer( args[0].Text, args[1].Text );
		if ( name == "styles.get" ) return Text( Styles.Book.Get( args[0].Text, args[1].Text ) );
		if ( name == "styles.mayAssign" && _command ) return SBDataValue.Bool( Styles.MayAssign( SuperuserHostState.PlayerId( Caller ), _permission, args[0].Text ) );
		if ( name == "styles.set" && _command ) return SBDataValue.Bool( SpendWrite() && Styles.Save( _permission, args ) );
		if ( name == "exports.call" || name == "exports.callFor" )
		{
			// SBSignals limits the work these calls may cause. The count keeps one handler from flooding a provider.
			if ( ++_asks > 8 ) throw Over( "Use at most 8 module calls per handler." );
		}
		if ( name == "exports.trusts" ) return SBDataValue.Bool( SBExportsCatalog.Trusts( args[0].Text, args[1].Text ) );
		if ( name.StartsWith( "hooks." ) || name.StartsWith( "exports." ) ) return State.Modules.Scripts.Signals.Call( this, name, args );
		if ( name == "records.set" || name == "records.toggle" || name == "records.delete" || name == "records.travel" )
		{
			if ( !_command || Caller is null || Records is null ) throw new Exception( "Record management requires an authorized caller." );
			return Records.Change( name, Caller, args );
		}
		if ( name.StartsWith( "contact." ) || name.StartsWith( "records." ) )
		{
			if ( Contacts is null || (name.StartsWith( "contact." ) && !_event.StartsWith( "contact." )) ) throw new Exception( "Missing collection or contact context." );
			return Contacts.Call( name, args );
		}
		if ( name == "space.pick" ) return SBPicker.Begin( this, _permission, args );
		if ( name.StartsWith( "space." ) ) return SBSpace.Call( this, name, args, Subject );
		if ( name.StartsWith( "hud." ) ) return SBHud.Call( this, name, args );
		if ( name.StartsWith( "addons." ) ) return SBAddons.Call( this, name, args[0].Text );
		if ( name == "event.tool" ) return Text( EventTool );
		if ( name == "event.asset" ) return Text( EventAsset );
		if ( name == "game.require" ) return SBDataValue.Bool( Game.Ident == Program.Game );
		if ( name.StartsWith( "game." ) )
		{
			var host = SuperuserHost.Find( Game.ActiveScene );
			if ( host is null || host.State != State || host.Adapter is null || !SuperuserHost.IsHostMachine() ) throw new Exception( "Game queries unavailable." );
			return host.Adapter.ScriptQuery( this, name, args );
		}
		if ( name.StartsWith( "people." ) || name.StartsWith( "metrics." )
			|| name.StartsWith( "server." ) && name != "server.lock" && name != "server.unlock" ) return SBDataApi.Call( this, name, args );
		if ( name.StartsWith( "settings." ) )
		{
			var key = Program.Id + "." + name.Substring( 9 );
			var definition = State.Settings.Registry.Definition( key );
			if ( definition is null || definition.Module != Program.Id ) throw new Exception( "Unknown setting." );
			var kind = definition.Kind == "integer" ? "int"
				: definition.Kind == "choice" || definition.Kind == "text" || definition.Kind == "list" ? "string"
				: definition.Kind;
			if ( !_command && _event == "appearance.applying" && Appearance?.Decision is not null )
				return new SBValue( kind, State.Settings.Registry.ValueFor( key, State.Resolver.SettingRanks( Appearance.Decision.Subject ) ) );
			return new SBValue( kind, State.Settings.Registry.Value( key ) );
		}
		if ( name.StartsWith( "player." ) )
		{
			var id = SBDataValue.Handle( args[0] );
			if ( name == "player.id" ) return Text( id );
			if ( name == "player.hidden" ) return SBDataValue.Bool( SBDataApi.Hidden( this, id ) );
			if ( name == "player.name" ) return Text( State.FindPlayer( id )?.DisplayName ?? id );
			if ( name == "player.rank" ) return Text( State.Resolver.RankGroup( id ) );
		}
		if ( name == "hasPerm" ) return SBDataValue.Bool( Caller is not null && SBDataValue.LocalPermission( Program, args[0].Text ) && State.Has( Caller.SteamId.ToString(), args[0].Text ) );
		if ( name == "logs.open" ) return SBLogLink.Open( this, args[0] );
		if ( name == "logs.include" && !_command && SBCatalog.Activity( _event ) ) { IncludeActivity = Math.Max( IncludeActivity, SBLogLink.Limit( args ) ); return null; }
		if ( name == "logs.record" )
		{
			if ( !(_records ??= new SBWindowLimit( 12, 5 )).Allow( RealTime.NowDouble ) ) return SBDataValue.Bool( false );
			var targets = new List<string>();
			if ( args.Count > 2 && SuperuserSteamId.IsValid( args[2].Text ) ) targets.Add( args[2].Text );
			var actor = Caller is null ? SuperuserRankResolver.Console : SuperuserHostState.PlayerId( Caller );
			var tag = "[sBreen: " + Program.Id + "] ";
			var entry = State.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, actor ?? SuperuserRankResolver.Console,
				Caller is null ? "Server" : Caller.DisplayName, "event." + Program.Id + "." + args[0].Text,
				tag + SBChatText.Clean( args[1].Text, 440 ), targets, "success", "", Starting ? State.Modules.Scripts.Startup : null );
			return SBDataValue.Bool( entry is not null );
		}
		if ( name == "print" )
		{
			if ( !(_prints ??= new SBWindowLimit( 40, 5 )).Allow( RealTime.NowDouble ) ) throw Over( "Console quota exceeded." );
			State.Modules.Scripts.Print( Program.Id, args[0].Text );
		}
		else if ( name.StartsWith( "timers." ) )
			return (_timers ??= new SBTimers()).Call( name, args, RealTime.NowDouble, Gate ) ?? new SBValue( "nil", "" );
		else if ( name == "event.cancel" )
		{
			if ( _command || !SBCatalog.Cancellable( _event ) ) throw new Exception( "Event cannot be cancelled." );
			_cancel = true;
		}
		else Stage( name, args );
		return new SBValue( "nil", "" );
	}

	static SBValue Text( string text ) => new SBValue( "string", text );

	string FieldFile( string version ) => (Registry ? "" : "local-") + SBFields.File( version );

	public string Persistent( string file, string prefix, string suffix )
	{
		var value = State.ReadModuleData( Program.Id, file );
		if ( value is not null ) return value;
		_legacy ??= State.Data.ModuleData.Names( State.Store, Program.Id );
		var prior = SBUpdates.LegacyFile( _legacy, prefix, suffix, Program.Version );
		return prior == "" ? null : State.ReadModuleData( Program.Id, prior );
	}

	SBValue Ledger( string name, List<SBValue> args )
	{
		const int pages = 32;
		var requested = SuperuserArgumentParser.ReadInteger( args[0].Text );
		if ( requested < 0 || requested >= pages ) throw new Exception( "Ledger page must be between 0 and 31." );
		var page = (int)requested;
		_ledger ??= new SBLedgerPage[pages];
		if ( _ledger[page] is null )
		{
			_calls += 15;
			if ( _calls > SBVm.MaximumHostCalls ) throw new Exception( "Ledger read budget exceeded." );
			_ledger[page] = new SBLedgerPage( this, page );
		}
		if ( name == "ledger.put" || name == "ledger.remove" )
		{
			if ( !SpendWrite() ) return SBDataValue.Bool( false );
			return SBDataValue.Bool( _ledger[page].Save( this, args[1].Text, name == "ledger.put" ? args[2].Text : null ) );
		}
		return _ledger[page].Read( name, args.Count > 1 ? args[1] : null );
	}

	SBValue Storage( string name, List<SBValue> args )
	{
		var key = args[0].Text;
		if ( !SuperuserKey.IsValid( key ) || key.Length > 48 ) throw new Exception( "Invalid storage key." );
		var file = Registry ? "sbreen-kv" : "local-sbreen-kv";
		_kv ??= new SBFields( Persistent( file, file + "-", "" ), Program.Version );
		var fields = _kv.Values;
		if ( name == "kv.previous" )
		{
			var version = args[1].Text;
			if ( !SBRegistryWire.Version( version ) || !SBRegistryWire.Newer( Program.Version, version ) ) throw new Exception( "Read only an earlier release." );
			if ( _previous is null || _from != version )
			{
				if ( !SpendWrite() ) throw Over( "Storage migration quota exceeded." );
				var writer = _kv.WriterAt( version );
				var saved = writer == _kv.Previous ? _kv.Snapshot : null;
				saved ??= State.ReadModuleData( Program.Id, FieldFile( writer ) );
				if ( saved is null )
				{
					var names = State.Data.ModuleData.Names( State.Store, Program.Id );
					var prior = SBUpdates.LegacyFile( names, file + "-", "", version );
					if ( prior != "" ) saved = State.ReadModuleData( Program.Id, prior );
				}
				_previous = SBFields.Load( saved );
				_from = version;
			}
			return Text( SBFields.Field( _previous, key ) );
		}
		if ( name == "kv.get" ) return Text( SBFields.Field( fields, key ) );
		if ( !SpendWrite() ) throw Over( "Storage write quota exceeded." );
		if ( name == "kv.delete" ) { if ( !fields.Remove( key ) ) return Text( "" ); }
		else if ( name == "kv.set" )
		{
			if ( args[1].Text.Length > 1024 || fields.Count >= 128 && !fields.ContainsKey( key ) ) throw new Exception( "Module storage full." );
			if ( fields.ContainsKey( key ) && fields[key].GetValue<string>() == args[1].Text ) return Text( args[1].Text );
			fields[key] = JsonValue.Create( args[1].Text );
		}
		else throw new Exception( "Unknown storage operation." );
		// Freeze the previous writer before replacing its stable document. During startup both
		// writes are staged, in this order. Never overwrite the stable copy if preserving it fails.
		var updated = _kv;
		_kv = null;
		var json = updated.Pack( Program.Version );
		if ( updated.Snapshot is not null )
		{
			var failed = State.WriteModuleData( Program.Id, FieldFile( updated.Previous ), updated.Snapshot );
			if ( failed is not null ) throw new Exception( failed );
			updated.Snapshot = null;
		}
		var problem = State.WriteModuleData( Program.Id, file, json );
		if ( problem is not null ) throw new Exception( problem );
		_kv = updated;
		return Text( "" );
	}

	// A roster handle is eligible only during a declared bulk review. Strings, timers and event
	// observers never gain authority. Both paths use exactly the same native token builders.
	void Stage( string name, List<SBValue> args )
	{
		if ( !_command || Caller is null || _action is not null || _propAction != "" || _operation != "" ) throw new Exception( "One explicit, caller-bound action required." );
		if ( _batch is not null && (_batch.Handler.BulkAction != name || !SBBulkPolicy.Action( name )) )
			throw new Exception( "Action is outside the bulk command's scope." );
		_owner = "playercommands";
		_target = "";
		if ( name == "presets.save" || name == "presets.load" )
		{
			_owner = SuperuserDispatcher.SuperuserOwner;
			_action = new List<string> { "preset", name == "presets.load" ? "load" : "save", Program.Id, args[0].Text };
			if ( args.Count == 2 ) _action.Add( args[1].Text );
			return;
		}
		if ( name == "maps.change" )
		{
			if ( args[0].Kind != "map" || !Named( args[0] ) ) throw new Exception( "Select a map explicitly." );
			_owner = "maps";
			_action = new List<string> { "mapcountdown", args[0].Text, args.Count == 2 ? args[1].Text : "10" };
			return;
		}
		if ( name == "maps.cancel" ) { _action = new List<string> { "mapcancel" }; return; }
		if ( name == "server.lock" ) { _action = new List<string> { "lock", args[0].Text }; return; }
		if ( name == "server.unlock" ) { _action = new List<string> { "unlock" }; return; }
		if ( !args[0].IsPlayer || !(Named( args[0] ) || _batch is not null && People is not null && People.Contains( args[0].Text )) )
			throw new Exception( "Select a player explicitly or declare a reviewed bulk command." );
		_target = args[0].Text;
		switch ( name )
		{
			case "players.kick": _owner = SuperuserDispatcher.SuperuserOwner; _action = new List<string> { "kick", _target, args[1].Text }; break;
			case "players.warn": _owner = SuperuserDispatcher.SuperuserOwner; _action = new List<string> { "warn", _target, args[1].Text }; break;
			case "players.gag": _owner = SuperuserDispatcher.SuperuserOwner; _action = new List<string> { "gag", _target, args[1].Text, args[2].Text }; break;
			case "players.ungag": _owner = SuperuserDispatcher.SuperuserOwner; _action = new List<string> { "ungag", _target, args[1].Text }; break;
			case "players.slay": case "players.respawn": case "players.release": case "players.return": case "players.unstuck": case "players.resetMovement": case "players.exitNoclip":
				_action = new List<string> { name.Substring( 8 ).ToLowerInvariant(), _target }; break;
			case "players.armor": case "players.god": case "players.jail":
				_action = new List<string> { name.Substring( 8 ), args[1].Text, _target }; break;
			case "players.teleport":
				var point = args[1].Text + "," + args[2].Text + "," + args[3].Text;
				_action = new List<string> { "teleport", args.Count > 4 ? point + "," + args[4].Text : point, _target }; break;
			case "players.collision":
				_action = new List<string> { "collision", args[1].Text == "true" ? "on" : args.Count > 2 ? args[2].Text : "2", _target }; break;
			case "players.movement":
				if ( !SuperuserKey.IsValid( args[1].Text ) ) throw new Exception( "Invalid movement key." );
				_action = new List<string> { "movement", args[1].Text + ":" + args[2].Text, _target }; break;
			case "props.freeze": _action = new List<string> { "freezeprops", _target }; break;
			case "bans.ban": _owner = SuperuserDispatcher.SuperuserOwner; _action = new List<string> { "ban", _target, args[1].Text, args[2].Text }; break;
			case "players.health":
				var hp = SuperuserArgumentParser.IsInteger( args[1].Text ) ? SuperuserArgumentParser.ReadInteger( args[1].Text ) : 0;
				if ( hp < 1 || hp > 1000 ) throw new Exception( "Health must be between 1 and 1000." );
				_action = new List<string> { "hp", args[1].Text, _target };
				break;
			case "players.goto": _action = new List<string> { "goto", _target }; break;
			case "players.bring": _action = new List<string> { "bring", _target }; break;
			case "players.freeze": _action = new List<string> { "freeze", _target }; break;
			case "players.unfreeze": _action = new List<string> { "unfreeze", _target }; break;
			case "props.clear": _owner = "propprotection"; _action = new List<string> { "cleanprops", _target }; break;
			default: throw new Exception( "Host operation denied." );
		}
		if ( _batch is not null )
		{
			_batch.Add( _owner, _target, _action );
			_action = null;
		}
	}

	public bool Named( SBValue value )
	{
		foreach ( var explicitValue in _explicit ) if ( explicitValue.Kind == value.Kind && explicitValue.Text == value.Text ) return true;
		return false;
	}
}
