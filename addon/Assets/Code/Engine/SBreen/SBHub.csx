/// <summary>Private request/response transport. Only the public scoreboard specification is synchronized.
/// Source, editor results, publishing and diagnostics never use a broadcast without a recipient filter.</summary>
public sealed class SBHub : Component, Component.INetworkListener
{
	[Sync( SyncFlags.FromHost )] public string Board { get; set; } = "";
	public const int Chunk = 6000;
	// A project response includes both the joined source and the individual files.
	// Each UTF-16 unit can expand to a six-character JSON escape.
	public const int MaxParts = (SBCompiler.MaximumBytes * 12 + 8192 + Chunk - 1) / Chunk;
	public SBClient Client { get; private set; } = new SBClient();
	public SBRecordClient Records { get; private set; } = new SBRecordClient();
	public SBPageDelivery Pages { get; private set; } = new SBPageDelivery();
	public SBWebAccess Web { get; private set; } = new SBWebAccess();
	public SBDocumentEdit Edits { get; private set; } = new SBDocumentEdit();
	SBEvidenceTransfer _evidence;
	public Dictionary<Guid, SBAssetClient> Browsers = new Dictionary<Guid, SBAssetClient>();
	[Sync( SyncFlags.FromHost )] public int CatalogVersion { get; set; }
	public SBHud Hud { get; private set; } = new SBHud();
	public SBSessionHud Session { get; private set; } = new SBSessionHud();
	public SBGuiClient Gui { get; private set; } = new SBGuiClient();
	public SBPublicSamples PublicSamples;
	public SBDesignDelivery Documents = new SBDesignDelivery();
	public SBSyncClient Sync { get; private set; } = new SBSyncClient();
	public SBMenuService Menus { get; private set; } = new SBMenuService();
	public Dictionary<Guid, SBPicker> Picks = new Dictionary<Guid, SBPicker>();
	SBPickView _view;
	float _expire;

	void Clear()
	{
		Client.Cancel();
		Records.Clear();
		Pages.Clear();
		Web = new SBWebAccess();
		Edits = new SBDocumentEdit();
		_pulses = null;
		_samples.Clear();
		_evidence = null;
		_archive = null;
		SBPreview.Reset();
		Browsers.Clear();
		_request = null;
		Picks.Clear();
		if ( _view is not null ) _view.Clear();
		_view = null;
		Hud.Reset();
		Session.Reset();
		Gui.Stop();
		PublicSamples = null;
		Documents = new SBDesignDelivery();
		Sync.Clear();
		Menus.Reset();
	}

	// Host-to-client packets count only from the host, on the host's own service object.
	bool FromHost() => Rpc.Caller is not null && Rpc.Caller.IsHost && GameObject.Network.Owner is null;

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void GuiPart( string module, Guid version, int index, int count, string data )
	{
		if ( FromHost() ) Gui.Part( this, module, version, index, count, data );
	}

	[Rpc.Host( NetFlags.Reliable )]
	public void DesignInput( string module, Guid version, int index, int count, string piece ) =>
		SBDocumentStore.Receive( this, Rpc.Caller, module, version, index, count, piece );

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void DesignPart( string module, Guid version, int index, int count, string piece )
	{
		if ( FromHost() ) Gui.DesignPart( module, version, index, count, piece );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void PublicPart( string module, Guid version, string packet )
	{
		if ( FromHost() ) ApplyPublic( module, version, packet );
	}

	[Rpc.Host]
	public void PublicBaseline( string module, Guid version ) => SBPublicValues.Baseline( this, Rpc.Caller, module, version );

	public void ApplyPublic( string module, Guid version, string packet )
	{
		var app = Gui.Find( module );
		if ( app is null || app.Version != version ) return;
		if ( app.Reader.Receive( version, packet ) ) app.State.Revision++;
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void GuiReview( Guid ticket, string module, string command, string arguments )
	{
		if ( FromHost() ) SBGuiReview.Show( this, ticket, module, command, arguments );
	}

	[Rpc.Host( NetFlags.Reliable )]
	public void GuiConfirm( Guid ticket, bool run ) => SuperuserCommandRunner.ConfirmModule( this, Rpc.Caller, ticket, run );

	[Rpc.Host( NetFlags.Reliable )]
	public void GuiInput( string module, Guid version, string surface, string kind, string topic, string value ) =>
		SBGuiHost.Receive( this, Rpc.Caller, module, version, surface, kind, topic, value );

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ReceiveSync( string module, string packet )
	{
		if ( FromHost() ) Sync.Receive( module, packet );
	}

	[Rpc.Host( NetFlags.Reliable )]
	public void GameRequest( string module, int slot, Guid token, GameObject target ) => Menus.Request( this, Rpc.Caller, module, slot, token, target );

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void GameReply( string module, string data, GameObject target )
	{
		if ( FromHost() ) Menus.Receive( this, module, data, target );
	}

	protected override void OnDestroy() => Clear();
	public void OnHostChanged( Connection previousHost, Connection newHost ) => Clear();
	protected override void OnPreRender()
	{
		if ( _view is not null ) _view.Draw();
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ShowHud( string module, string kind, string title, string text, int seconds, int value, Guid subject )
	{
		if ( Rpc.Caller is null || Rpc.Caller.IsHost ) Hud.Receive( this, module, kind, title, text, seconds, value, subject );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void EvidenceTable( string permission, string title, string columns, string rows ) => SBEvidencePanel.Show( Scene, permission, title, columns, rows );

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ShowPlayerLogs( string target )
	{
		if ( Rpc.Caller is null || Rpc.Caller.IsHost ) SBLogLink.Show( Scene, target );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void SessionInfo( string module, string title, string people, string actions, float elapsed )
	{
		if ( Rpc.Caller is null || Rpc.Caller.IsHost ) Session.Receive( this, module, title, people, actions, elapsed );
	}

	public void SetPicker( Guid key, int count, float height, string points )
	{
		_view ??= Scene.GetSystem<SBPickView>();
		_view.Set( this, key, count, height, points );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void PreviewPick( Guid key, int count, float height, string points )
	{
		if ( Rpc.Caller is null || Rpc.Caller.IsHost ) SetPicker( key, count, height, points );
	}

	SBPeerPulse _pulses;
	readonly Dictionary<Guid, SBPacketSamples> _samples = new Dictionary<Guid, SBPacketSamples>();

	public double Loss( Connection target )
	{
		if ( !Networking.IsHost || !target.IsActive || GameObject.Network.Owner is not null ) return -1;
		if ( !_samples.ContainsKey( target.Id ) ) _samples[target.Id] = new SBPacketSamples();
		return _samples[target.Id].Read( this, target );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Unreliable )]
	public void PacketProbe( Guid ticket )
	{
		if ( !Networking.IsHost && Rpc.Caller is not null && Rpc.Caller.IsHost && GameObject.Network.Owner is null && ticket != Guid.Empty ) PacketReply( ticket );
	}

	[Rpc.Host( NetFlags.Unreliable )]
	public void PacketReply( Guid ticket )
	{
		var peer = Rpc.Caller;
		if ( Networking.IsHost && peer is not null && peer.IsActive && _samples.ContainsKey( peer.Id ) ) _samples[peer.Id].Reply( ticket );
	}

	public bool SendPulse( SBInstance script, Connection player, double timeout )
	{
		_pulses ??= new SBPeerPulse();
		var ticket = _pulses.Begin( script, player, timeout );
		if ( ticket == Guid.Empty ) return false;
		using ( Rpc.FilterInclude( player ) ) PulseChallenge( ticket );
		return true;
	}

	public void ForgetPulses( SBInstance script ) => _pulses?.ForgetListener( script );
	public void OnDisconnected( Connection player )
	{
		_pulses?.Disconnect( player );
		_samples.Remove( player.Id );
		Pages.Disconnect( player );
		Menus.Disconnect( player );
		Gui.Reviews.Remove( player.Id );
		PublicSamples?.Disconnect( player.Id );
		if ( SuperuserHost.IsHostMachine() )
		{
			var state = SuperuserHost.Find( Scene )?.State;
			if ( state is not null && state.IsReady )
				foreach ( var script in state.Modules.Scripts.Active ) script.Public?.Disconnect( player.Id );
		}
	}

	[Rpc.Host( NetFlags.Reliable )]
	public void EditDocument( int id, string key, string text ) => Edits.Save( this, Rpc.Caller, id, key, text );

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void DocumentEdited( int id, bool ok, string message )
	{
		if ( Rpc.Caller is not null && Rpc.Caller.IsHost && GameObject.Network.Owner is null ) Edits.Answer( id, ok, message );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void OfferPage( string token, string packet )
	{
		if ( Rpc.Caller is not null && Rpc.Caller.IsHost ) Pages.Receive( this, token, packet );
	}

	[Rpc.Host( NetFlags.Reliable )]
	public void RequestPage( string token, int index ) => Pages.Fetch( this, Rpc.Caller, token, index );

	[Rpc.Host( NetFlags.Reliable )]
	public void CheckSite( Guid ticket, string domain ) => Web.Check( this, Rpc.Caller, ticket, domain );

	[Rpc.Host( NetFlags.Reliable )]
	public void InspectSite( Guid ticket, string domain ) => Web.CheckDraft( this, Rpc.Caller, ticket, domain );

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void DraftSiteResult( Guid ticket, bool allowed, bool manage )
	{
		if ( Rpc.Caller is not null && Rpc.Caller.IsHost && GameObject.Network.Owner is null ) Web.DraftResult( ticket, allowed, manage );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void SiteResult( Guid ticket, bool allowed )
	{
		if ( Rpc.Caller is not null && Rpc.Caller.IsHost && GameObject.Network.Owner is null ) Web.Receive( ticket, allowed );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void PageResult( string token, int index, string text, string format )
	{
		if ( Rpc.Caller is not null && Rpc.Caller.IsHost && GameObject.Network.Owner is null ) Pages.Deliver( token, index, text, format );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void PulseChallenge( Guid ticket )
	{
		if ( Networking.IsHost || Rpc.Caller is not null && !Rpc.Caller.IsHost || GameObject.Network.Owner is not null || ticket == Guid.Empty ) return;
		PulseReply( ticket );
	}

	[Rpc.Host( NetFlags.Reliable )]
	public void PulseReply( Guid ticket )
	{
		if ( _pulses is null || !Networking.IsHost || GameObject.Network.Owner is not null ) return;
		_pulses.Receive( Rpc.Caller, ticket );
	}

	[Rpc.Host( NetFlags.Reliable )]
	public void ModuleMessage( string module, string topic, int value )
	{
		if ( !SuperuserHost.IsHostMachine() || Rpc.Caller is null || !SBParser.IsId( module ) || !SBParser.IsId( topic )
			|| value < -32768 || value > 32767 || GameObject.Network.Owner is not null ) return;
		var host = SuperuserHost.Find( Scene );
		if ( host is null || host.State is null || !host.State.IsReady || !host.State.SpendRequest( Rpc.Caller ) ) return;
		foreach ( var script in host.State.Modules.Scripts.Active )
		{
			if ( script.Failed || script.Program.Id != module || script.Evidence is null ) continue;
			script.Evidence.Post( Rpc.Caller, topic, value );
			return;
		}
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void EvidencePart( Guid ticket, int index, int count, string piece )
	{
		if ( Rpc.Caller is not null && !Rpc.Caller.IsHost ) return;
		_evidence ??= new SBEvidenceTransfer();
		_evidence.Receive( Scene, ticket, index, count, piece );
	}

	SBArchiveTransfer _archive;
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ArchivePart( Guid ticket, int index, int count, string piece )
	{
		if ( Rpc.Caller is not null && !Rpc.Caller.IsHost ) return;
		_archive ??= new SBArchiveTransfer();
		_archive.Receive( Scene, ticket, index, count, piece );
	}

	[Rpc.Host( NetFlags.Reliable )]
	public void PickPoint( Guid key, int action ) => ClickPoint( Rpc.Caller, key, action );

	public void ClickPoint( Connection caller, Guid key, int action )
	{
		if ( !SuperuserHost.IsHostMachine() || caller is null || !Picks.ContainsKey( caller.Id ) ) return;
		var host = SuperuserHost.Find( Scene );
		if ( host is null || host.State is null || action != 0 && !host.State.SpendRequest( caller ) ) return;
		Picks[caller.Id].Click( this, key, action );
	}
	string _sender;
	string _operation;
	int _serial;
	int _next;
	int _parts;
	double _expires;
	StringBuilder _request;

	// Chunks cross RPC boundaries independently. Never split a UTF-16 surrogate pair between them.
	public static List<string> Pieces( string json )
	{
		var parts = new List<string>();
		var start = 0;
		while ( start < json.Length )
		{
			var end = Math.Min( start + Chunk, json.Length );
			if ( end < json.Length && char.IsHighSurrogate( json[end - 1] ) ) end--;
			parts.Add( json.Substring( start, end - start ) );
			start = end;
		}
		return parts;
	}

	public static SBHub Find()
	{
		if ( Game.ActiveScene is null ) return null;
		foreach ( var hub in Game.ActiveScene.GetAllComponents<SBHub>() )
			if ( !hub.GameObject.IsDestroyed && (!Networking.IsActive || hub.GameObject.Network.Owner is null) ) return hub;
		return null;
	}

	public static SBHub Ensure( SuperuserHost host )
	{
		var net = Find();
		if ( net is not null ) return net;
		var go = host.Scene.CreateObject( true );
		go.Name = "Superuser module service";
		go.Flags = go.Flags | GameObjectFlags.NotSaved;
		Superuser.Own( go );
		net = go.Components.Create<SBHub>();
		if ( Networking.IsActive ) go.NetworkSpawn( true, null );
		return net;
	}

	public void Publish( SuperuserHostState state ) => Board = SBScoreboard.Specification( state );

	protected override void OnUpdate()
	{
		if ( SuperuserHost.IsHostMachine() ) Documents.Tick( RealTime.NowDouble );
		// A solo host can open the game to other players after the service was created.
		if ( Networking.IsActive && Networking.IsHost && !GameObject.Network.Active ) GameObject.NetworkSpawn( true, null );
		if ( SuperuserHost.HasLocalPlayer() )
		{
			Client.Tick();
			Session.Frame( this );
		}
		Gui.Tick( this );
		Menus.Frame( this );
		Records.Tick();
		Pages.Tick( this );
		_pulses?.Tick( this );
		_archive?.Tick();
		if ( Picks.Count > 0 && RealTime.Now >= _expire )
		{
			_expire = RealTime.Now + 1f;
			SBPicker.Expire( this, "" );
		}
		if ( _request is not null && RealTime.NowDouble > _expires ) _request = null;
	}

	public const string Throttled = "Too many requests. Try again shortly.";
	public const string Transferring = "Another transfer is in progress.";

	static bool Allows( SuperuserHostState state, string actor, string op )
	{
		if ( actor is null || state is null || !state.IsReady || state.Resolver is null ) return false;
		if ( state.Resolver.RankGroup( actor ) == SuperuserGroup.OwnerId ) return true;
		return op == "inspect" && (state.Has( actor, SuperuserPermissions.ModulesView ) || state.Has( actor, SuperuserPermissions.ModulesManage ));
	}

	// Searching while typing must never consume a token needed by Save or a command.
	readonly SuperuserRateLimiter _inventoryRequests = new SuperuserRateLimiter( 8, 4 );

	[Rpc.Host( NetFlags.Reliable )]
	public void Ask( string op, int serial, int index, int count, string piece )
	{
		var host = SuperuserHost.Find( Scene );
		var sender = Rpc.Caller;
		if ( !SuperuserHost.IsHostMachine() || host is null || sender is null || op is null || op.Length > 32 || piece is null || piece.Length > Chunk || count < 1 || count > MaxParts || index < 0 || index >= count ) return;
		var actor = SuperuserHostState.PlayerId( sender );
		var state = host.State;
		if ( !Allows( state, actor, op ) ) return;
		if ( op == "sharing" && (count != 1 || piece.Length > 1024) ) return;
		if ( index == 0 )
		{
			// Only people allowed to use Studio get here. Without an answer their client waits for a reply that never comes.
			var allowed = op == "inventory" ? _inventoryRequests.Allow( actor, RealTime.NowDouble, 1 ) : state.SpendRequest( sender );
			if ( !allowed ) { Respond( sender, serial, Failure( Throttled ) ); return; }
			if ( _request is not null && RealTime.NowDouble <= _expires ) { Respond( sender, serial, Failure( Transferring ) ); return; }
			_sender = actor;
			_operation = op;
			_serial = serial;
			_next = 0;
			_parts = count;
			_expires = RealTime.NowDouble + 8.0;
			_request = new StringBuilder();
		}
		if ( _request is null || _sender != actor || _serial != serial || _operation != op || _parts != count || index != _next ) return;
		_request.Append( piece );
		_next++;
		if ( _next != count ) return;
		var json = _request.ToString();
		_request = null;
		try
		{
			if ( op == "save" || op == "registry.list" || op == "registry.history" || op == "registry.get" || op == "registry.publish" || op == "registry.rate"
 				|| op == "registry.visit" || op == "registry.stats" || op == "registry.subscribe"
 				|| op == "registry.reviews" || op == "registry.review" || op == "registry.helpful" || op == "registry.mod" || op == "registry.install" )
			{
				if ( state.IsMigrated ) throw new Exception( "Registry access requires the original host." );
				System.Action<string> answer = text =>
				{
					if ( GameObject.IsDestroyed || !Allows( host.State, actor, op ) || host.State.IsMigrated || host.State.FindPlayer( actor ) != sender ) return;
					Respond( sender, serial, text );
				};
				if ( op == "registry.subscribe" || op == "registry.install" || op == "save" ) state.Modules.Scripts.Subscriptions.Change( host, actor, op, json, answer );
				else SBRegistryHost.Request( op, json, actor, answer );
				return;
			}
			if ( op == "sharing" )
			{
				var input = SuperuserJson.Parse( json );
				SuperuserJson.Fields( input, "action,key", "sharing" );
				Respond( sender, serial, SBPublicSharing.Request( host, sender, Get( input, "action", 5 ), Get( input, "key", 129 ) ).ToJsonString() );
				return;
			}
			Respond( sender, serial, Handle( host, actor, op, json ) );
		}
		catch ( Exception e ) { Respond( sender, serial, Failure( e.Message ) ); }
	}

	// Separate from the owner-only Studio transfer. Each request is one bounded message, each reply private.
	[Rpc.Host( NetFlags.Reliable )]
	public void BrowseAssets( Guid ticket, string key, string query, string tab, string batch, bool manual )
	{
		var caller = Rpc.Caller;
		if ( !SuperuserHost.IsHostMachine() || caller is null || !SuperuserKey.IsValid( key ) || !SBParser.IsId( tab )
			|| query is null || query.Length > 256 || batch is null || batch.Length > Chunk ) return;
		var host = SuperuserHost.Find( Scene );
		if ( host is null || host.State is null || !host.State.IsReady || host.State.Resolver is null ) return;
		string text;
		try { text = host.State.Settings.Assets.Read( host.State, caller, key, query, tab, batch, manual ); }
		catch ( Exception e ) { text = Failure( SBChatText.Clean( e.Message, 256 ) ); }
		var parts = Pieces( text );
		if ( parts.Count > MaxParts ) parts = Pieces( Failure( "Picker response exceeds the transfer limit." ) );
		using ( Rpc.FilterInclude( caller ) )
			for ( int i = 0; i < parts.Count; i++ ) AssetResults( ticket, i, parts.Count, parts[i] );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void AssetResults( Guid ticket, int index, int count, string piece )
	{
		if ( (Rpc.Caller is null || Rpc.Caller.IsHost) && Browsers.ContainsKey( ticket ) )
			Browsers[ticket].Receive( index, count, piece );
	}

	[Rpc.Host( NetFlags.Reliable )]
	public void AskSnapshot( Guid ticket, string module, string table, string subject ) => Records.ReadSnapshot( this, Rpc.Caller, ticket, module, table, subject );

	[Rpc.Host( NetFlags.Reliable )]
	public void AskStats( Guid ticket, string module, int index, int count, string piece ) => Records.Ask( this, Rpc.Caller, ticket, module, index, count, piece, true );

	[Rpc.Host( NetFlags.Reliable )]
	public void AskLayouts( Guid ticket, string module, int index, int count, string piece ) => Records.Ask( this, Rpc.Caller, ticket, module, index, count, piece, false, true );

	[Rpc.Host( NetFlags.Reliable )]
	public void AskRecords( Guid ticket, string module, int index, int count, string piece )
	{
		Records.Ask( this, Rpc.Caller, ticket, module, index, count, piece );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void RecordReply( Guid ticket, int index, int count, string piece )
	{
		if ( Rpc.Caller is null || Rpc.Caller.IsHost ) Records.Receive( ticket, index, count, piece );
	}

	public static string Failure( string error )
	{
		var row = new JsonObject();
		row["ok"] = JsonValue.Create( false );
		row["error"] = JsonValue.Create( error.Length > 512 ? error.Substring( 0, 512 ) : error );
		return row.ToJsonString();
	}

	static string Get( JsonObject obj, string key, int limit ) => obj.ContainsKey( key ) ? SuperuserJson.Text( obj, key, limit, "sBreen" ) : "";

	static JsonArray Projects( SuperuserHostState state, string id, bool index, bool viewer )
	{
		var rows = new JsonArray();
		var catalog = state.Modules.Scripts.Projects;
		foreach ( var key in catalog.Keys )
		{
			if ( id != "" && key != id || viewer && !catalog[key].Registry ) continue;
			var row = catalog[key].Export( index );
			row["enabled"] = JsonValue.Create( state.Data.Modules.IsEnabled( key ) );
			rows.Add( row );
		}
		return rows;
	}

	static string Handle( SuperuserHost host, string actor, string op, string json )
	{
		var state = host.State;
		if ( !Allows( state, actor, op ) ) throw new Exception( "Owner access required." );
		var input = SuperuserJson.Parse( json );
		if ( op == "inventory" ) return SBStudioInventory.Read( host, actor, input );
		var id = Get( input, "id", 48 );
		var result = new JsonObject();
		result["ok"] = JsonValue.Create( true );
		var runtime = state.Modules.Scripts;
		if ( op == "inspect" || op == "projects" )
		{
			if ( op == "inspect" && !SuperuserKey.IsValid( id ) ) throw new Exception( "Select a module first." );
			var viewer = op == "inspect" && state.Resolver.RankGroup( actor ) != SuperuserGroup.OwnerId;
			var index = id == "" || input.ContainsKey( "index" ) && input["index"].GetValue<bool>();
			result["projects"] = Projects( state, id, index, viewer );
			if ( op == "projects" && index )
			{
				result["publicCatalog"] = JsonValue.Create( !SBRegistryHost.Configured() );
				var inventory = SBAddons.Get( host, true );
				result["pins"] = SuperuserJson.TextArray( inventory.Pins );
				result["features"] = SuperuserJson.TextArray( inventory.ActiveFeatures() );
			}
		}
		else if ( op == "console" ) result["lines"] = runtime.Console( id );
		else if ( op == "disable" )
		{
			runtime.Previous( id, Get( input, "hash", 64 ) );
			if ( state.IsMigrated ) throw new Exception( "Only the original host can change modules." );
			var change = state.Modules.Toggle( state, host, actor, id, false );
			if ( change.Outcome != "success" ) throw new Exception( change.Message );
		}
		else if ( op == "remove" )
		{
			runtime.Remove( state, host, id, Get( input, "hash", 64 ) );
			result["id"] = JsonValue.Create( id );
			state.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, actor, state.Who( actor ), "sbreen.remove", id, new List<string>(), "success", "[sBreen: " + id + "] remove" );
		}
		else throw new Exception( "Unknown Studio operation." );
		return result.ToJsonString();
	}

	void Respond( Connection to, int serial, string text )
	{
		if ( string.IsNullOrEmpty( text ) || text.Length > Chunk * MaxParts ) text = Failure( "Response exceeds the transfer limit." );
		var parts = Pieces( text );
		if ( parts.Count > MaxParts ) parts = Pieces( Failure( "Response exceeds the transfer limit." ) );
		using ( Rpc.FilterInclude( to ) )
			for ( int i = 0; i < parts.Count; i++ ) Reply( serial, i, parts.Count, parts[i] );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void Reply( int serial, int index, int count, string text )
	{
		if ( Rpc.Caller is null || Rpc.Caller.IsHost ) Client.Receive( serial, index, count, text );
	}
}
