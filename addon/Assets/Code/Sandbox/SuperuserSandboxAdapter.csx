/// <summary>
/// Superuser in Sandbox: Sandbox's admins are owners, a banned player is turned away before loading in, a gag plays the
/// player's voice at no volume on every machine, Sandbox's spawn, tool, physgun and carry events reach the
/// modules, and vanished staff are hidden from Sandbox's scoreboard and kept from shooting, using, dropping, spraying
/// or dying on their own machine. Lives on Superuser's object, so it exists on every machine.
/// </summary>
public sealed class SuperuserSandboxAdapter : SuperuserGameAdapter, Global.IConnectionEvents, Global.ISpawnEvents, IToolActionEvents, Global.IAdminEvents, Global.IPlayerEvents, Component.IDamageable.IEvents
{
	const float WatchSeconds = 1f;
	const int MaximumGagged = 256;

	HashSet<string> _silenced = new HashSet<string>();
	SuperuserSandboxGrabs _grabs = new SuperuserSandboxGrabs();
	SuperuserSandboxSettingsCache _settings = new SuperuserSandboxSettingsCache();
	SuperuserSandboxScoreboard _scoreboard = new SuperuserSandboxScoreboard();
	List<string> _quietActions = new List<string> { "attack1", "attack2", "reload", "use", "drop", "die", "spray" };
	float _watchedAt = -100f;

	// A rank-derived Sandbox admin is not a Superuser owner. Only the operator can issue this marker;
	// without it actual native administrators keep their existing authority.
	public override bool IsGameAdmin( Connection connection ) =>
		Permissions.Has( connection, Permissions.Admin ) && !connection.HasPermission( "superuser.delegated" );

	public override bool CanGag() => true;

	// Plays gagged players' voices at no volume on this machine (games can't use the voice mute list), and gives back
	// only the voices this machine silenced for a gag
	public override void Silence( string gagged )
	{
		var ids = gagged == "" ? new List<string>() : gagged.Split( ',' ).Take( MaximumGagged ).ToList();
		var local = Connection.Local is null ? "" : Connection.Local.SteamId.ToString();
		foreach ( var voice in Scene.GetAllComponents<SandboxVoice>() )
		{
			var owner = voice.Network.Owner;
			if ( owner is null ) continue;
			var id = owner.SteamId.ToString();
			if ( id == local ) continue;
			if ( ids.Contains( id ) )
			{
				voice.Volume = 0f;
				if ( _silenced.Count < MaximumGagged ) _silenced.Add( id );
			}
			else if ( _silenced.Contains( id ) ) voice.Volume = 1f;
		}

		var freed = _silenced.Where( id => !ids.Contains( id ) ).ToList();
		foreach ( var id in freed ) _silenced.Remove( id );
	}

	// Release voice mutes this component applied so a fresh adapter after a scene change tracks them again
	protected override void OnDestroy()
	{
		if ( _silenced.Count == 0 ) return;
		Silence( "" );
		_silenced.Clear();
	}

	public override void Watch( GameObject target ) => SuperuserSandboxGrabHook.Attach( target );

	public override bool CanVanish() => true;

	// The player's own object: a seated player's root is the seat or vehicle, which must never be hidden
	public override GameObject Body( Connection player )
	{
		if ( player is null ) return null;
		var body = Player.FindForConnection( player );
		return body is null || !body.IsValid() ? null : body.GameObject;
	}

	// The player whose body this is part of (also while seated), else whoever owns the object's root
	public override Connection PlayerOf( GameObject target )
	{
		if ( target is null || !target.IsValid() ) return null;
		var player = target.Components.GetInAncestorsOrSelf<Player>();
		return player is not null ? player.Network.Owner : target.Root.Network.Owner;
	}

	public override bool IsSeated( Connection player )
	{
		// Player.IsSeated is a cache only the player's own machine fills; the seat parent replicates, so the host reads that
		var body = player is null ? null : Player.FindForConnection( player );
		return body is not null && body.IsValid() && body.GetComponentInParent<BaseChair>( false ) is not null;
	}

	// The controller's OnEnabled turns the body to face along its root and resets the eyes; the network sends them only
	// when they change, so what this machine last received is put back
	public override void Reveal( GameObject body )
	{
		var controller = body.Components.Get<PlayerController>( FindMode.EverythingInSelfAndDescendants );
		if ( controller is null )
		{
			body.Enabled = true;
			return;
		}

		var eyes = controller.EyeAngles;
		var facing = body.WorldRotation;
		var renderer = controller.Renderer;
		var turned = renderer is null ? facing : renderer.WorldRotation;
		body.Enabled = true;
		controller.EyeAngles = eyes;
		body.WorldRotation = facing;
		if ( renderer is not null ) renderer.WorldRotation = turned;
	}

	public override void ShowVanished( HashSet<Guid> vanished, bool canSee )
	{
		_scoreboard.Show( Scene, vanished, canSee );
	}

	public override void Quiet()
	{
		foreach ( var action in _quietActions ) Input.Clear( action );
	}

	public override string GameSettings() => SuperuserSandboxSettings.List( _settings );

	public override void RestoreGameSettings() => SuperuserSandboxSettings.Restore( _settings, State() );

	public override string ChangeGameSetting( Connection caller, string key, string value ) => SuperuserSandboxSettings.Change( _settings, State(), key, value );

	// A setting changed through ServerSettings.Set outside Superuser (Sandbox's settings page or menu bar, another
	// addon's code, an engine ConVar): logged in the audit. Sandbox names the host's own connection for anything run on
	// the host, its menus and any code alike, so only a remote admin is named; the rest is logged as the console.
	// Superuser's own change only marks that Sandbox took it (set audits it).
	public void OnAdminActionDone( AdminActionEvent e )
	{
		if ( e.Action != AdminAction.ChangeSetting ) return;
		_settings.Text = null;
		SuperuserSandboxSettings.Saw( _settings, e.Setting, e.Value );
		if ( _settings.Applying is not null && _settings.Applying == e.Setting )
		{
			_settings.Applied = true;
			return;
		}

		var state = State();
		if ( state is null || !state.IsReady ) return;
		state.Settings.Changed();
		SuperuserSandboxSettings.External( _settings, state, e.Setting, e.Value );
		var remote = e.Caller is not null && !e.Caller.IsHost;
		var actor = remote ? SuperuserHostState.PlayerId( e.Caller ) ?? SuperuserRankResolver.Console : SuperuserRankResolver.Console;
		var name = remote ? e.Caller.DisplayName : "Console";
		var by = remote ? $" by {e.Caller.DisplayName}" : " on the host";
		state.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, actor, name, "set", $"{e.Setting} {e.Value}", null, "success",
			$"{e.Setting} changed to {e.Value} outside Superuser{by}." );
	}

	// Every machine hooks every player's body (Sandbox asks the grabber's machine and the grabbed player's); the host
	// also works out which player grabs the modules refuse
	protected override void OnUpdate()
	{
		var host = SuperuserHost.Find( Scene );
		if ( host is null ) return;
		_scoreboard.QuickActions( host );
		if ( RealTime.Now - _watchedAt >= WatchSeconds )
		{
			_watchedAt = RealTime.Now;
			if ( _settings.Baseline is not null && host.State is not null && host.State.IsReady )
				SuperuserSandboxSettings.CheckConsole( _settings, host.State );
			if ( Networking.IsDedicatedServer && Networking.IsHost ) RefreshDelegates();
			foreach ( var player in Scene.GetAllComponents<Player>() ) SuperuserSandboxGrabHook.Attach( player.GameObject );
			if ( host.State is not null && host.State.Vanish.Count > 0 ) SuperuserSandboxVanishGrab.AttachAll( Scene );
		}

		if ( host.State is not null && host.State.IsReady ) _grabs.Sweep( host.State, host );
	}

	HashSet<Guid> _delegated = new HashSet<Guid>();

	// Refresh the UI only from claims actually loaded by the engine. Refresh one last time on revocation,
	// even if the operator has disabled or removed the bridge module.
	void RefreshDelegates()
	{
		if ( _delegated.Count > 256 ) _delegated.Clear();
		foreach ( var connection in Connection.All )
		{
			if ( connection.IsDedicatedServer ) continue;
			if ( connection.HasPermission( "superuser.delegated" ) ) _delegated.Add( connection.Id );
			else if ( !_delegated.Remove( connection.Id ) ) continue;
			Permissions.Refresh( connection );
		}
	}

	// The host re-asks for a player's carry (PlayerCarry.CanCarry), which raises this: a vanished player carries nothing
	public void OnPlayerCarry( PlayerCarryEvent e )
	{
		var state = State();
		if ( state is null || e.Cancelled || e.Player is null ) return;
		if ( state.Vanish.Quiets( e.Player.Network.Owner ) ) e.Cancelled = true;
	}

	public void OnConnecting( ConnectingEvent e )
	{
		var state = State();
		if ( state is null || e.Cancelled ) return;
		var reason = state.Refusal( this, e.Client );
		if ( reason is null ) return;
		e.Cancelled = true;
		e.Reason = reason;
	}

	public void OnSpawn( Global.ISpawnEvents.SpawnData e )
	{
		var state = State();
		if ( state is not null && !e.Cancelled && state.Modules.Spawning( state, e.Player ) ) e.Cancelled = true;
	}

	public void OnToolAction( IToolActionEvents.ActionData e )
	{
		var state = State();
		var tool = e.Tool is null ? null : e.Tool.GameObject;
		if ( state is not null && !e.Cancelled && state.Modules.Tooling( state, e.Player, tool ) ) e.Cancelled = true;
	}

	public void OnPostSpawn( Global.ISpawnEvents.PostSpawnData e )
	{
		var state = State();
		if ( state is null || !state.IsReady || e.Objects is null || e.Objects.Count == 0 ) return;
		var first = e.Objects[0];
		var what = e.Objects.Count == 1 ? "spawned" : $"spawned {e.Objects.Count} objects";
		state.Activity.Write( state, "spawns", e.Player, what, null, first is not null && first.IsValid() ? first.Name : "" );
	}

	public void OnPostToolAction( IToolActionEvents.PostActionData e )
	{
		var state = State();
		if ( state is null || !state.IsReady || e.Tool is null ) return;
		state.Activity.Write( state, "tools", e.Player, "used", null, e.Tool.Name );
	}

	// After every damage veto, before a lethal hit removes the body. Never infer an attack from a cancelled hit.
	public void OnDamaged( Component.IDamageable.DamageEvent e )
	{
		if ( e.Cancelled || e.AcceptedDamage <= 0 || e.Victim is null || !e.Victim.IsValid() ) return;
		var victim = e.Victim.Components.Get<Player>();
		if ( victim is null ) return;
		var state = State();
		if ( state is null || !state.IsReady ) return;
		var attacker = PlayerOf( e.Instigator );
		var actor = SuperuserHostState.PlayerId( attacker );
		var target = SuperuserHostState.PlayerId( victim.Network.Owner );
		if ( actor is null || target is null || actor == target || state.Vanish.IsVanished( actor ) || state.Vanish.IsVanished( target ) ) return;
		var body = Body( attacker );
		var from = body is null ? e.Instigator.WorldPosition : body.WorldPosition;
		state.Activity.Combat.Hit( actor, target, RealTime.Now, e.AcceptedDamage, from, victim.WorldPosition );
	}

	public void OnPlayerDied( Player player, PlayerDiedParams args )
	{
		var state = State();
		if ( state is null || !state.IsReady || player is null ) return;
		var victim = player.Network.Owner;
		var killer = PlayerOf( args.Instigator );
		var id = SuperuserHostState.PlayerId( victim );
		if ( killer is null || killer == victim )
		{
			state.Activity.Combat.Forget( id );
			state.Activity.Write( state, "kills", victim, "died", null, "" );
			return;
		}
		var body = Body( killer );
		var from = body is null ? args.Instigator.WorldPosition : body.WorldPosition;
		var log = state.Activity.Combat.Finish( SuperuserHostState.PlayerId( killer ), id, RealTime.Now, from, player.WorldPosition );
		state.Activity.Write( state, "kills", killer, log, victim, "" );
	}

	SuperuserHostState State()
	{
		var host = SuperuserHost.Find( Scene );
		return host is null ? null : host.State;
	}
}
