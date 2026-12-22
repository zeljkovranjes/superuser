/// <summary>
/// The external addons of this host: classes derived from <see cref="SuperuserModule"/> that other Workshop addons
/// mounted. Found by themselves in any load order, listed off until an owner turns each one on, then run by
/// <see cref="SuperuserModules"/> like any module. Off means Superuser doesn't work with the addon: s&amp;box runs the
/// rest of its code whether or not Superuser is there.
/// </summary>
public sealed class SuperuserAddons
{
	const float LookSeconds = 2f;
	const float HudSeconds = 1f;
	const int MaximumDepth = 4;

	SuperuserAddonScan _scan;
	SuperuserAddonApprovals _approvals;
	System.Action _canary;
	string _types = "";
	bool _found;
	float _lookedAt = -100f;
	float _hudAt = -100f;
	const float SlowSeconds = 60f;
	const int MaximumRequests = 256;

	// The class being asked who it is, and those that never answered: s&box cut them off
	string _asked = "";
	List<string> _silent = new List<string>();
	List<Connection> _requests = new List<Connection>();
	Dictionary<string, SuperuserAddonQueue> _waiting = new Dictionary<string, SuperuserAddonQueue>();
	Dictionary<string, float> _slowAt = new Dictionary<string, float>();
	List<string> _condemned = new List<string>();
	List<string> _verdicts = new List<string>();
	Dictionary<string, List<string>> _functions = new Dictionary<string, List<string>>();
	Dictionary<string, SBProgram> _programs = new Dictionary<string, SBProgram>();
	Dictionary<string, string> _shared = new Dictionary<string, string>();
	Dictionary<string, SBPerfHooks> _profilers = new Dictionary<string, SBPerfHooks>();
	Dictionary<string, string> _hud = new Dictionary<string, string>();

	public SuperuserAddonRoutes Routes { get; private set; } = new SuperuserAddonRoutes();
	public SuperuserAddonViews Views { get; private set; } = new SuperuserAddonViews();
	public SuperuserAddonNews News { get; private set; } = new SuperuserAddonNews();

	SuperuserRateLimiter _notices = new SuperuserRateLimiter( 10, 1 );

	/// <summary>Whether staff may be told something more now: one addon in a loop must not fill their chat.</summary>
	public bool MayNotify() => _notices.Allow( "staff", RealTime.NowDouble, 1 );

	/// <summary>What each addon may still do to players.</summary>
	public SuperuserAddonBudget Budget { get; private set; } = new SuperuserAddonBudget();

	/// <summary>How many actions of addons are running inside one another. What an addon does later about news of another's is held by its <see cref="Budget"/>.</summary>
	public int Depth { get; set; }
	public bool TooDeep => Depth >= MaximumDepth;

	/// <summary>Looks again from the start: the scripts, the modules or the host changed.</summary>
	public void Again()
	{
		_scan = null;
		_found = false;
		_types = "";
		_lookedAt = -100f;
		_asked = "";
		_silent.Clear();
		_condemned.Clear();
		_verdicts.Clear();
		News.Clear();
	}

	public void Tick( SuperuserHostState state, SuperuserHost host, SuperuserModules modules )
	{
		if ( _canary is null || !SuperuserUiSystem.CurrentCallback( _canary ) )
		{
			// Instances of the old code can't be called safely after a reload: all of them start again on the new one
			if ( _canary is not null ) modules.DropAddons( state, "The scripts were reloaded." );
			_canary = () => { };
			Again();
		}
		if ( !_found ) Find( state, host, modules );
		else if ( RealTime.Now - _lookedAt >= LookSeconds )
		{
			_lookedAt = RealTime.Now;
			if ( Names() != _types ) modules.DropAddons( state, "Another addon was loaded." );
		}
		for ( int i = 0; i < _condemned.Count; i++ )
		{
			modules.StopAddon( state, host, _condemned[i], "failed", _verdicts[i] );
			state.NotifyStaff( host, $"Steam Workshop addon {_condemned[i]} was stopped. {_verdicts[i]} Turn it off and on in Modules to try again." );
		}
		_condemned.Clear();
		_verdicts.Clear();
		if ( !modules.AnyAddon() )
		{
			News.Clear();
			_requests.Clear();
			if ( _hud.Count > 0 ) SendHud( state, host );
			return;
		}
		Recovered( state );
		if ( RealTime.Now - _hudAt >= HudSeconds ) SendHud( state, host );
	}

	/// <summary>The addons' own turn, the last thing in the frame (<see cref="SuperuserModules.RunAddons"/>).</summary>
	public void Run( SuperuserHostState state, SuperuserHost host, SuperuserModules modules )
	{
		if ( !modules.AnyAddon() ) return;
		Deliver( modules );
		modules.CatchUp();
		modules.TickAddons();
	}

	/// <summary>A player's request reached the server: addons hear of it at the end of the frame, so none can lose it.</summary>
	public void Requested( Connection player )
	{
		if ( _requests.Count < MaximumRequests ) _requests.Add( player );
	}

	static string Names()
	{
		var names = new List<string>();
		foreach ( var type in TypeLibrary.GetTypes<SuperuserModule>() ) names.Add( type.ToString() );
		names.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		return string.Join( ",", names );
	}

	void Find( SuperuserHostState state, SuperuserHost host, SuperuserModules modules )
	{
		_scan ??= new SuperuserAddonScan();
		if ( !_scan.Step() ) return;
		if ( _asked != "" ) _silent.Add( _asked );
		_lookedAt = RealTime.Now;
		_types = Names();
		Report( state );
		var loaded = _types.Split( ',' ).ToList();
		var entries = new List<SuperuserModuleEntry>();
		var instances = new List<SuperuserModule>();
		foreach ( var type in loaded )
			if ( type != "" && type != SuperuserAddonScan.Base && type != "SBModule" && type != "SuperuserHostModule" && !modules.IsListed( type ) ) Add( state, type, entries, instances );
		foreach ( var type in _scan.Types )
			if ( !loaded.Contains( type ) && !modules.IsListed( type ) )
			{
				entries.Add( new SuperuserModuleEntry( type, "", type, "", "", Math.Max( 1, _scan.Api( type ) ), "" ).FromAddon( _scan.Package( type ), "", "" ).Refuse( _scan.Why( type ) ) );
				instances.Add( null );
			}
		_found = true;
		Settle( state, modules, entries );
		for ( int i = 0; i < entries.Count; i++ ) modules.AddAddon( entries[i], instances[i] );
		_scan = null;
		Remember( state, host, entries );
		if ( entries.Count > 0 ) modules.StartAddons( state, host );
		state.StaffKeysChanged();
	}

	// Makes the addon's object and asks it who it is. Nothing here may stop the search for the others.
	void Add( SuperuserHostState state, string type, List<SuperuserModuleEntry> entries, List<SuperuserModule> instances )
	{
		SuperuserModule module = null;
		SuperuserModuleEntry entry;
		try
		{
			if ( _silent.Contains( type ) ) throw new Exception( "It never ended, so s&box cut it off." );
			_asked = type;
			module = TypeLibrary.Create<SuperuserModule>( type );
			if ( module is null ) throw new Exception( "It has no constructor without parameters." );
			var id = module.Id() ?? "";
			entry = new SuperuserModuleEntry( type, id, SBChatText.Clean( module.Title() ?? "", 256 ), SBChatText.Clean( module.Version() ?? "", 32 ), SBChatText.Clean( module.Author() ?? "", 256 ), module.ApiVersion(), module.Requires() );
			var problem = SuperuserAddonRules.Problem( id, entry.Title, entry.Author, entry.ApiVersion );
			var declared = "";
			if ( problem is null )
			{
				try { declared = SuperuserAddonRules.Declared( id, module.Permissions(), module.CallerPermissions() ); }
				catch ( Exception e ) { problem = e.Message; }
			}
			if ( module is SuperuserHostModule ) problem = "Its class must derive from SuperuserModule.";
			entry.FromAddon( _scan.Package( type ), declared, SBChatText.Clean( module.Description() ?? "", 256 ) );
			entry.Protects = _scan.Protects( type ) ?? entry.Protects;
			if ( problem is not null ) entry.Refuse( problem );
			_asked = "";
		}
		catch ( Exception e )
		{
			_asked = "";
			entry = new SuperuserModuleEntry( type, "", type, "", "", 1, "" ).FromAddon( _scan.Package( type ), "", "" ).Refuse( "It failed while Superuser read what it is: " + e.Message );
		}
		entries.Add( entry );
		instances.Add( module );
	}

	// One ID, one addon: an sBreen module keeps its own, an approved addon keeps its own, then the first by class name
	void Settle( SuperuserHostState state, SuperuserModules modules, List<SuperuserModuleEntry> entries )
	{
		var approvals = Approvals( state );
		var taken = new Dictionary<string, SuperuserModuleEntry>();
		foreach ( var entry in entries )
		{
			if ( entry.Id == "" ) continue;
			var there = modules.Entry( entry.Id );
			if ( there is not null )
			{
				entry.Refuse( $"The ID '{entry.Id}' belongs to the installed module {SuperuserModules.Label( there )}." );
				continue;
			}
			if ( !taken.ContainsKey( entry.Id ) )
			{
				taken[entry.Id] = entry;
				continue;
			}
			var other = taken[entry.Id];
			var wins = approvals.Allows( entry.Id, entry.Package, entry.Declared ) && !approvals.Allows( entry.Id, other.Package, other.Declared );
			var kept = wins ? entry : other;
			var refused = wins ? other : entry;
			taken[entry.Id] = kept;
			refused.Refuse( $"The ID '{kept.Id}' is already used by {SuperuserModules.Label( kept )} from {SuperuserAddonRules.PackageWords( kept.Package )}." );
		}
	}

	// The first time an addon is seen it is written down as off, so staff hear of it once and not after every restart
	void Remember( SuperuserHostState state, SuperuserHost host, List<SuperuserModuleEntry> entries )
	{
		foreach ( var entry in entries )
		{
			if ( entry.Id == "" ) continue;
			var approvals = Approvals( state );
			if ( approvals.Find( entry.Id ) is null )
			{
				if ( Decide( state, entry, false ) is null )
					state.InformStaff( host, $"Found the Steam Workshop addon {SuperuserModules.Label( entry )} ({SuperuserAddonRules.PackageWords( entry.Package )}). It is off until an owner turns it on in Modules." );
			}
			else entry.Notice = approvals.Changed( entry.Id, entry.Package, entry.Declared );
			if ( entry.Notice != "" ) state.NotifyStaff( host, $"Steam Workshop addon {SuperuserModules.Label( entry )} is off. {entry.Notice}" );
			if ( !approvals.Allows( entry.Id, entry.Package, entry.Declared ) ) entry.Mark( "disabled", "" );
		}
	}

	// A file of Superuser's own that another addon replaced runs with all of Superuser's rights
	void Report( SuperuserHostState state )
	{
		state.Menu.ClearProblem( "superuser.replaced" );
		if ( _scan.Replaced.Count == 0 ) return;
		var problem = new SuperuserMenuModuleProblem();
		problem.Id = "superuser.replaced";
		problem.Owner = "superuser";
		problem.Severity = "red";
		problem.Title = "Another addon replaced a file of Superuser";
		problem.Detail = _scan.Replaced[0] + (_scan.Replaced.Count == 1 ? "" : $" and {_scan.Replaced.Count - 1} more") + ". Remove the addon that ships it.";
		problem.Section = "modules";
		state.Menu.Problem( problem );
		foreach ( var path in _scan.Replaced ) Log.Error( "Superuser: another addon replaced " + path );
	}

	// ---- What the owner decided

	public SuperuserAddonApprovals Approvals( SuperuserHostState state )
	{
		if ( _approvals is not null ) return _approvals;
		try { _approvals = SuperuserAddonApprovals.Read( state.ReadModuleData( SuperuserAddonApprovals.FileModule, SuperuserAddonApprovals.FileName ) ); }
		catch ( Exception e )
		{
			// Nothing runs on a decision that can't be read
			Log.Warning( "Superuser: the list of approved addons can't be read, so every Steam Workshop addon is off: " + e.Message );
			_approvals = new SuperuserAddonApprovals();
		}
		return _approvals;
	}

	/// <summary>Whether a module only waits for an addon that an owner turned on and the search hasn't reached yet: no news for staff.</summary>
	public bool Expects( SuperuserHostState state, SuperuserModuleEntry waiting )
	{
		foreach ( var id in waiting.Requires ) if ( Approvals( state ).Find( id ) is SuperuserAddonApproval addon && addon.Enabled ) return true;
		return false;
	}

	/// <summary>Saves the owner's decision. Null when saved, else why not (nothing changed).</summary>
	public string Decide( SuperuserHostState state, SuperuserModuleEntry entry, bool enabled )
	{
		try
		{
			var next = Approvals( state ).With( entry.Id, enabled, entry.Package, entry.Declared );
			var problem = state.WriteModuleData( SuperuserAddonApprovals.FileModule, SuperuserAddonApprovals.FileName, next.Write() );
			if ( problem is null ) _approvals = next;
			return problem;
		}
		catch ( Exception e ) { return e.Message; }
	}

	/// <summary>What a running addon's calls cost, for Performance; null for one that never ran.</summary>
	public SBPerfHooks Profiler( string id ) => _profilers.ContainsKey( id ) ? _profilers[id] : null;

	public void Spent( string id, string hook, double milliseconds, int frame )
	{
		if ( !_profilers.ContainsKey( id ) ) _profilers[id] = new SBPerfHooks();
		_profilers[id].Record( hook, milliseconds, frame );
	}

	public void Roll( double now, double elapsed, int ticks )
	{
		foreach ( var profiler in _profilers.Values ) profiler.Roll( now, elapsed, ticks );
	}

	/// <summary>Stops the addon with the next tick: the caller may be inside one of its events.</summary>
	public void Condemn( string id, string verdict )
	{
		if ( _condemned.Contains( id ) ) return;
		_condemned.Add( id );
		_verdicts.Add( verdict );
	}

	// ---- What an addon hears at the end of the frame, or once its events go on

	/// <summary>What waits for an addon; null for nothing.</summary>
	public SuperuserAddonQueue Waiting( string id ) => _waiting.ContainsKey( id ) && _waiting[id].Count > 0 ? _waiting[id] : null;

	public void Later( string id, string hook, Connection about, System.Action<SuperuserModule> call )
	{
		if ( !_waiting.ContainsKey( id ) ) _waiting[id] = new SuperuserAddonQueue();
		if ( !_waiting[id].Add( hook, about, call ) ) Log.Warning( $"Superuser: the addon {id} is so slow that it doesn't hear {hook}." );
	}

	// With a space: no addon can name, and so clear, this one
	public static string SlowProblem( string id ) => id + ".slow events";

	/// <summary>The addon's events pause: staff read which one did <paramref name="what"/> ("took 300 ms"), and an owner decides.</summary>
	public void Slow( SuperuserHostState state, SuperuserModuleEntry entry, string hook, string what )
	{
		_slowAt[entry.Id] = RealTime.Now;
		var problem = new SuperuserMenuModuleProblem();
		problem.Id = SlowProblem( entry.Id );
		problem.Owner = entry.Id;
		problem.Severity = "red";
		problem.Title = "Its events are too slow";
		problem.Detail = $"{hook} {what}. {(SuperuserAddonSource.IsProtection( hook ) ? "While such events pause, what it decides about is refused." : "While they pause, its commands don't answer and it hears of other things later.")} Turn it off, or tell its author.";
		problem.Section = "modules";
		problem.Key = entry.Id;
		state.Menu.Problem( problem );
	}

	void Recovered( SuperuserHostState state )
	{
		if ( _slowAt.Count == 0 ) return;
		foreach ( var id in _slowAt.Keys.ToList() )
		{
			if ( RealTime.Now - _slowAt[id] < SlowSeconds ) continue;
			_slowAt.Remove( id );
			state.Menu.ClearProblem( SlowProblem( id ) );
		}
	}

	/// <summary>Everything the addon registered here is gone.</summary>
	public void Forget( string id )
	{
		_waiting.Remove( id );
		_slowAt.Remove( id );
		Routes.Unregister( id );
		Views.Unregister( id );
		_functions.Remove( id );
		foreach ( var key in _shared.Keys.ToList() ) if ( key.StartsWith( id + "/" ) ) _shared.Remove( key );
		_programs.Remove( id );
		_profilers.Remove( id );
		_hudAt = -100f;
	}

	/// <summary>The audit log's line for a start, a stop or a failure.</summary>
	public void Say( SuperuserHostState state, SuperuserModuleEntry entry, string what, string detail )
	{
		state.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, SuperuserRankResolver.Console, SuperuserAddonRules.Label( entry.Title, entry.Id, entry.Package ), "module",
			what + " " + entry.Id, null, what == "fail" ? "failed" : "success",
			what == "start" ? $"Started version {entry.Version} from {SuperuserAddonRules.PackageWords( entry.Package )}." : what == "stop" ? ("Stopped. " + detail).Trim() : "Failed: " + detail );
	}

	// ---- Events

	void Deliver( SuperuserModules modules )
	{
		if ( _requests.Count > 0 )
		{
			var requests = _requests;
			_requests = new List<Connection>();
			foreach ( var player in requests ) modules.Addon( "OnRequest", module => module.OnRequest( player ), "", false );
		}
		var kinds = News.Kinds;
		var items = News.Items;
		var origins = News.Origins;
		if ( kinds.Count == 0 ) return;
		News = new SuperuserAddonNews();
		for ( int i = 0; i < kinds.Count; i++ )
		{
			var item = items[i];
			var origin = origins[i];
			switch ( kinds[i] )
			{
				case "punishment": modules.Addon( "OnPunished", module => module.OnPunished( (SuperuserPunishment)item ), origin ); break;
				case "lifted": modules.Addon( "OnPunishmentLifted", module => module.OnPunishmentLifted( (SuperuserPunishment)item ), origin ); break;
				case "report": modules.Addon( "OnReport", module => module.OnReport( (SuperuserReportInfo)item ), origin ); break;
				case "rank": modules.Addon( "OnRankChanged", module => module.OnRankChanged( (string)item ), origin ); break;
				case "setting": modules.Addon( "OnAnySettingChanged", module => module.OnAnySettingChanged( (string)item ) ); break;
				case "vanished": modules.Addon( "OnVanish", module => module.OnVanish( (string)item, true ) ); break;
				case "visible": modules.Addon( "OnVanish", module => module.OnVanish( (string)item, false ) ); break;
				case "spike": modules.Addon( "OnSpike", module => module.OnSpike( (double)item ), "", false ); break;
				case "ran": modules.Addon( "OnCommandRan", (System.Action<SuperuserModule>)item, "", false ); break;
			}
		}
	}

	// ---- sBreen

	/// <summary>Offers a function to sBreen modules, or an event they can listen to. Null when offered, else why not.</summary>
	public string Offer( SuperuserModuleEntry entry, string name, bool function )
	{
		if ( !SuperuserKey.IsValid( name ) || name.Contains( "." ) || name.Length > 48 ) return $"'{name}' must be one lowercase word of at most 48 characters.";
		if ( !SBRegistryWire.Version( entry.Version ) ) return $"sBreen modules ask for a version such as 1.2.0; your Version() is '{entry.Version}'.";
		if ( !_programs.ContainsKey( entry.Id ) )
		{
			_programs[entry.Id] = new SBProgram { Id = entry.Id, Title = entry.Title, Version = entry.Version, Author = entry.Author };
			_functions[entry.Id] = new List<string>();
		}
		var program = _programs[entry.Id];
		if ( program.Exports.Contains( name ) ) return $"'{name}' is offered twice.";
		if ( program.Exports.Count >= 16 ) return "At most 16 functions and events for sBreen modules.";
		program.Exports.Add( name );
		// What the sBreen compiler asks a provider for: calls with and without a player, or an event
		program.Promises.Add( "exports:" + name );
		if ( function )
		{
			program.Promises.Add( "answer:" + name );
			program.Promises.Add( "answerFor:" + name );
		}
		else program.Promises.Add( "emit:" + name );
		if ( function ) _functions[entry.Id].Add( name );
		return null;
	}

	/// <summary>Remembers an event's last text, which a module can read without waiting for the next one (hooks.read).</summary>
	public void Share( string id, string name, string data ) => _shared[id + "/" + name] = data;
	public string Shared( string id, string name ) => _shared.ContainsKey( id + "/" + name ) ? _shared[id + "/" + name] : "";

	/// <summary>What sBreen modules can import from a running addon; null when it offers nothing.</summary>
	public SBProgram Program( string id ) => _programs.ContainsKey( id ) ? _programs[id] : null;

	/// <summary>Whether the addon offers <paramref name="name"/> as a function, as opposed to an event.</summary>
	public bool HasFunction( string id, string name ) => _functions.ContainsKey( id ) && _functions[id].Contains( name );

	// ---- Players' machines

	/// <summary>A player's request for an addon, from the connection the engine says it came on. Answered once, always.</summary>
	public void Ask( SuperuserHostState state, SuperuserHost host, Connection caller, string id, string route, string body )
	{
		var sender = SuperuserHostState.PlayerId( caller );
		if ( sender is null || id is null || id.Length > 64 || !state.SpendAddonRequest( caller ) ) return;
		var refused = Routes.Check( route, sender, body, RealTime.NowDouble, permission => state.Has( sender, permission ) );
		if ( refused != "" )
		{
			var found = Routes.Find( route );
			var words = Routes.Words( refused, route );
			if ( refused == "denied" )
				state.AuditRefusal( sender + "|route|" + route, sender, caller.DisplayName, "module", "request " + route, null,
					$"{Label( state, found.Owner )}: {words} It needs {found.Permission}." );
			host.SendAddonAnswer( caller, id, false, words );
			return;
		}
		var owner = Routes.Find( route ).Owner;
		if ( state.Modules.IsBusy( owner ) )
		{
			host.SendAddonAnswer( caller, id, false, SuperuserModules.Busy );
			return;
		}
		const string Failed = "The addon couldn't answer this. The server console says why.";
		var unfinished = state.Modules.Unfinished;
		System.Func<SuperuserCommandResult> late = () =>
		{
			host.SendAddonAnswer( caller, id, false, Failed );
			return null;
		};
		string answer = null;
		var ended = false;
		try
		{
			answer = state.Modules.Ask( owner, route.Substring( owner.Length + 1 ), caller, body );
			ended = true;
		}
		finally { if ( !ended ) unfinished.Add( late ); }
		if ( answer is not null && answer.Length > SuperuserAddonRoutes.MaximumAnswer )
		{
			Log.Warning( $"Superuser: the addon {owner} answered {route} with {answer.Length} characters; at most {SuperuserAddonRoutes.MaximumAnswer} are sent." );
			answer = null;
		}
		host.SendAddonAnswer( caller, id, answer is not null, answer ?? Failed );
	}

	static string Label( SuperuserHostState state, string id )
	{
		var entry = state.Modules.Entry( id );
		return entry is null ? id : SuperuserAddonRules.Label( entry.Title, entry.Id, entry.Package );
	}

	// Each player's own list, sent when it changed
	void SendHud( SuperuserHostState state, SuperuserHost host )
	{
		_hudAt = RealTime.Now;
		var online = new HashSet<string>();
		foreach ( var player in state.Players() )
		{
			var id = SuperuserHostState.PlayerId( player );
			var key = player.Id.ToString();
			online.Add( key );
			var list = Views.Hud( permission => state.Has( id, permission ) );
			if ( (_hud.ContainsKey( key ) ? _hud[key] : "") == list ) continue;
			_hud[key] = list;
			host.SendAddonHud( player, list );
		}
		foreach ( var key in _hud.Keys.ToList() ) if ( !online.Contains( key ) || _hud[key] == "" ) _hud.Remove( key );
	}
}
