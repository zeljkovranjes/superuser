/// <summary>
/// The owner-installed sBreen modules and the external Workshop addons on the host. sBreen modules start
/// in dependency order with all-or-nothing starts, switched on and off by owners, and handed the game's events (from
/// the host and the game's adapter), which any of them may cancel. A module that throws in an event is logged and the others still run.
/// External addons are found by <see cref="SuperuserAddons"/>, stay off until an owner turns them on, and are stopped
/// when they keep failing or take too much of the server's time.
/// </summary>
public sealed class SuperuserModules
{
	const float FaultLogSeconds = 10f;

	// Breen forbids mutable static fields: a static readonly holder
	static readonly SuperuserHostState[] Ending = new SuperuserHostState[1];

	/// <summary>The host's state while one of its modules stops; else null. On a map change the scene no longer finds Superuser then, and a module must still be able to save.</summary>
	public static SuperuserHostState Stopping() => Ending[0];
	SBRuntime _scripts;
	public SBRuntime Scripts => _scripts ??= new SBRuntime();
	bool _initialized;
	HashSet<string> _waitingAddons;
	float _nextAddons;

	List<SuperuserModuleEntry> _entries = new List<SuperuserModuleEntry>();
	List<SuperuserModule> _instances = new List<SuperuserModule>();
	List<float> _faultedAt = new List<float>();
	SuperuserModuleTimings _timings;

	/// <summary>The id of the module whose Start is running (the owner of what it registers); "" otherwise.</summary>
	public string Registering { get; private set; } = "";

	/// <summary>The external addons: found, approved, and what they registered beyond commands, permissions and settings.</summary>
	public SuperuserAddons Addons { get; private set; } = new SuperuserAddons();

	// Calls of external addons that haven't returned, innermost last: when each began, and what all modules together had
	// cost by then. s&box ends a call whose loop or recursion never ends with an error no catch sees, and with it
	// everything up to the engine. A finally still runs then, but the first script method or lambda it calls can fail: it
	// may only set fields and change lists. So each call notes in its finally that it fell, and Settle does the rest
	List<SuperuserModuleEntry> _open = new List<SuperuserModuleEntry>();
	List<string> _openHooks = new List<string>();
	List<double> _openSince = new List<double>();
	List<double> _openCosts = new List<double>();
	List<int> _fallen = new List<int>();
	List<double> _fallenAt = new List<double>();

	// The calls that were cut off since the last frame, and why their addon must stop, or null
	List<SuperuserModuleEntry> _cut = new List<SuperuserModuleEntry>();
	List<string> _cutHooks = new List<string>();
	List<string> _cutVerdicts = new List<string>();

	List<SuperuserModuleEntry> _halted = new List<SuperuserModuleEntry>();

	/// <summary>
	/// What s&amp;box cut short, for the next frame, in order: the rest of a command (a Func that returns its result), and
	/// after it who waits for the answer (an Action). Added to in a finally, see <see cref="Settle"/>.
	/// </summary>
	public List<object> Unfinished = new List<object>();

	// The addons started since the last time everyone heard of it: a start that is cut off doesn't lose the others
	List<string> _started = new List<string>();
	int _nextTick;
	SuperuserHostState _state;

	/// <summary>The external addon whose command is being handled, and who ran it (null: the console).</summary>
	public string Acting { get; private set; } = "";
	public Connection ActingCaller { get; private set; }

	/// <summary>
	/// Only explicit, pinned sBreen installs run from here. A class another addon mounted never does: it waits for
	/// <see cref="SuperuserAddons"/> to find it and for an owner to turn it on.
	/// </summary>
	public void Initialize( SuperuserHostState state, SuperuserHost host )
	{
		if ( _initialized || !Scripts.Prepare() ) return;
		StopAll( state );
		_entries.Clear();
		_instances.Clear();
		_faultedAt.Clear();
		Addons.Again();
		var ids = Scripts.Projects.Keys.ToList();
		ids.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		foreach ( var id in ids ) Create( state, id );
		Introduce( state, host );
		// Startup handlers can submit a bounded document request before the first publish.
		SBHub.Ensure( host );

		foreach ( var entry in SuperuserModulePlan.Order( _entries, state.Data.Modules ) ) Start( state, entry );
		_initialized = true;

		// Fresh instances never heard who is already online: each gets OnJoin for them, so every OnLeave has its OnJoin
		state.RejoinModules();

		Refresh( state, host );
		foreach ( var entry in _entries )
			if ( entry.State == "failed" || entry.State == "skipped" && !Addons.Expects( state, entry ) ) state.NotifyStaff( host, $"The module {Label( entry )} isn't running: {entry.Reason}" );
		Log.Info( $"Superuser: modules: {Summary()}" );
	}

	void Refresh( SuperuserHostState state, SuperuserHost host )
	{
		state.Rebuild( host );
		state.CatalogsChanged();
		Scripts.Bind( state );
		SBHub.Ensure( host ).Publish( state );
	}

	public void Tick( SuperuserHostState state, SuperuserHost host )
	{
		_state = state;
		CutOff( state, host );
		// Breen preserves existing instances on a live code update. Never continue dispatching
		// the old catalog if the host has switched to a different installation manifest.
		if ( _initialized && (_scripts is null || Installed() != _scripts.Projects.Count) ) _initialized = false;
		if ( !_initialized ) { Initialize( state, host ); return; }
		Addons.Tick( state, host, this );
		if ( _timings is not null && RealTime.NowDouble >= _timings.Until ) _timings = null;
		if ( _waitingAddons is not null && _waitingAddons.Count > 0 && RealTime.Now >= _nextAddons ) ResumeAddons( state, host );
		_scripts.Tick( state, host );
		if ( !_scripts.Changed ) return;
		_scripts.Changed = false;
		for ( int i = 0; i < _entries.Count; i++ )
		{
			var script = _instances[i] as SBModule;
			var fault = script?.Instance;
			if ( fault is null || !fault.Failed ) continue;
			// Stopping lets go of the instance, and with it the reason.
			Stop( state, i );
			MarkFault( _entries[i], fault );
		}
		StopDependents( state );
		Refresh( state, host );
	}

	/// <summary>
	/// What addons hear and do on their own, after everything of Superuser's in this frame: an addon that s&amp;box cuts
	/// off takes the rest of the frame with it.
	/// </summary>
	public void RunAddons( SuperuserHostState state, SuperuserHost host )
	{
		if ( _initialized ) Addons.Run( state, host, this );
	}

	/// <summary>
	/// Counts the addon call that s&amp;box cut off, if there is one. Asked before anything else of an addon runs, so
	/// whatever the same frame still brings finds the addon paused. The next frame tells staff.
	/// </summary>
	public void Settle()
	{
		if ( _fallen.Count == 0 ) return;
		// One call can start another: the innermost never ended, and it fell first. The others ended with it
		var entry = _open[_fallen[0]];
		var hook = _openHooks[_fallen[0]];
		var spent = (_fallenAt[0] - _openSince[_fallen[0]]) * 1000.0;
		var cost = _openCosts[0];
		_open.Clear();
		_openHooks.Clear();
		_openSince.Clear();
		_openCosts.Clear();
		_fallen.Clear();
		_fallenAt.Clear();
		Acting = "";
		ActingCaller = null;
		Addons.Depth = 0;
		Addons.News.Origin = "";
		if ( _state is not null )
		{
			_state.Unwound();
			_state.Performance.ScriptMs = Math.Max( _state.Performance.ScriptMs, cost + spent );
			Addons.Spent( entry.Id, hook, spent, _state.Performance.Frame );
		}
		_cut.Add( entry );
		_cutHooks.Add( hook );
		_cutVerdicts.Add( entry.Health.Endless( hook, RealTime.NowDouble ) );
	}

	// Finishes what s&box cut off since the last frame
	void CutOff( SuperuserHostState state, SuperuserHost host )
	{
		Settle();
		for ( int i = 0; i < _cut.Count; i++ )
		{
			var entry = _cut[i];
			Log.Warning( $"Superuser: {_cutHooks[i]} of the addon {entry.Id} never ended, so s&box cut it off." );
			if ( !entry.IsRunning || !_entries.Contains( entry ) ) continue;
			if ( _cutVerdicts[i] is not null ) Addons.Condemn( entry.Id, _cutVerdicts[i] );
			if ( _cutHooks[i] != SuperuserAddonHealth.Judged ) Addons.Slow( state, entry, _cutHooks[i], "never ended, so s&box cut it off" );
		}
		_cut.Clear();
		_cutHooks.Clear();
		_cutVerdicts.Clear();
		while ( _halted.Count > 0 )
		{
			var entry = _halted[0];
			_halted.RemoveAt( 0 );
			Log.Warning( $"Superuser: Stop of the module {entry.Id} never ended, so s&box cut it off." );
			MarkHalted( state, entry );
			Undo( state, entry.Id );
			if ( entry.External ) Addons.Say( state, entry, "stop", "Its Stop never ended, so s&box cut it off." );
			StopDependents( state );
			SBWiring.Refresh( state );
			Refresh( state, host );
		}
		if ( Registering != "" )
		{
			var starting = Entry( Registering );
			Registering = "";
			if ( starting is not null )
			{
				Undo( state, starting.Id );
				starting.Mark( "failed", "Its start never ended, so s&box cut it off." );
				if ( starting.External )
				{
					Addons.Say( state, starting, "fail", starting.Reason );
					StartAddons( state, host );
				}
			}
		}
		SuperuserCommandResult result = null;
		while ( Unfinished.Count > 0 )
		{
			var next = Unfinished[0];
			Unfinished.RemoveAt( 0 );
			if ( next is System.Action<SuperuserCommandResult> answer )
			{
				answer( result ?? SuperuserCommandResult.Refused( "failed", "An addon never ended, so s&box cut this off." ) );
				result = null;
				continue;
			}
			var waits = Unfinished.Count > 0 && Unfinished[0] is System.Action<SuperuserCommandResult> ? Unfinished[0] : null;
			var ended = false;
			try
			{
				result = ((System.Func<SuperuserCommandResult>)next)();
				ended = true;
			}
			finally
			{
				// Another addon was cut off in the rest: who waits for the answer still comes after what is left now
				if ( !ended && waits is not null )
				{
					Unfinished.RemoveAt( 0 );
					Unfinished.Add( waits );
				}
			}
		}
	}

	int Installed()
	{
		var count = 0;
		foreach ( var entry in _entries ) if ( !entry.External ) count++;
		return count;
	}

	// Quarantine dependent modules, too. Do not reactivate a faulted program on an unrelated edit.
	void StopDependents( SuperuserHostState state )
	{
		for ( int pass = 0; pass < _entries.Count; pass++ )
		{
			var stopped = false;
			for ( int i = 0; i < _entries.Count; i++ )
			{
				var entry = _entries[i];
				if ( !entry.IsRunning ) continue;
				var missing = NotRunning( entry.Requires );
				if ( missing is null ) continue;
				Stop( state, i );
				MarkWaiting( entry, missing );
				stopped = true;
			}
			if ( !stopped ) break;
		}
	}

	void MarkWaiting( SuperuserModuleEntry entry, string missing )
	{
		var reason = "Waiting for " + missing + ".";
		if ( _waitingAddons is not null && _waitingAddons.Contains( missing ) ) WaitForAddon( entry, reason );
		else entry.Mark( "skipped", reason );
	}

	void MarkFault( SuperuserModuleEntry entry, SBInstance fault )
	{
		if ( fault.MissingAddon ) WaitForAddon( entry, fault.Problem );
		else entry.Mark( "failed", fault.Problem );
	}

	// Whoever stopped it was cut off with it and never said why: only a skipped module starts again once what it needs is back
	void MarkHalted( SuperuserHostState state, SuperuserModuleEntry entry )
	{
		var index = _entries.IndexOf( entry );
		var fault = index >= 0 && _instances[index] is SBModule script ? script.Instance : null;
		var missing = NotRunning( entry.Requires );
		if ( !IsEnabled( state, entry ) ) entry.Mark( "disabled", "" );
		else if ( fault is not null && fault.Failed ) MarkFault( entry, fault );
		else if ( missing is not null ) MarkWaiting( entry, missing );
		else entry.Mark( "stopped", "" );
	}

	// A missing addon pauses a module just like an absent dependency at boot. A VM
	// fault or failed start is deliberately not on this retry path.
	void WaitForAddon( SuperuserModuleEntry entry, string reason )
	{
		entry.Mark( "skipped", reason );
		_waitingAddons ??= new HashSet<string>();
		_waitingAddons.Add( entry.Id );
	}

	// Some providers register after host initialization. Retry skipped consumers only when
	// their providers are running again. A failed start is never automatically retried.
	void ResumeAddons( SuperuserHostState state, SuperuserHost host )
	{
		_nextAddons = RealTime.Now + 1f;
		List<string> changed = null;
		foreach ( var entry in _entries )
		{
			if ( !_waitingAddons.Contains( entry.Id ) || !IsEnabled( state, entry ) ) continue;
			if ( NotRunning( entry.Requires ) is not null ) continue;
			Start( state, entry );
			if ( _waitingAddons.Contains( entry.Id ) ) continue;
			changed ??= new List<string>();
			changed.Add( entry.Id );
		}
		if ( changed is null ) return;
		state.RejoinChanged( changed );
		Refresh( state, host );
	}

	// Suspend only replaced programs. Keep the old VMs (including timers, buffers and client leases)
	// until the manifest is durable. Nothing can tick or join during this synchronous switch.
	public void Switch( SuperuserHostState state, SuperuserHost host, List<string> changed, System.Action commit, SuperuserModuleSwitches switches = null )
	{
		if ( !_initialized || Registering != "" ) throw new Exception( "Module startup is in progress." );
		switches ??= SuperuserModulesFormat.Read( SuperuserModulesFormat.Write( state.Data.Modules ) );
		foreach ( var key in changed )
			if ( !switches.IsKnown( key ) && Scripts.Projects.ContainsKey( key ) )
				switches.Set( key, switches.EnableNewModules && Scripts.Projects[key].Program.Enabled );
		var saved = new List<SuperuserModuleEntry>( _entries );
		var modules = new List<SuperuserModule>( _instances );
		var faults = new List<float>( _faultedAt );
		var waiting = _waitingAddons is null ? null : new HashSet<string>( _waitingAddons );
		var active = new List<SBInstance>( Scripts.Active );
		var started = new List<SBModule>();
		var problems = state.Menu.ModuleProblems();
		var completed = false;
		Scripts.Begin( state, changed );
		try
		{
			Suspend( state, changed );
			Stage( state, changed, switches, started );
			Scripts.Prepared();
			commit();
			completed = true;
		}
		finally
		{
			try
			{
				if ( !completed )
				{
					for ( int i = started.Count - 1; i >= 0; i-- )
					{
						Undo( state, started[i].Id() );
						started[i].Stop();
					}
					_entries = saved;
					_instances = modules;
					_faultedAt = faults;
					_waitingAddons = waiting;
					Resume( state, changed );
					foreach ( var problem in problems ) if ( changed.Contains( problem.Owner ) ) state.Menu.Problem( problem );
				}
			}
			finally
			{
				if ( !completed ) { Scripts.Active = active; Scripts.Revert(); }
				Registering = "";
			}
		}
		Finish( state, host, changed, modules, started );
	}

	void Suspend( SuperuserHostState state, List<string> changed )
	{
		_timings = null;
		for ( int i = _entries.Count - 1; i >= 0; i-- )
		{
			var entry = _entries[i];
			if ( !changed.Contains( entry.Id ) ) continue;
			_waitingAddons?.Remove( entry.Id );
			if ( entry.IsRunning )
			{
				Scripts.Active.Remove( ((SBModule)_instances[i]).Instance );
				Undo( state, entry.Id );
			}
			_entries.RemoveAt( i );
			_instances.RemoveAt( i );
			_faultedAt.RemoveAt( i );
		}
	}

	void Stage( SuperuserHostState state, List<string> changed, SuperuserModuleSwitches switches, List<SBModule> started )
	{
		foreach ( var key in changed ) if ( Scripts.Projects.ContainsKey( key ) ) Create( state, key );
		foreach ( var entry in SuperuserModulePlan.Order( _entries, switches ) )
		{
			if ( entry.External || !changed.Contains( entry.Id ) ) continue;
			var script = _instances[Index( entry.Id )] as SBModule;
			if ( script is null ) throw new Exception( entry.Id + ": could not create the module." );
			started.Add( script );
			Start( state, entry );
			if ( !entry.IsRunning ) throw new Exception( entry.Id + ": " + entry.Reason );
		}
		foreach ( var entry in _entries )
			if ( changed.Contains( entry.Id ) && switches.IsEnabled( entry.Id ) && !entry.IsRunning ) throw new Exception( entry.Id + ": " + entry.Reason );
	}

	void Resume( SuperuserHostState state, List<string> changed )
	{
		try
		{
			for ( int i = 0; i < _entries.Count; i++ )
			{
				var entry = _entries[i];
				if ( !entry.IsRunning || !changed.Contains( entry.Id ) ) continue;
				var script = (SBModule)_instances[i];
				if ( script.Instance.Failed ) continue; // Its stop handler failed: it is marked like any other fault
				Registering = entry.Id;
				script.Resume();
			}
		}
		finally { Scripts.Startup = null; }
	}

	void Finish( SuperuserHostState state, SuperuserHost host, List<string> changed, List<SuperuserModule> previous, List<SBModule> started )
	{
		// Beyond this point the new catalog is durable. Never roll back just the in-memory half.
		Scripts.Accept( state );
		// A quarantined consumer is not part of the candidate set. Retry it independently
		// after its provider recovers, so a missing game addon cannot veto that repair.
		Reconnect( changed );
		foreach ( var old in previous )
		{
			if ( old is not SBModule module || module.Instance is null || !changed.Contains( module.Id() ) ) continue;
			try { host.Adapter?.ScriptStop( module.Id() ); module.Stop(); }
			catch ( Exception e ) { Log.Warning( "sBreen cleanup: " + e.Message ); }
		}
		foreach ( var script in started )
		{
			try { script.Connect(); }
			catch ( Exception e ) { Log.Warning( "sBreen connection: " + e.Message ); }
			script.Instance.Activated();
		}
		try
		{
			Introduce( state, host );
			state.RejoinChanged( changed );
			Refresh( state, host );
		}
		catch ( Exception e ) { Log.Warning( "sBreen catalog delivery: " + e.Message ); }
	}

	void Reconnect( List<string> changed )
	{
		var recovered = new List<string>( changed );
		for ( int i = 0; i < recovered.Count; i++ )
			foreach ( var entry in _entries )
			{
				if ( entry.State != "skipped" || !entry.Requires.Contains( recovered[i] ) || recovered.Contains( entry.Id ) ) continue;
				_waitingAddons ??= new HashSet<string>();
				_waitingAddons.Add( entry.Id );
				recovered.Add( entry.Id );
			}
	}

	void Create( SuperuserHostState state, string name )
	{
		// The one that was there first keeps the ID: an install can't take over an approved addon's settings and files
		if ( Entry( name ) is not null && Entry( name ).External )
		{
			if ( IsEnabled( state, Entry( name ) ) ) throw new Exception( $"The Steam Workshop addon {Label( Entry( name ) )} already uses the ID '{name}'. Turn it off first." );
			Remove( state, Index( name ) );
			Addons.Again();
		}
		SuperuserModule module = null;
		SuperuserModuleEntry entry;
		try
		{
			module = new SBModule( state, Scripts.Projects[name] );
			entry = new SuperuserModuleEntry( name, module.Id(), module.Title(), module.Version(), module.Author(), module.ApiVersion(), module.Requires() );
		}
		catch ( Exception e )
		{
			entry = new SuperuserModuleEntry( name, name, name, "", "", 0, "" );
			entry.Mark( "skipped", "It couldn't be created: " + e.Message );
			module = null;
		}

		_entries.Add( entry );
		_instances.Add( module );
		_faultedAt.Add( -100f );
	}

	// Both the server and the module must allow activation on first installation.
	void Introduce( SuperuserHostState state, SuperuserHost host )
	{
		var switches = state.Data.Modules;
		for ( var i = 0; i < _entries.Count; i++ )
		{
			var entry = _entries[i];
			if ( entry.External || entry.State == "skipped" || !SuperuserKey.IsValid( entry.Id ) || switches.IsKnown( entry.Id ) ) continue;
			try
			{
				switches.Set( entry.Id, switches.EnableNewModules && ((SuperuserHostModule)_instances[i]).EnabledByDefault() );
			}
			catch ( Exception e )
			{
				entry.Mark( "skipped", e.Message );
				continue;
			}

			state.Data.MarkModules();
			var now = switches.IsEnabled( entry.Id ) ? "it is on" : "turn it on with /module " + entry.Id + " on";
			state.InformStaff( host, $"Module installed: {Label( entry )}; {now}." );
		}
	}

	void Start( SuperuserHostState state, SuperuserModuleEntry entry )
	{
		var missing = NotRunning( entry.Requires );
		if ( missing is not null )
		{
			entry.Mark( "skipped", $"It requires '{missing}', which didn't start." );
			if ( _waitingAddons is not null && _waitingAddons.Contains( missing ) ) _waitingAddons.Add( entry.Id );
			else _waitingAddons?.Remove( entry.Id );
			return;
		}
		var module = _instances[Index( entry.Id )];
		_waitingAddons?.Remove( entry.Id );
		try
		{
			// A broken external provider must not abort the rest of the startup plan.
			if ( module is SBModule script && Scripts.Projects[entry.Id].Program is not null )
			{
				var problem = script.ActivationProblem();
				if ( problem != "" )
				{
					WaitForAddon( entry, problem );
					return;
				}
			}
			Registering = entry.Id;
			module.Start();
			entry.Mark( "running", "" );
		}
		catch ( Exception e )
		{
			if ( Registering == "" )
			{
				entry.Mark( "failed", "Addon check failed: " + e.Message );
				return;
			}
			Undo( state, entry.Id );
			try
			{
				module.Stop();
			}
			catch ( Exception )
			{
			}

			entry.Mark( "failed", "Its start threw: " + e.Message );
		}

		Registering = "";
	}

	/// <summary>Stops every running module (a restart, or the host's state giving way to another).</summary>
	public void StopAll( SuperuserHostState state )
	{
		_waitingAddons?.Clear();
		_timings = null;
		for ( var i = _entries.Count - 1; i >= 0; i-- ) Stop( state, i );
	}

	void Stop( SuperuserHostState state, int index )
	{
		var entry = _entries[index];
		if ( !entry.IsRunning ) return;
		var outer = Ending[0];
		var ended = false;
		Ending[0] = state;
		try
		{
			var host = SuperuserHost.Find( Game.ActiveScene );
			if ( host is not null && host.Adapter is not null ) host.Adapter.ScriptStop( entry.Id );
			_instances[index].Stop();
			ended = true;
		}
		catch ( Exception e )
		{
			ended = true;
			Log.Warning( $"Superuser: the module {entry.Id} threw while stopping: {e.Message}" );
		}
		finally
		{
			Ending[0] = outer;
			if ( !ended ) _halted.Add( entry );
		}
		Undo( state, entry.Id );
		entry.Mark( "stopped", "" );
	}

	void Undo( SuperuserHostState state, string id )
	{
		Addons.Forget( id );
		state.Dispatcher.Unregister( id );
		state.UnregisterPermissions( id );
		state.Settings.Registry.Unregister( id );
		state.Settings.Changed();
		state.Menu.UnregisterLists( id );
		state.StaffKeysChanged();
	}

	/// <summary>Stage first; the journal is the commit point for a switch-only change.</summary>
	public SuperuserCommandResult Toggle( SuperuserHostState state, SuperuserHost host, string actor, string id, bool enabled )
	{
		var index = Index( id );
		if ( index >= 0 && _entries[index].External ) return ToggleAddon( state, host, actor, _entries[index], enabled );
		if ( index < 0 ) return SuperuserCommandResult.Refused( "notfound", $"There is no module '{id}'. Type /modules for the list." );
		if ( state.Data.Modules.IsEnabled( id ) == enabled ) return SuperuserCommandResult.Refused( "nochange", $"{Label( _entries[index] )} is already {(enabled ? "on" : "off")}." );
		if ( enabled && _instances[index] is SBModule script )
		{
			var problem = script.ActivationProblem();
			if ( problem != "" ) return SuperuserCommandResult.Refused( "unsupported", problem );
		}
		if ( !enabled )
		{
			var plan = Scripts.Plan( state );
			var reason = SBReleasePlan.Needs( plan.Installed, id, plan.Disabled );
			if ( reason != "" ) return SuperuserCommandResult.Refused( "unsupported", reason );
		}
		try
		{
			var switches = SuperuserModulesFormat.Read( SuperuserModulesFormat.Write( state.Data.Modules ) );
			switches.Set( id, enabled );
			System.Action commit = () =>
			{
				var refused = state.Commit( SuperuserJournalChange.Module( id, enabled ) );
				if ( refused is not null ) throw new Exception( refused.Message );
			};
			Switch( state, host, new List<string> { id }, commit, switches );
		}
		catch ( Exception e ) { return SuperuserCommandResult.Refused( "unsupported", e.Message ); }
		return SuperuserCommandResult.Success( $"Turned {Label( _entries[Index( id )] )} {(enabled ? "on" : "off")}." );
	}

	public SuperuserCommandResult List()
	{
		if ( _entries.Count == 0 ) return SuperuserCommandResult.Success( "No modules are installed." );
		var lines = new List<string>();
		foreach ( var entry in _entries )
			lines.Add( $"{Label( entry )} {entry.Version} by {(entry.Author == "" ? "unknown" : entry.Author)}{(entry.External ? ", Steam Workshop addon from " + SuperuserAddonRules.PackageWords( entry.Package ) : "")}: {entry.State}{(entry.Reason == "" ? "" : " (" + entry.Reason + ")")}" );
		return SuperuserCommandResult.Success( string.Join( "\n", lines ) );
	}

	/// <summary>Runs a module's command; its replies are the answer, its refusal the outcome, its undo lines the Undo.</summary>
	public SuperuserCommandResult Command( SuperuserHostState state, Connection caller, SuperuserDispatch dispatch )
	{
		var index = Index( dispatch.Owner );
		if ( index < 0 || !_entries[index].IsRunning ) return SuperuserCommandResult.Refused( "unsupported", $"The module behind /{dispatch.Command.Name} isn't running." );
		if ( IsPaused( index ) ) return SuperuserCommandResult.Refused( "cancelled", Busy );
		var invocation = new SuperuserInvocation( caller, dispatch.Arguments, dispatch.Targets );
		// A command can run another one: the outer one goes on with its own arguments, replies and caller
		var outer = state.Invocation;
		var acting = Acting;
		var actingCaller = ActingCaller;
		state.BeginInvocation( invocation );
		Acting = _entries[index].External ? dispatch.Owner : "";
		ActingCaller = caller;
		var depth = _open.Count;
		var started = Begin( index, "OnCommand" );
		try
		{
			_instances[index].OnCommand( dispatch.Command.Name, caller );
			End( index, started, "OnCommand" );
		}
		catch ( Exception )
		{
			End( index, started, "OnCommand" );
			throw;
		}
		finally
		{
			if ( _open.Count > depth )
			{
				_fallen.Add( depth );
				_fallenAt.Add( RealTime.NowDouble );
			}
			Acting = acting;
			ActingCaller = actingCaller;
			state.BeginInvocation( outer );
		}

		var replies = invocation.Replies();
		if ( invocation.Refusal != "" ) return SuperuserCommandResult.Refused( invocation.Refusal, replies );
		// An addon's undo line could be any command: staff would run it with their own rights
		var answer = SuperuserCommandResult.Undoable( replies == "" ? "Done." : replies, _entries[index].External ? "" : invocation.UndoLines() );
		answer.Listing = invocation.Listing;
		return answer;
	}

	// ---- Events (on the host). Each module's call is guarded; a cancel counts even when the module throws after it.

	public void Damaging( SuperuserHostState state, Component.IDamageable.DamageEvent e )
	{
		// One event can start another (damage that hurts the attacker back): the outer one keeps its own answer
		var outer = state.Cancelled;
		var why = state.CancelReason;
		SuperuserDamageEvent damage = null;
		for ( var i = 0; i < _entries.Count && !e.Cancelled; i++ )
		{
			if ( !_entries[i].IsRunning ) continue;
			if ( IsPaused( i, true ) )
			{
				e.Cancelled = _entries[i].Protecting( "OnDamage" );
				continue;
			}
			state.BeginEvent();
			var depth = _open.Count;
			var started = Begin( i, "OnDamage" );
			try
			{
				_instances[i].OnDamage( e.Victim, e.Instigator );
				if ( _entries[i].External && !state.Cancelled )
				{
					damage ??= new SuperuserDamageEvent( e );
					_instances[i].OnDamageEvent( damage );
				}
				End( i, started, "OnDamage" );
			}
			catch ( Exception ex )
			{
				Fault( i, "OnDamage", ex, started );
			}
			finally
			{
				if ( _open.Count > depth )
				{
					// Cut off, nobody after it is asked: refused, like while its events pause
					e.Cancelled = true;
					_fallen.Add( depth );
					_fallenAt.Add( RealTime.NowDouble );
				}
			}
			if ( state.Cancelled ) e.Cancelled = true;
		}
		state.ResumeEvent( outer, why );
	}

	/// <summary>
	/// An event of the game that a module may cancel; true when one did. An addon that s&amp;box cuts off here ends the
	/// caller too: refuse first, then ask. <paramref name="addons"/>: only external addons are asked.
	/// </summary>
	public bool SandboxEvent( SuperuserHostState state, string name, Connection player, GameObject subject, string tool, string asset, string point, bool addons = false )
	{
		var outer = state.Cancelled;
		var why = state.CancelReason;
		var cancelled = false;
		SuperuserPlayerEvent action = null;
		for ( var i = 0; i < _entries.Count && !cancelled; i++ )
		{
			if ( !_entries[i].IsRunning || addons && !_entries[i].External ) continue;
			if ( IsPaused( i, true ) )
			{
				cancelled = _entries[i].Protecting( name );
				continue;
			}
			state.BeginEvent();
			var depth = _open.Count;
			var started = Begin( i, name );
			try
			{
				if ( _instances[i] is SuperuserHostModule own ) own.PlayerEvent( name, player, subject, tool, asset, point );
				else
				{
					action ??= new SuperuserPlayerEvent( name, player, subject, tool, asset );
					_instances[i].OnPlayerEvent( action );
					if ( !state.Cancelled && name == "prop_spawn" ) _instances[i].OnSpawn( player );
					else if ( !state.Cancelled && name == "tool" ) _instances[i].OnTool( player, subject );
				}
				End( i, started, name );
			}
			catch ( Exception ex )
			{
				Fault( i, name, ex, started );
			}
			finally
			{
				if ( _open.Count > depth )
				{
					_fallen.Add( depth );
					_fallenAt.Add( RealTime.NowDouble );
				}
			}

			cancelled = state.Cancelled;
		}

		state.ResumeEvent( outer, why );
		return cancelled;
	}

	/// <summary>
	/// A physgun grab (<c>carry</c> false) or a hand pickup; true when vanish refuses it (a vanished grabber, or a
	/// vanished player grabbed by someone who can't see them) or a module cancelled it. Refuse first, then ask, as for
	/// <see cref="SandboxEvent"/>.
	/// </summary>
	public bool Grabbing( SuperuserHostState state, SuperuserGameAdapter adapter, Connection player, GameObject target, bool carry )
	{
		if ( state.Vanish.RefusesGrab( adapter, player, target ) ) return true;
		var outer = state.Cancelled;
		var why = state.CancelReason;
		var cancelled = false;
		for ( var i = 0; i < _entries.Count && !cancelled; i++ )
		{
			if ( !_entries[i].IsRunning ) continue;
			if ( IsPaused( i, true ) )
			{
				cancelled = _entries[i].Protecting( carry ? "OnCarry" : "OnPhysgunGrab" );
				continue;
			}
			state.BeginEvent();
			var depth = _open.Count;
			var started = Begin( i, carry ? "OnCarry" : "OnPhysgunGrab" );
			try
			{
				if ( carry ) _instances[i].OnCarry( player, target );
				else _instances[i].OnPhysgunGrab( player, target );
				End( i, started, carry ? "OnCarry" : "OnPhysgunGrab" );
			}
			catch ( Exception ex )
			{
				Fault( i, carry ? "OnCarry" : "OnPhysgunGrab", ex, started );
			}
			finally
			{
				if ( _open.Count > depth )
				{
					_fallen.Add( depth );
					_fallenAt.Add( RealTime.NowDouble );
				}
			}

			cancelled = state.Cancelled;
		}

		state.ResumeEvent( outer, why );
		return cancelled;
	}

	/// <summary>A player's request arrived (before the rate limit): every running module hears it; one that throws is logged and changes nothing.</summary>
	public void Requested( Connection player )
	{
		if ( AnyAddon() ) Addons.Requested( player );
		for ( var i = 0; i < _entries.Count; i++ )
		{
			if ( !_entries[i].IsRunning || _entries[i].External ) continue;
			var started = Begin( i );
			try
			{
				_instances[i].OnRequest( player );
				End( i, started, "OnRequest" );
			}
			catch ( Exception ex )
			{
				Fault( i, "OnRequest", ex, started );
			}
		}
	}

	public void Moved( Connection player )
	{
		for ( var i = 0; i < _entries.Count; i++ )
		{
			if ( !_entries[i].IsRunning ) continue;
			if ( _entries[i].External )
			{
				if ( !IsPaused( i ) ) Addons.Later( _entries[i].Id, "OnMoved", player, module => module.OnMoved( player ) );
				continue;
			}
			var started = Begin( i );
			try
			{
				_instances[i].OnMoved( player );
				End( i, started, "OnMoved" );
			}
			catch ( Exception ex )
			{
				Fault( i, "OnMoved", ex, started );
			}
		}
	}

	public void Join( SuperuserHostState state, Connection player ) => JoinSelected( state, player, null );

	public void JoinSelected( SuperuserHostState state, Connection player, List<string> selected )
	{
		for ( var i = 0; i < _entries.Count; i++ )
		{
			if ( !_entries[i].IsRunning || selected is not null && !selected.Contains( _entries[i].Id ) ) continue;
			if ( _entries[i].External )
			{
				var again = state.Rejoining;
				Addons.Later( _entries[i].Id, "OnJoin", player, module => state.DuringRejoin( again, () => module.OnJoin( player ) ) );
				continue;
			}
			var started = Begin( i );
			try
			{
				_instances[i].OnJoin( player );
				End( i, started, "OnJoin" );
			}
			catch ( Exception ex )
			{
				Fault( i, "OnJoin", ex, started );
			}
		}
	}

	public void Leave( SuperuserHostState state, Connection player )
	{
		// Several can leave in one frame: an addon that s&box cut off a moment ago is counted before it is called again
		Settle();
		for ( var i = 0; i < _entries.Count; i++ )
		{
			if ( !_entries[i].IsRunning ) continue;
			// Never later: s&box forgets their Steam ID right after this, and the addon needs it to clean up
			if ( _entries[i].External && Addons.Waiting( _entries[i].Id ) is SuperuserAddonQueue waiting && waiting.Forget( player ) ) continue;
			var depth = _open.Count;
			var started = Begin( i, "OnLeave" );
			try
			{
				_instances[i].OnLeave( player );
				End( i, started, "OnLeave" );
			}
			catch ( Exception ex )
			{
				Fault( i, "OnLeave", ex, started );
			}
			finally
			{
				if ( _open.Count > depth )
				{
					_fallen.Add( depth );
					_fallenAt.Add( RealTime.NowDouble );
				}
			}
		}
	}

	/// <summary>Tells a running module one of its settings changed.</summary>
	public void SettingChanged( string id, string key )
	{
		var index = Index( id );
		if ( index < 0 || !_entries[index].IsRunning ) return;
		if ( _entries[index].External )
		{
			Addons.Later( id, "OnSettingChanged", null, module => module.OnSettingChanged( key ) );
			return;
		}
		var started = Begin( index );
		try
		{
			_instances[index].OnSettingChanged( key );
			End( index, started, "OnSettingChanged" );
		}
		catch ( Exception ex )
		{
			Fault( index, "OnSettingChanged", ex, started );
		}
	}

	// ---- External addons: SuperuserAddons finds them; they live in the same list as every other module

	/// <summary>Whether an owner has it on: an sBreen module's switch, or an external addon's approval for this package and these permissions.</summary>
	public bool IsEnabled( SuperuserHostState state, SuperuserModuleEntry entry )
	{
		return entry.External ? Addons.Approvals( state ).Allows( entry.Id, entry.Package, entry.Declared ) : state.Data.Modules.IsEnabled( entry.Id );
	}

	/// <summary>Adds a found addon to the list, stopped. An ID someone else has was already refused.</summary>
	public void AddAddon( SuperuserModuleEntry entry, SuperuserModule instance )
	{
		_timings = null;
		_entries.Add( entry );
		_instances.Add( instance );
		_faultedAt.Add( -100f );
		if ( instance is not null ) instance.Attach( entry.Id );
	}

	/// <summary>Whether an external addon's class is in the list already, running or not.</summary>
	public bool IsListed( string type )
	{
		foreach ( var entry in _entries ) if ( entry.External && entry.TypeName == type ) return true;
		return false;
	}

	/// <summary>Starts the approved addons that aren't running, dependencies first, and wakes the sBreen modules waiting for them.</summary>
	public void StartAddons( SuperuserHostState state, SuperuserHost host )
	{
		for ( int round = 0; round < _entries.Count; round++ )
		{
			var progress = false;
			for ( int i = 0; i < _entries.Count; i++ )
			{
				var entry = _entries[i];
				if ( !entry.External || entry.IsRunning || entry.State == "skipped" && entry.Id == "" || entry.State == "failed" || !IsEnabled( state, entry ) ) continue;
				if ( NotRunning( entry.Requires ) is string missing )
				{
					entry.Mark( "skipped", $"It requires '{missing}', which isn't running." );
					continue;
				}
				Start( state, entry );
				Addons.Say( state, entry, entry.IsRunning ? "start" : "fail", entry.Reason );
				if ( !entry.IsRunning ) continue;
				_started.Add( entry.Id );
				progress = true;
			}
			if ( !progress ) break;
		}
		if ( _started.Count > 0 )
		{
			var started = _started;
			_started = new List<string>();
			Reconnect( started );
			state.RejoinChanged( started );
		}
		SBWiring.Refresh( state );
		Refresh( state, host );
	}

	/// <summary>Stops an addon. <paramref name="mark"/> and the reason are what the list then says about it.</summary>
	public void StopAddon( SuperuserHostState state, SuperuserHost host, string id, string mark, string reason )
	{
		var index = Index( id );
		if ( index < 0 || !_entries[index].External ) return;
		var ran = _entries[index].IsRunning;
		Stop( state, index );
		_entries[index].Mark( mark, reason );
		if ( ran ) Addons.Say( state, _entries[index], mark == "failed" ? "fail" : "stop", reason );
		StopDependents( state );
		SBWiring.Refresh( state );
		if ( host is not null ) Refresh( state, host );
	}

	/// <summary>Stops and drops every external addon (a script reload, a map change, another host's data). When s&amp;box cuts one's Stop off, the next frame goes on with the others.</summary>
	public void DropAddons( SuperuserHostState state, string reason )
	{
		for ( int i = _entries.Count - 1; i >= 0; i-- )
		{
			if ( !_entries[i].External ) continue;
			var entry = _entries[i];
			var ran = entry.IsRunning;
			Stop( state, i );
			if ( ran ) Addons.Say( state, entry, "stop", reason );
			Remove( state, i );
		}
		SBWiring.Refresh( state );
		Addons.Again();
	}

	void Remove( SuperuserHostState state, int index )
	{
		Stop( state, index );
		_timings = null;
		_entries.RemoveAt( index );
		_instances.RemoveAt( index );
		_faultedAt.RemoveAt( index );
	}

	SuperuserCommandResult ToggleAddon( SuperuserHostState state, SuperuserHost host, string actor, SuperuserModuleEntry entry, bool enabled )
	{
		var on = IsEnabled( state, entry );
		if ( on == enabled ) return SuperuserCommandResult.Refused( "nochange", $"{Label( entry )} is already {(enabled ? "on" : "off")}." );
		if ( enabled && actor != SuperuserRankResolver.Console && state.Resolver.RankGroup( actor ) != SuperuserGroup.OwnerId )
			return SuperuserCommandResult.Refused( "denied", "Only an owner can turn on a Steam Workshop addon: it is full code that isn't sandboxed." );
		var problem = Addons.Decide( state, entry, enabled );
		if ( problem is not null ) return SuperuserCommandResult.Refused( "failed", problem );
		entry.Notice = "";
		if ( !enabled )
		{
			StopAddon( state, host, entry.Id, "disabled", "" );
			return SuperuserCommandResult.Success( $"Turned {Label( entry )} off. Superuser no longer works with it; its own code can still run while the Workshop addon is mounted." );
		}
		entry.Mark( "stopped", "" );
		entry.Renew();
		StartAddons( state, host );
		// The menu showed them before; whoever typed the command reads them now
		var powers = SuperuserAddonRules.Powers( entry.Id, entry.Declared );
		return entry.IsRunning ? SuperuserCommandResult.Success( $"Turned {Label( entry )} on." + (powers.Count == 0 ? "" : "\n" + string.Join( "\n", powers )) )
			: SuperuserCommandResult.Refused( "failed", $"{Label( entry )} is on, but didn't start: {entry.Reason}" );
	}

	/// <summary>Whether any external addon runs: nothing is collected for them otherwise.</summary>
	public bool AnyAddon()
	{
		foreach ( var entry in _entries ) if ( entry.External && entry.IsRunning ) return true;
		return false;
	}

	public SuperuserModuleEntry Entry( string id )
	{
		var index = Index( id );
		return index < 0 ? null : _entries[index];
	}

	/// <summary>What a request or command reads while an addon's events pause.</summary>
	public const string Busy = "The addon is busy. Try again in a moment.";

	/// <summary>Whether an addon's calls pause, other than those it can stop something in (<see cref="SuperuserAddonHealth"/>).</summary>
	public bool IsBusy( string id )
	{
		var index = Index( id );
		return index >= 0 && IsPaused( index );
	}

	bool IsPaused( int index, bool protections = false )
	{
		// Also before an sBreen module: settled later, inside its command or event, this would end that one too
		Settle();
		return _entries[index].External && _entries[index].Health.Paused( protections, RealTime.NowDouble );
	}

	/// <summary>Tells the addons what waits for them, unless their events pause.</summary>
	public void CatchUp()
	{
		for ( int i = 0; i < _entries.Count; i++ )
		{
			if ( !_entries[i].External || !_entries[i].IsRunning ) continue;
			var waiting = Addons.Waiting( _entries[i].Id );
			while ( waiting is not null && waiting.Count > 0 && !IsPaused( i ) )
			{
				var hook = waiting.Hook;
				Guarded( i, hook, waiting.Take() );
			}
		}
	}

	void Guarded( int index, string where, System.Action<SuperuserModule> call )
	{
		var depth = _open.Count;
		var started = Begin( index, where );
		try
		{
			call( _instances[index] );
			End( index, started, where );
		}
		catch ( Exception e ) { Fault( index, where, e, started ); }
		finally
		{
			if ( _open.Count > depth )
			{
				_fallen.Add( depth );
				_fallenAt.Add( RealTime.NowDouble );
			}
		}
	}

	/// <summary>
	/// Every running external addon but <paramref name="except"/> hears this with the next <see cref="CatchUp"/>. One
	/// whose events pause hears it once they go on, or never when it isn't to be kept.
	/// </summary>
	public void Addon( string where, System.Action<SuperuserModule> call, string except = "", bool keep = true )
	{
		for ( int i = 0; i < _entries.Count; i++ )
			if ( _entries[i].External && _entries[i].IsRunning && _entries[i].Id != except && (keep || !IsPaused( i )) ) Addons.Later( _entries[i].Id, where, null, call );
	}

	/// <summary>The addon that cancelled the last event, as the audit log names it.</summary>
	public string CancelledBy { get; private set; } = "";

	/// <summary>What that addon tells the player; "" when it gave no reason.</summary>
	public string CancelledWhy { get; private set; } = "";

	/// <summary>
	/// Asks every running external addon at once about something it may cancel: the first one that does ends it. True when
	/// one did. An addon that s&amp;box cuts off here ends the caller too.
	/// </summary>
	public bool AddonMayCancel( SuperuserHostState state, string where, System.Action<SuperuserModule> call )
	{
		// One event can start another (a chat rule that gags): the outer one keeps its own answer
		var outer = state.Cancelled;
		var why = state.CancelReason;
		var cancelled = false;
		for ( int i = 0; i < _entries.Count; i++ )
		{
			if ( !_entries[i].External || !_entries[i].IsRunning ) continue;
			state.BeginEvent();
			if ( !IsPaused( i, SuperuserAddonSource.IsProtection( where ) ) ) Guarded( i, where, call );
			// Not about commands: a slow addon must not lock staff out
			else if ( where != "OnCommandRunning" && _entries[i].Protecting( where ) ) state.Cancel( Busy );
			if ( !state.Cancelled ) continue;
			CancelledBy = SuperuserAddonRules.Label( _entries[i].Title, _entries[i].Id, _entries[i].Package );
			CancelledWhy = state.CancelReason;
			cancelled = true;
			break;
		}
		state.ResumeEvent( outer, why );
		return cancelled;
	}

	/// <summary>Every frame. No closure: this is the one call that happens whether or not anything did.</summary>
	public void TickAddons()
	{
		// After one that was cut off, the next frame goes on with the others
		for ( int i = _nextTick; i < _entries.Count; i++ )
		{
			_nextTick = i + 1;
			if ( !_entries[i].External || !_entries[i].IsRunning ) continue;
			Settle();
			var depth = _open.Count;
			var started = Begin( i, "OnTick" );
			try
			{
				_instances[i].OnTick();
				End( i, started, "OnTick" );
			}
			catch ( Exception e ) { Fault( i, "OnTick", e, started ); }
			finally
			{
				if ( _open.Count > depth )
				{
					_fallen.Add( depth );
					_fallenAt.Add( RealTime.NowDouble );
				}
			}
		}
		_nextTick = 0;
	}

	/// <summary>A player's request for one addon, already checked. Null when the addon failed.</summary>
	public string Ask( string id, string route, Connection caller, string body )
	{
		var index = Index( id );
		if ( index < 0 || !_entries[index].IsRunning ) return null;
		var depth = _open.Count;
		var started = Begin( index, "OnAsk" );
		try
		{
			var answer = _instances[index].OnAsk( route, caller, body );
			End( index, started, "OnAsk" );
			return answer ?? "";
		}
		catch ( Exception e )
		{
			Fault( index, "OnAsk", e, started );
			return null;
		}
		finally
		{
			if ( _open.Count > depth )
			{
				_fallen.Add( depth );
				_fallenAt.Add( RealTime.NowDouble );
			}
		}
	}

	/// <summary>An sBreen module's exports.call for an external addon; null when it isn't running or failed.</summary>
	public string Function( string id, string name, string steamId, string data )
	{
		var index = Index( id );
		if ( index < 0 || !_entries[index].External || !_entries[index].IsRunning || IsPaused( index ) ) return null;
		var depth = _open.Count;
		var started = Begin( index, "OnFunction" );
		try
		{
			var answer = _instances[index].OnFunction( name, steamId, data );
			End( index, started, "OnFunction" );
			return answer;
		}
		catch ( Exception e )
		{
			Fault( index, "OnFunction", e, started );
			return null;
		}
		finally
		{
			if ( _open.Count > depth )
			{
				_fallen.Add( depth );
				_fallenAt.Add( RealTime.NowDouble );
			}
		}
	}

	/// <summary>Whether a module with this id is installed (running or not).</summary>
	public bool Has( string id ) => id is not null && Index( id ) >= 0;

	/// <summary>Whether any module is running (nothing to ask otherwise).</summary>
	public bool AnyRunning()
	{
		foreach ( var entry in _entries )
			if ( entry.IsRunning ) return true;
		return false;
	}

	/// <summary>Every module found, in the order they were found (a copy).</summary>
	public List<SuperuserModuleEntry> Entries() => _entries.ToList();

	/// <summary>A module's own description ("" when it gives none or throws).</summary>
	public string Describe( string id )
	{
		var index = Index( id );
		if ( index < 0 || _instances[index] is null ) return "";
		try
		{
			var text = _instances[index].Description() ?? "";
			return text.Length > SuperuserModuleEntry.MaximumTextLength ? text.Substring( 0, SuperuserModuleEntry.MaximumTextLength ) : text;
		}
		catch ( Exception )
		{
			return "";
		}
	}

	// Script types do not expose their owning package. Never infer a Workshop id from a class name, or take an addon's word for it.
	public string PackageIdent( string id )
	{
		var index = Index( id );
		if ( index >= 0 && _entries[index].External ) return _entries[index].Package;
		if ( index < 0 || _instances[index] is not SuperuserHostModule module ) return "";
		try
		{
			var ident = (module.PackageIdent() ?? "").Trim();
			return ident.Length <= SuperuserModuleEntry.MaximumTextLength ? ident : "";
		}
		catch ( Exception )
		{
			return "";
		}
	}

	/// <summary>Why a module isn't running, as its errors list (empty when it runs).</summary>
	public List<string> Errors( string id )
	{
		var errors = new List<string>();
		var index = Index( id );
		if ( index >= 0 && !_entries[index].IsRunning && _entries[index].Reason != "" ) errors.Add( _entries[index].Reason );
		return errors;
	}

	/// <summary>Asks a running module for a page of one of its menu lists; null when it isn't running, gave none or threw.</summary>
	public string MenuPage( string id, Connection caller, string list, string key, string search, int page )
	{
		var index = Index( id );
		if ( index < 0 || !_entries[index].IsRunning || _instances[index] is not SuperuserHostModule module ) return null;
		// Don't charge the profiler's own snapshot to the module serving it.
		var started = list == SuperuserModuleTimings.ListName ? -1.0 : Begin( index );
		try
		{
			var answer = module.MenuPage( caller, list, key, search, page );
			End( index, started, "MenuPage" );
			return answer;
		}
		catch ( Exception e )
		{
			Fault( index, "MenuPage", e, started );
			return null;
		}
	}

	/// <summary>Each running module owns just its badge. A failed provider contributes neither text nor state.</summary>
	public Dictionary<string, SuperuserProfileBadge> PlayerProfile( Connection caller, string steamId, bool online, List<string> ranks )
	{
		var badges = new Dictionary<string, SuperuserProfileBadge>();
		if ( caller is null ) return badges;
		for ( var i = 0; i < _entries.Count; i++ )
		{
			if ( !_entries[i].IsRunning || _instances[i] is not SuperuserHostModule module ) continue;
			var badge = new SuperuserProfileBadge( ranks );
			var started = Begin( i );
			try
			{
				var text = module.PlayerProfile( caller, steamId, online, badge );
				End( i, started, "PlayerProfile" );
				started = -1.0;
				if ( text is null ) continue;
				badge.Text = SuperuserMenuProfile.BadgeText( text );
				badges[_entries[i].Id] = badge;
			}
			catch ( Exception e )
			{
				Fault( i, "PlayerProfile", e, started );
			}
		}
		return badges;
	}

	/// <summary>Only the active CAnticheat may contribute investigation rows, never clip contents.</summary>
	public void InvestigationLogs( List<SuperuserLogLine> rows )
	{
		var index = Index( "canticheat" );
		if ( index < 0 || !_entries[index].IsRunning || _instances[index] is not SuperuserHostModule module ) return;
		var started = Begin( index );
		try
		{
			module.InvestigationLogs( rows );
			End( index, started, "InvestigationLogs" );
		}
		catch ( Exception e )
		{
			rows.Clear();
			Fault( index, "InvestigationLogs", e, started );
		}
	}

	/// <summary>Reading renews the host sampler. Never keep timings across a restart or a gap in demand.</summary>
	public JsonObject TimingReport()
	{
		var now = RealTime.NowDouble;
		if ( _timings is null || now >= _timings.Until ) _timings = new SuperuserModuleTimings( _entries, now );
		return _timings.Read( _entries, now );
	}

	// External addons are always timed: Performance lists them, and OnTick decides whether one is stopped
	double Begin( int index, string hook = "" )
	{
		var entry = _entries[index];
		if ( !entry.External && _timings is null ) return -1.0;
		var now = RealTime.NowDouble;
		if ( !entry.External ) return now;
		_open.Add( entry );
		_openHooks.Add( hook );
		_openSince.Add( now );
		_openCosts.Add( _state is null ? 0.0 : _state.Performance.ScriptMs );
		return now;
	}

	// Closes the innermost open call, when that is the one that began at `started`. A slow frame is then blamed on the
	// addon and not on the game; what other modules did inside this call is theirs
	void Close( double started, double now )
	{
		var last = _open.Count - 1;
		if ( last < 0 || _openSince[last] != started ) return;
		if ( _state is not null ) _state.Performance.ScriptMs += Math.Max( 0.0, (now - started) * 1000.0 - (_state.Performance.ScriptMs - _openCosts[last]) );
		_open.RemoveAt( last );
		_openHooks.RemoveAt( last );
		_openSince.RemoveAt( last );
		_openCosts.RemoveAt( last );
	}

	void End( int index, double started, string hook, string error = null )
	{
		if ( started < 0.0 ) return;
		var now = RealTime.NowDouble;
		Close( started, now );
		if ( _timings is not null ) _timings.Record( index, started, now );
		var entry = _entries[index];
		if ( !entry.External || !entry.IsRunning ) return;
		var spent = (now - started) * 1000.0;
		if ( _state is not null ) Addons.Spent( entry.Id, hook, spent, _state.Performance.Frame );
		if ( hook != SuperuserAddonHealth.Judged )
		{
			if ( entry.Health.Event( hook, spent, now ) && _state is not null ) Addons.Slow( _state, entry, hook, $"took {(int)spent} ms" );
			return;
		}
		var verdict = entry.Health.Tick( spent, error is not null, error, now );
		// Never here: the caller may be walking the list this would change
		if ( verdict is not null ) Addons.Condemn( entry.Id, verdict );
	}

	void Fault( int index, string where, Exception e, double started )
	{
		End( index, started, where, e.Message );
		if ( RealTime.Now - _faultedAt[index] < FaultLogSeconds ) return;
		_faultedAt[index] = RealTime.Now;
		Log.Warning( $"Superuser: the module {_entries[index].Id} threw in {where}: {e.Message}" );
	}

	string NotRunning( List<string> ids )
	{
		foreach ( var id in ids )
			if ( !IsRunning( id ) ) return id;
		return null;
	}

	bool IsRunning( string id )
	{
		var index = Index( id );
		return index >= 0 && _entries[index].IsRunning;
	}

	int Index( string id )
	{
		for ( var i = 0; i < _entries.Count; i++ )
			if ( _entries[i].Id == id ) return i;
		return -1;
	}

	string Summary()
	{
		if ( _entries.Count == 0 ) return "none";
		var parts = new List<string>();
		foreach ( var entry in _entries ) parts.Add( $"{(entry.Id == "" ? entry.TypeName : entry.Id)} {entry.State}" );
		return string.Join( ", ", parts );
	}

	public static string Label( SuperuserModuleEntry entry )
	{
		if ( entry.Id == "" ) return entry.Title;
		return entry.Title == "" || entry.Title == entry.Id ? entry.Id : $"{entry.Title} ({entry.Id})";
	}
}

/// <summary>
/// Inclusive host callback time, not frame or component update time. On live hosts RealTime.NowDouble reads
/// FastTimer.ElapsedSeconds (Stopwatch.GetTimestamp) on each access. Only network simulation steps that clock.
/// Keep the current second plus ten complete ones per module. Each call belongs to the second when it returned.
/// </summary>
public sealed class SuperuserModuleTimings
{
	public const string ListName = "performance.timings";
	const int Window = 10;
	const int Slots = Window + 1;
	double _origin;
	int[] _seconds;
	int[] _calls;
	double[] _totals;
	double[] _peaks;
	List<int> _order = new List<int>();
	double[] _averages;
	int[] _counts;
	double[] _highs;

	public double Until { get; private set; }

	public SuperuserModuleTimings( List<SuperuserModuleEntry> entries, double now )
	{
		_origin = now;
		var count = entries.Count;
		_seconds = new int[count * Slots];
		_calls = new int[count * Slots];
		_totals = new double[count * Slots];
		_peaks = new double[count * Slots];
		_averages = new double[count];
		_counts = new int[count];
		_highs = new double[count];
		// Disabled modules have zero calls. A rejected duplicate or invalid key can't own callbacks.
		var ids = new HashSet<string>();
		for ( int i = 0; i < count; i++ )
			if ( SuperuserKey.IsValid( entries[i].Id ) && ids.Add( entries[i].Id ) ) _order.Add( i );
	}

	public void Record( int index, double started, double now )
	{
		var second = (int)(now - _origin);
		var slot = index * Slots + second % Slots;
		if ( _seconds[slot] != second )
		{
			_seconds[slot] = second;
			_calls[slot] = 0;
			_totals[slot] = 0.0;
			_peaks[slot] = 0.0;
		}
		var ms = (now - started) * 1000.0;
		_calls[slot]++;
		_totals[slot] += ms;
		if ( ms > _peaks[slot] ) _peaks[slot] = ms;
	}

	public JsonObject Read( List<SuperuserModuleEntry> entries, double now )
	{
		Until = now + 8.0;
		var end = (int)(now - _origin);
		var seconds = Math.Min( end, Window );
		foreach ( var i in _order )
		{
			var calls = 0;
			var total = 0.0;
			var peak = 0.0;
			for ( int second = end - seconds; second < end; second++ )
			{
				var slot = i * Slots + second % Slots;
				if ( _seconds[slot] != second ) continue;
				calls += _calls[slot];
				total += _totals[slot];
				peak = Math.Max( peak, _peaks[slot] );
			}
			_averages[i] = calls > 0 ? total / calls : 0.0;
			_highs[i] = peak;
			_counts[i] = calls;
		}

		_order.Sort( ( a, b ) => _averages[a] == _averages[b] ? a - b : _averages[a] > _averages[b] ? -1 : 1 );
		var modules = new JsonArray();
		foreach ( var index in _order )
		{
			var row = new JsonObject();
			row["id"] = JsonValue.Create( entries[index].Id );
			row["avg"] = JsonValue.Create( _averages[index] );
			row["peak"] = JsonValue.Create( _highs[index] );
			row["calls"] = JsonValue.Create( _counts[index] );
			modules.Add( row );
		}
		var result = new JsonObject();
		result["modules"] = modules;
		result["seconds"] = JsonValue.Create( (double)seconds );
		return result;
	}
}
