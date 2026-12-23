/// <summary>
/// Superuser on the network: one object the host spawns and owns. Players ask the host to run commands
/// (<see cref="Ask"/>, a JSON request) and get private answers back; the host holds every bit of state in
/// <see cref="SuperuserHostState"/> (only on the host), shares what every machine needs as synced strings, and
/// forwards damage and departures to the modules (the game's adapter forwards the game's own events). A component, not
/// a system: it survives scripts republishing mid-play. Spawned unowned, so it stays when the host of a player-hosted
/// game leaves and another player takes over (host migration): the host keeps a <see cref="SuperuserHandoff"/> for that,
/// and the new host's Superuser runs on what it carried (<see cref="OnBecameHost"/>).
/// </summary>
public sealed class SuperuserHost : Component, Component.IDamageable.IEvents, Component.INetworkListener, IChatEvent
{
	/// <summary>Online players' ranks: {"players":[{"steamId","rank","immunity"}]}.</summary>
	[Sync( SyncFlags.FromHost )] public string Ranks { get; set; } = "";
	[Sync( SyncFlags.FromHost )] public int LabelVersion { get; set; }
	public SBPlayerTags PlayerTags { get; private set; } = new SBPlayerTags();

	/// <summary>The server's command bar switch. This does not turn off commands in chat.</summary>
	[Sync( SyncFlags.FromHost )] public bool CommandBarEnabled { get; set; } = true;

	/// <summary>Online players who are gagged now, comma separated Steam IDs: every machine stops playing their voice.</summary>
	[Sync( SyncFlags.FromHost )] public string Gagged { get; set; } = "";

	/// <summary>Grabs the game's adapter says the modules refuse, for every machine (in Sandbox "grabber>target" Steam ID pairs).</summary>
	[Sync( SyncFlags.FromHost )] public string NoGrab { get; set; } = "";

	/// <summary>Vanished staff, comma separated Steam IDs: every machine without admin.vanish hides their bodies.</summary>
	[Sync( SyncFlags.FromHost )] public string Vanished { get; set; } = "";

	/// <summary>Online players who may see vanished staff (they hold admin.vanish), comma separated Steam IDs; "" while nobody is vanished.</summary>
	[Sync( SyncFlags.FromHost )] public string VanishSeers { get; set; } = "";

	SuperuserHostState _state;
	List<SBChatPending> _pendingChat = new List<SBChatPending>();
	SBChatClient _chatClient = new SBChatClient();
	public SBChat Chatbox { get; private set; } = new SBChat();
	[Sync( SyncFlags.FromHost )] public string ChatboxStyle { get; set; } = "";
	SuperuserStorageStart _startup = new SuperuserStorageStart();
	SuperuserClientState _client = new SuperuserClientState();
	SuperuserScreenshotClient _shots;
	SuperuserVanishView _vanish;
	SuperuserVersionCheck _versions;
	public SuperuserVersionCheck Versions => _versions ??= new SuperuserVersionCheck();
	SuperuserHandoff _handoff;
	bool _tookOver;

	/// <summary>The host's state; null on other machines.</summary>
	public SuperuserHostState State => _state;

	/// <summary>External addons on this machine: their HUD and the answers they wait for.</summary>
	public SuperuserAddonClient Addons { get; private set; } = new SuperuserAddonClient();

	/// <summary>A request from this player's machine to an external addon; <see cref="SuperuserAddons.Ask"/> checks it.</summary>
	[Rpc.Host]
	public void AddonAsk( string id, string route, string body )
	{
		if ( _state is null || !_state.IsReady || Rpc.Caller is null ) return;
		_state.Performance.Traffic( "RPC · AddonAsk" );
		_state.Modules.Addons.Ask( _state, this, Rpc.Caller, id, route, body );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void AddonAnswer( string id, bool ok, string text )
	{
		if ( FromHost() ) Addons.Answered( id, ok, text );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void AddonHud( string views )
	{
		if ( FromHost() ) Addons.Show( views );
	}

	public void SendAddonAnswer( Connection to, string id, bool ok, string text )
	{
		if ( to == Connection.Local ) Addons.Answered( id, ok, text );
		else using ( Rpc.FilterInclude( to ) ) AddonAnswer( id, ok, text );
	}

	public void SendAddonHud( Connection to, string views )
	{
		if ( to == Connection.Local ) Addons.Show( views );
		else using ( Rpc.FilterInclude( to ) ) AddonHud( views );
	}

	/// <summary>What this machine heard from the host (every machine).</summary>
	public SuperuserClientState Client => _client;
	public SUPerfClient PerfClient { get; private set; } = new SUPerfClient();

	protected override void OnFixedUpdate()
	{
		if ( _state is not null ) _state.Performance.Ticks++;
	}

	[Rpc.Host]
	public void ProfileRequest( string verb, string token, int seconds, string action )
	{
		if ( _state is null || !_state.IsReady || Rpc.Caller is null ) return;
		_state.Performance.Request( this, Rpc.Caller, verb, token, seconds, action );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ProfileData( string json )
	{
		if ( FromHost() ) PerfClient.Receive( json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ProfileMove( Guid id, Vector3 point )
	{
		if ( !FromHost() || !HasLocalPlayer() ) return;
		foreach ( var pawn in Scene.GetAllComponents<PlayerController>() )
		{
			if ( pawn.GameObject.Id != id || pawn.Network.Owner != Connection.Local || !pawn.Active || !pawn.GameObject.IsRoot ) continue;
			pawn.WorldPosition = point;
			pawn.Transform.ClearInterpolation();
			return;
		}
	}

	public void SendProfile( Connection to, string json )
	{
		if ( to == Connection.Local ) PerfClient.Receive( json );
		else using ( Rpc.FilterInclude( to ) ) ProfileData( json );
	}

	/// <summary>Screenshots on this machine: answering the host as a player, what staff asked and received (every machine).</summary>
	public SuperuserScreenshotClient Shots => _shots ??= new SuperuserScreenshotClient();

	/// <summary>Vanish on this machine: the vanished bodies it hides, or marks for staff (every machine).</summary>
	public SuperuserVanishView Vanish => _vanish ??= new SuperuserVanishView();

	/// <summary>The game's adapter on this object, or null when the game has none.</summary>
	public SuperuserGameAdapter Adapter => GameObject.Components.Get<SuperuserGameAdapter>();

	/// <summary>Whether this machine is the host (or playing alone).</summary>
	public static bool IsHostMachine() => !Networking.IsActive || Networking.IsHost;

	/// <summary>Networking.IsDedicatedServer describes the session, including every player connected to it.</summary>
	public static bool HasLocalPlayer() => Connection.Local is not null && !Connection.Local.IsDedicatedServer;

	/// <summary>Arranging the scene in the editor. Play, including play started from the editor, is not editing.</summary>
	public static bool IsEditing( Scene scene ) => scene is null || (scene.IsEditor && !Game.IsPlaying);

	protected override void OnUpdate()
	{
		if ( IsHostMachine() )
		{
			if ( _state is null && _startup.Due( RealTime.NowDouble ) ) Begin();
			if ( _state is null ) return;
			if ( Networking.IsActive && !GameObject.Network.Active ) GameObject.NetworkSpawn( true, null );
			if ( _pendingChat.Count > 0 ) RecordPublicChat();
			_state.Update( this );
			_versions?.Tick( this );
			SBTrainingHost.Tick();
			if ( Networking.IsActive && _state.Handoff.IsCarrying ) _handoff = SuperuserHandoff.Keep( Scene, _handoff, _state );
		}

		_chatClient.Update( this );
		_client.Update( this );
		Addons.Update( this );
		if ( PerfClient.Active ) PerfClient.Update( this );
		Shots.Update( this );
		Vanish.Update( this );
		// Last: an addon that s&box cuts off takes the rest of the frame with it
		if ( _state is not null ) _state.Modules.RunAddons( _state, this );
	}

	// The host's state: from this machine's disk, or, on a host that took over, from what the previous host handed over
	// (only that: never this machine's own data, which stays as it was)
	void Begin()
	{
		_pendingChat.Clear();
		Chatbox?.Stop();
		Chatbox = new SBChat();
		ChatboxStyle = "";
		if ( !_tookOver )
		{
			var store = _startup.Open( RealTime.NowDouble, () => SuperuserStorage.Open() );
			if ( store is null )
			{
				if ( _startup.Error is not null ) Log.Error( _startup.Error );
				return;
			}
			_state = new SuperuserHostState( store );
			return;
		}

		var carriers = SuperuserHandoff.Received( Scene, _handoff );
		var received = carriers.Count == 1 ? carriers[0] : null;
		var carried = new SuperuserSessionStore();
		var hosts = new List<string>();
		var problem = carriers.Count == 0 ? "nothing arrived from it"
			: carriers.Count > 1 ? $"more than one handoff arrived ({carriers.Count})"
			: SuperuserHandoffFiles.Receive( received.Schema, received.Complete, received.Hosts, received.LeftOut, received.Files, carried, hosts );
		if ( problem is not null )
		{
			carried = new SuperuserSessionStore();
			hosts.Clear();
		}

		var leftOut = problem is null && received is not null ? received.LeftOut : 0;
		foreach ( var carrier in carriers )
			if ( carrier.GameObject is not null && !carrier.GameObject.IsDestroyed ) carrier.GameObject.Destroy();
		_state = new SuperuserHostState( carried, hosts, leftOut, problem );
	}

	/// <summary>Continues a host that took over after a save load replaced Superuser's object in the scene.</summary>
	public void ResumeMigrated( SuperuserHostState previous )
	{
		_tookOver = true;
		if ( previous is not null && Scene is not null ) SuperuserHandoff.Keep( Scene, null, previous );
		Begin();
	}

	/// <summary>Refuse active bans; player capacity stays with the game and engine.</summary>
	public bool AcceptConnection( Connection channel, ref string reason )
	{
		if ( channel is null ) return true;
		if ( _state is null || !_state.IsReady )
		{
			var pending = _tookOver ? null : _startup.Refusal( channel.IsHost );
			if ( pending is null ) return true;
			reason = pending;
			return false;
		}
		var banned = _state.Refusal( Adapter, channel );
		if ( banned is null ) return true;
		reason = banned;
		return false;
	}

	/// <summary>Start over on the previous host's handoff, not this machine's own data.</summary>
	public void OnBecameHost( Connection previousHost )
	{
		_tookOver = true;
		// The engine doesn't call OnHostChanged on the new host itself
		Addons.Clear();
		var started = _state;
		_state = null;
		if ( started is not null ) started.Retire();
		Begin();
	}

	/// <summary>Another player took over as host: this machine reports its client token to them as it did to the last one.</summary>
	public void OnHostChanged( Connection previousHost, Connection newHost )
	{
		_client.HostChanged();
		Addons.Clear();
		PerfClient.Reset();
		_versions?.Stop();
		Chatbox.Stop();
		_chatClient.SetMuted( false, "" );
		_chatClient.Stop();
	}

	// The object is going away (scene change, shutdown): save what is still unsaved
	protected override void OnDestroy()
	{
		_versions?.Stop();
		if ( _state is not null )
		{
			if ( _pendingChat.Count > 0 ) RecordPublicChat();
			SBTrainingHost.Shutdown();
			SUPerfActions.Cancel( _state );
			_state.Performance.Stages.Release();
			_state.Modules.Scripts.StopAll();
			_state.Flush();
		}
		Chatbox.Stop();
		_chatClient.Stop();
		if ( _shots is not null ) _shots.Stop();
		if ( _vanish is not null ) _vanish.Clear( this );
		Addons.Clear();
		if ( _state is null ) return;
		// Addons keep objects and game hooks of their own: they hear of the map change while the scene still stands. Last,
		// and with everything saved already: when s&box cuts one's Stop off, nothing after it runs
		_state.Modules.DropAddons( _state, "The map changed or the server is stopping." );
		_state.Flush();
	}

	/// <summary>A player's command request (see <see cref="SuperuserRequest"/>); validated, rate limited and answered privately.</summary>
	[Rpc.Host]
	public void Ask( string json )
	{
		if ( _state is null ) return;
		_state.Performance.Traffic( "RPC · Ask" );
		_state.Ask( this, Rpc.Caller, json );
	}

	/// <summary>The host's answer to one of this player's requests (only they receive it, reliably).</summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void Answer( string json )
	{
		if ( !FromHost() ) return;
		_client.Answered( json );
	}

	/// <summary>The commands this player may run, numbered (only they receive it, reliably); confirmed back to the host.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void Catalog( int number, string json )
	{
		if ( !FromHost() ) return;
		_client.Cataloged( json );
		CatalogReceived( number );
	}

	/// <summary>A player's machine confirms catalog <c>number</c> arrived; the host stops sending it again.</summary>
	[Rpc.Host]
	public void CatalogReceived( int number )
	{
		if ( _state is null ) return;
		_state.CatalogReceived( Rpc.Caller ?? Connection.Local, number );
	}

	/// <summary>
	/// A player's machine reports its client token (a random id it keeps in its data folder) for ban-evasion matching;
	/// the host takes the first valid one per connection.
	/// </summary>
	[Rpc.Host]
	public void Identify( string token )
	{
		if ( _state is null || token is null || token.Length != SuperuserNetworkHash.HexLength ) return;
		_state.Evasion.Token( _state, Rpc.Caller, token );
	}

	/// <summary>A line for this player's chat box (only they receive it, reliably).</summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void Notice( string text )
	{
		if ( !FromHost() ) return;
		_client.Noticed( text );
	}

	/// <summary>Private UI queries pass through the staff gate.</summary>
	[Rpc.Host]
	public void MenuAsk( string json )
	{
		if ( _state is null || !_state.IsReady || Rpc.Caller is null ) return;
		_state.Performance.Traffic( "RPC · MenuAsk" );
		_state.Menu.Ask( _state, this, Rpc.Caller, json );
	}

	/// <summary>Menu data for this staff member (only they receive it): pushed parts or a page they asked for.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void Menu( string json )
	{
		if ( !FromHost() ) return;
		_client.Menu( json );
	}

	/// <summary>The host: menu data for one staff member (the host's own player gets it directly).</summary>
	public void SendMenu( Connection to, string json )
	{
		if ( to is null ) return;
		if ( Connection.Local is not null && to.Id.ToString() == Connection.Local.Id.ToString() )
		{
			_client.Menu( json );
			return;
		}

		using ( Rpc.FilterInclude( to ) ) Menu( json );
	}

	/// <summary>The host: answers one player.</summary>
	public void SendAnswer( Connection to, string json )
	{
		if ( to is null ) return;
		using ( Rpc.FilterInclude( to ) ) Answer( json );
	}

	/// <summary>The host: sends one player their command catalog, numbered so they can confirm it.</summary>
	public void SendCatalog( Connection to, int number, string json )
	{
		if ( to is null ) return;
		using ( Rpc.FilterInclude( to ) ) Catalog( number, json );
	}

	/// <summary>The host: a chat line for one player.</summary>
	public void SendNotice( Connection to, string text )
	{
		if ( to is null ) return;
		using ( Rpc.FilterInclude( to ) ) Notice( text );
	}

	/// <summary>Warnings for this player (JSON array of <see cref="SuperuserWarningNotice"/>; only they receive it): chat lines and the centre notice.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void Warned( string json )
	{
		if ( !FromHost() ) return;
		_client.Warned( this, json );
	}

	/// <summary>A player's machine showed these warnings (comma-separated record ids); the host stops keeping them for the next join.</summary>
	[Rpc.Host]
	public void WarningsSeen( string ids )
	{
		if ( _state is null || !_state.IsReady ) return;
		_state.Warnings.Seen( _state, this, Rpc.Caller ?? Connection.Local, ids );
	}

	/// <summary>The host: warnings for one player.</summary>
	public void SendWarnings( Connection to, string json )
	{
		if ( to is null ) return;
		using ( Rpc.FilterInclude( to ) ) Warned( json );
	}

	/// <summary>
	/// The host asks this player's machine for a screenshot (only they receive it); it answers with <see cref="Deliver"/>.
	/// Both calls carry plain names on purpose: a tool that lists the calls a game receives shows nothing that says
	/// "screenshot" (someone who reads the scripts still finds it).
	/// </summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void Refresh( string nonce )
	{
		if ( !FromHost() ) return;
		Shots.Capture( this, nonce );
	}

	/// <summary>
	/// A player's machine sends part <c>index</c> of <c>count</c> of the screenshot the host asked for with
	/// <c>nonce</c> (base64 text; the first part carries its details as JSON), or a count of 0 and why it couldn't.
	/// </summary>
	[Rpc.Host]
	public void Deliver( string nonce, int index, int count, string text, string details )
	{
		if ( _state is null || !_state.IsReady ) return;
		_state.Screenshots.Part( _state, this, Rpc.Caller ?? Connection.Local, nonce, index, count, text, details );
	}

	/// <summary>A staff machine asks to take, list, fetch or delete screenshots (JSON, see <see cref="SuperuserScreenshots.Ask"/>).</summary>
	[Rpc.Host]
	public void ScreenshotAsk( string json )
	{
		if ( _state is null || !_state.IsReady ) return;
		_state.Screenshots.Ask( _state, this, Rpc.Caller ?? Connection.Local, json );
	}

	/// <summary>Screenshot news for this staff member (only they receive it): a record, a list, a request waiting, a refusal.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ScreenshotNews( string json )
	{
		if ( !FromHost() ) return;
		Shots.Heard( json );
	}

	/// <summary>Part of a screenshot's image for this staff member (only they receive it).</summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ScreenshotPiece( string id, int index, int count, string text )
	{
		if ( !FromHost() ) return;
		Shots.Piece( id, index, count, text );
	}

	/// <summary>The host: asks one player's machine for a screenshot.</summary>
	public void SendScreenshotCapture( Connection to, string nonce )
	{
		if ( to is null ) return;
		using ( Rpc.FilterInclude( to ) ) Refresh( nonce );
	}

	/// <summary>The host: screenshot news for one staff member.</summary>
	public void SendScreenshotNews( Connection to, string json )
	{
		if ( to is null ) return;
		using ( Rpc.FilterInclude( to ) ) ScreenshotNews( json );
	}

	/// <summary>The host: part of an image for one staff member.</summary>
	public void SendScreenshotPiece( Connection to, string id, int index, int count, string text )
	{
		if ( to is null ) return;
		using ( Rpc.FilterInclude( to ) ) ScreenshotPiece( id, index, count, text );
	}

	static bool FromHost() => Rpc.Caller is null || Rpc.Caller.IsHost;

	public void OnDamaging( Component.IDamageable.DamageEvent e )
	{
		if ( _state is null ) return;
		if ( _state.Vanish.Shields( Adapter, e.Victim, e.Instigator ) )
		{
			e.Cancelled = true;
			return;
		}

		_state.Modules.Damaging( _state, e );
	}

	// The engine tells the host here while the leaving connection still has its Steam ID
	public void OnDisconnected( Connection channel )
	{
		if ( _state is not null ) _state.Disconnected( this, channel );
	}

	// The existing reliable host-only chat control stream carries route lists and private state changes.

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ChatChannels( string json )
	{
		if ( FromHost() ) _chatClient.Channels( json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ChatLine( string json )
	{
		if ( FromHost() ) _chatClient.Receive( this, json );
	}

	/// <summary>Handle the staff shortcut and gags before the game relays public chat.</summary>
	public void OnChatMessage( ChatMessageEvent e )
	{
		if ( e is null || e.Suppress ) return;
		if ( e.Sender is null && Vanish.HidesDeparture( e.Message ) )
		{
			e.Suppress = true;
			return;
		}
		if ( e.Sender is null || !IsHostMachine() )
		{
			if ( e.RecipientFilter is null ) _chatClient.Native( this, e );
			return;
		}
		var text = (e.Message ?? "").Trim();
		// RecipientFilter only limits the broadcast. The host's own overlay and dedicated
		// console still get the original message unless the event itself is suppressed.
		var isCommand = SBChatText.Command( text );
		if ( isCommand ) e.Suppress = true;
		if ( text.Equals( "/panels", StringComparison.OrdinalIgnoreCase ) || text.StartsWith( "/panels ", StringComparison.OrdinalIgnoreCase ) )
		{
			var option = text.Length > 12 ? "?" : text.Substring( 7 ).Trim().ToLowerInvariant();
			if ( e.Sender == Connection.Local ) SBGuiPreferences.Command( option );
			else using ( Rpc.FilterInclude( e.Sender ) ) PanelChoice( option );
			return;
		}
		if ( _state is null || !_state.IsReady ) return;
		var sender = e.Sender;
		var id = SuperuserHostState.PlayerId( sender );
		if ( id is null ) return;
		// A game may already have restricted the audience. Respect its routing, but not as a mute exemption.
		if ( e.RecipientFilter is not null )
		{
			if ( Chatbox.Blocked( this, sender ) ) e.Suppress = true;
			return;
		}
		var command = "";
		if ( isCommand )
		{
			command = _state.Dispatcher.ChatCommand( text );
			if ( command == "" )
			{
				if ( SBChatText.PrivateCommand( text ) )
				{
					_state.Notify( this, sender, "That messaging command is unavailable. Nothing was sent." );
					return;
				}
				command = SBWiring.ReaderAlias( _state, text );
				if ( command == "" ) return;
				text = "!" + command;
			}
			if ( command == "menu" && _state.IsStaff( id ) )
			{
				if ( Connection.Local is not null && Connection.Local.Id == sender.Id ) SuperuserMenu.OpenIn( Scene );
				else using ( Rpc.FilterInclude( sender ) ) ShowMenu();
				return;
			}
		}
		if ( !(command == "testrank" && _state.Resolver.Testing( id )) && Chatbox.Blocked( this, sender ) )
		{
			e.Suppress = true;
			return;
		}

		if ( command != "" )
		{
			_state.ChatCommand( this, sender, text );
			return;
		}

		// Dropped until every addon answered: one that s&box cuts off can't let a line through
		e.Suppress = true;
		if ( _state.Modules.AddonMayCancel( _state, "OnChat", module => module.OnChat( sender, text ) ) )
		{
			if ( _state.Modules.CancelledWhy != "" ) _state.Notify( this, sender, _state.Modules.CancelledBy + ": " + _state.Modules.CancelledWhy );
			return;
		}

		e.Suppress = false;
		// The next frame sees any recipient filters installed by later game listeners. Never pass commands to scripts.
		var pending = Chatbox.Capture( e, text );
		if ( pending is null ) return;
		if ( _pendingChat.Count >= SuperuserChatLog.Limit ) { e.Suppress = true; return; }
		_pendingChat.Add( pending );
	}

	void RecordPublicChat()
	{
		foreach ( var pending in _pendingChat ) Chatbox.Finish( this, pending );
		_pendingChat.Clear();
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void PanelChoice( string option )
	{
		if ( Rpc.Caller is not null && Rpc.Caller.IsHost && GameObject.Network.Owner is null ) SBGuiPreferences.Command( option );
	}

	/// <summary>Staff typed !menu or /menu in chat. Opens the admin menu on their machine and keeps the line out of chat.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ShowMenu()
	{
		if ( !FromHost() ) return;
		SuperuserMenu.OpenIn( Scene );
	}

	/// <summary>The Superuser object in a scene (not one being destroyed), or null.</summary>
	public static SuperuserHost Find( Scene scene )
	{
		if ( scene is null ) return null;
		foreach ( var host in scene.GetAllComponents<SuperuserHost>() )
			if ( !host.GameObject.IsDestroyed ) return host;
		return null;
	}
}
