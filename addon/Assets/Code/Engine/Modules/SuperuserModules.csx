/// <summary>
/// The owner-installed sBreen catalog on the host. Modules start
/// in dependency order with all-or-nothing starts, switched on and off by owners, and handed the game's events (from
/// the host and the game's adapter), which any of them may cancel. A module that throws in an event is logged and the others still run.
/// </summary>
public sealed class SuperuserModules
{
	const float FaultLogSeconds = 10f;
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

	/// <summary>Only explicit, pinned installs can run. Loaded Breen types are not a module registry.</summary>
	public void Initialize( SuperuserHostState state, SuperuserHost host )
	{
		if ( _initialized || !Scripts.Prepare() ) return;
		StopAll( state );
		_entries.Clear();
		_instances.Clear();
		_faultedAt.Clear();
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
			if ( entry.State == "skipped" || entry.State == "failed" ) state.NotifyStaff( host, $"The module {Label( entry )} isn't running: {entry.Reason}" );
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
		// Breen preserves existing instances on a live code update. Never continue dispatching
		// the old catalog if the host has switched to a different installation manifest.
		if ( _initialized && (_scripts is null || _entries.Count != _scripts.Projects.Count) ) _initialized = false;
		if ( !_initialized ) { Initialize( state, host ); return; }
		if ( _timings is not null && RealTime.NowDouble >= _timings.Until ) _timings = null;
		if ( _waitingAddons is not null && _waitingAddons.Count > 0 && RealTime.Now >= _nextAddons ) ResumeAddons( state, host );
		_scripts.Tick( state, host );
		if ( !_scripts.Changed ) return;
		_scripts.Changed = false;
		for ( int i = 0; i < _entries.Count; i++ )
		{
			var script = _instances[i] as SBModule;
			if ( script is null || script.Instance is null || !script.Instance.Failed ) continue;
			var fault = script.Instance;
			Stop( state, i );
			if ( fault.MissingAddon ) WaitForAddon( _entries[i], fault.Problem );
			else _entries[i].Mark( "failed", fault.Problem );
		}
		// Quarantine dependent scripts, too. Do not reactivate a faulted program on an unrelated edit.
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
				var reason = "Waiting for " + missing + ".";
				if ( _waitingAddons is not null && _waitingAddons.Contains( missing ) ) WaitForAddon( entry, reason );
				else entry.Mark( "skipped", reason );
				stopped = true;
			}
			if ( !stopped ) break;
		}
		Refresh( state, host );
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
			if ( !_waitingAddons.Contains( entry.Id ) || !state.Data.Modules.IsEnabled( entry.Id ) ) continue;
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
				if ( !completed ) { Scripts.Active = active; Scripts.Startup = null; }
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
			if ( !changed.Contains( entry.Id ) ) continue;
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
				Registering = entry.Id;
				((SBModule)_instances[i]).Resume();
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
			if ( entry.State == "skipped" || !SuperuserKey.IsValid( entry.Id ) || switches.IsKnown( entry.Id ) ) continue;
			try
			{
				switches.Set( entry.Id, switches.EnableNewModules && _instances[i].EnabledByDefault() );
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
		try
		{
			var host = SuperuserHost.Find( Game.ActiveScene );
			if ( host is not null && host.Adapter is not null ) host.Adapter.ScriptStop( entry.Id );
			_instances[index].Stop();
		}
		catch ( Exception e ) { Log.Warning( $"Superuser: the module {entry.Id} threw while stopping: {e.Message}" ); }
		Undo( state, entry.Id );
		entry.Mark( "stopped", "" );
	}

	static void Undo( SuperuserHostState state, string id )
	{
		state.Dispatcher.Unregister( id );
		state.UnregisterPermissions( id );
		state.Settings.Registry.Unregister( id );
		state.Settings.Changed();
		state.Menu.UnregisterLists( id );
		state.StaffKeysChanged();
	}

	/// <summary>Stage first; the journal is the commit point for a switch-only change.</summary>
	public SuperuserCommandResult Toggle( SuperuserHostState state, SuperuserHost host, string id, bool enabled )
	{
		var index = Index( id );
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
			lines.Add( $"{Label( entry )} {entry.Version} by {entry.Author}: {entry.State}{(entry.Reason == "" ? "" : " (" + entry.Reason + ")")}" );
		return SuperuserCommandResult.Success( string.Join( "\n", lines ) );
	}

	/// <summary>Runs a module's command; its replies are the answer, its refusal the outcome, its undo lines the Undo.</summary>
	public SuperuserCommandResult Command( SuperuserHostState state, Connection caller, SuperuserDispatch dispatch )
	{
		var index = Index( dispatch.Owner );
		if ( index < 0 || !_entries[index].IsRunning ) return SuperuserCommandResult.Refused( "unsupported", $"The module behind /{dispatch.Command.Name} isn't running." );
		var invocation = new SuperuserInvocation( caller, dispatch.Arguments, dispatch.Targets );
		state.BeginInvocation( invocation );
		var started = _timings is null ? -1.0 : RealTime.NowDouble;
		try
		{
			_instances[index].OnCommand( dispatch.Command.Name, caller );
		}
		finally
		{
			if ( started >= 0.0 ) _timings.Record( index, started, RealTime.NowDouble );
			state.EndInvocation();
		}

		var replies = invocation.Replies();
		if ( invocation.Refusal != "" ) return SuperuserCommandResult.Refused( invocation.Refusal, replies );
		var answer = SuperuserCommandResult.Undoable( replies == "" ? "Done." : replies, invocation.UndoLines() );
		answer.Listing = invocation.Listing;
		return answer;
	}

	// ---- Events (on the host). Each module's call is guarded; a cancel counts even when the module throws after it.

	public void Damaging( SuperuserHostState state, Component.IDamageable.DamageEvent e )
	{
		for ( var i = 0; i < _entries.Count && !e.Cancelled; i++ )
		{
			if ( !_entries[i].IsRunning ) continue;
			state.BeginEvent();
			var started = _timings is null ? -1.0 : RealTime.NowDouble;
			try
			{
				_instances[i].OnDamage( e.Victim, e.Instigator );
				if ( started >= 0.0 ) _timings.Record( i, started, RealTime.NowDouble );
			}
			catch ( Exception ex )
			{
				Fault( i, "OnDamage", ex, started );
			}

			if ( state.Cancelled ) e.Cancelled = true;
		}
	}

	public bool SandboxEvent( SuperuserHostState state, string name, Connection player, GameObject subject, string tool, string asset, string point )
	{
		for ( var i = 0; i < _entries.Count; i++ )
		{
			if ( !_entries[i].IsRunning ) continue;
			state.BeginEvent();
			var started = _timings is null ? -1.0 : RealTime.NowDouble;
			try
			{
				_instances[i].PlayerEvent( name, player, subject, tool, asset, point );
				if ( started >= 0.0 ) _timings.Record( i, started, RealTime.NowDouble );
			}
			catch ( Exception ex )
			{
				Fault( i, name, ex, started );
			}

			if ( state.Cancelled ) return true;
		}

		return false;
	}

	/// <summary>
	/// A physgun grab (<c>carry</c> false) or a hand pickup; true when vanish refuses it (a vanished grabber, or a
	/// vanished player grabbed by someone who can't see them) or a module cancelled it.
	/// </summary>
	public bool Grabbing( SuperuserHostState state, SuperuserGameAdapter adapter, Connection player, GameObject target, bool carry )
	{
		if ( state.Vanish.RefusesGrab( adapter, player, target ) ) return true;
		for ( var i = 0; i < _entries.Count; i++ )
		{
			if ( !_entries[i].IsRunning ) continue;
			state.BeginEvent();
			var started = _timings is null ? -1.0 : RealTime.NowDouble;
			try
			{
				if ( carry ) _instances[i].OnCarry( player, target );
				else _instances[i].OnPhysgunGrab( player, target );
				if ( started >= 0.0 ) _timings.Record( i, started, RealTime.NowDouble );
			}
			catch ( Exception ex )
			{
				Fault( i, carry ? "OnCarry" : "OnPhysgunGrab", ex, started );
			}

			if ( state.Cancelled ) return true;
		}

		return false;
	}

	/// <summary>A player's request arrived (before the rate limit): every running module hears it; one that throws is logged and changes nothing.</summary>
	public void Requested( Connection player )
	{
		for ( var i = 0; i < _entries.Count; i++ )
		{
			if ( !_entries[i].IsRunning ) continue;
			var started = _timings is null ? -1.0 : RealTime.NowDouble;
			try
			{
				_instances[i].OnRequest( player );
				if ( started >= 0.0 ) _timings.Record( i, started, RealTime.NowDouble );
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
			var started = _timings is null ? -1.0 : RealTime.NowDouble;
			try
			{
				_instances[i].OnMoved( player );
				if ( started >= 0.0 ) _timings.Record( i, started, RealTime.NowDouble );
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
			var started = _timings is null ? -1.0 : RealTime.NowDouble;
			try
			{
				_instances[i].OnJoin( player );
				if ( started >= 0.0 ) _timings.Record( i, started, RealTime.NowDouble );
			}
			catch ( Exception ex )
			{
				Fault( i, "OnJoin", ex, started );
			}
		}
	}

	public void Leave( SuperuserHostState state, Connection player )
	{
		for ( var i = 0; i < _entries.Count; i++ )
		{
			if ( !_entries[i].IsRunning ) continue;
			var started = _timings is null ? -1.0 : RealTime.NowDouble;
			try
			{
				_instances[i].OnLeave( player );
				if ( started >= 0.0 ) _timings.Record( i, started, RealTime.NowDouble );
			}
			catch ( Exception ex )
			{
				Fault( i, "OnLeave", ex, started );
			}
		}
	}

	/// <summary>Tells a running module one of its settings changed.</summary>
	public void SettingChanged( string id, string key )
	{
		var index = Index( id );
		if ( index < 0 || !_entries[index].IsRunning ) return;
		var started = _timings is null ? -1.0 : RealTime.NowDouble;
		try
		{
			_instances[index].OnSettingChanged( key );
			if ( started >= 0.0 ) _timings.Record( index, started, RealTime.NowDouble );
		}
		catch ( Exception ex )
		{
			Fault( index, "OnSettingChanged", ex, started );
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

	// Script types do not expose their owning package. Never infer a Workshop id from a class name.
	public string PackageIdent( string id )
	{
		var index = Index( id );
		if ( index < 0 || _instances[index] is null ) return "";
		try
		{
			var ident = (_instances[index].PackageIdent() ?? "").Trim();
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
		if ( index < 0 || !_entries[index].IsRunning ) return null;
		// Don't charge the profiler's own snapshot to the module serving it.
		var started = _timings is null || list == SuperuserModuleTimings.ListName ? -1.0 : RealTime.NowDouble;
		try
		{
			var answer = _instances[index].MenuPage( caller, list, key, search, page );
			if ( started >= 0.0 ) _timings.Record( index, started, RealTime.NowDouble );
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
			if ( !_entries[i].IsRunning ) continue;
			var badge = new SuperuserProfileBadge( ranks );
			var started = _timings is null ? -1.0 : RealTime.NowDouble;
			try
			{
				var text = _instances[i].PlayerProfile( caller, steamId, online, badge );
				if ( started >= 0.0 ) _timings.Record( i, started, RealTime.NowDouble );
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
	public void InvestigationLogs( List<SuperuserMenuLogEntry> rows )
	{
		var index = Index( "canticheat" );
		if ( index < 0 || !_entries[index].IsRunning ) return;
		var started = _timings is null ? -1.0 : RealTime.NowDouble;
		try
		{
			_instances[index].InvestigationLogs( rows );
			if ( started >= 0.0 ) _timings.Record( index, started, RealTime.NowDouble );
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

	void Fault( int index, string where, Exception e, double started )
	{
		if ( started >= 0.0 ) _timings.Record( index, started, RealTime.NowDouble );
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

	static string Label( SuperuserModuleEntry entry ) => entry.Title == "" || entry.Title == entry.Id ? entry.Id : $"{entry.Title} ({entry.Id})";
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
