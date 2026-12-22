/// <summary>
/// Owner RPCs are authorized by SBHub before entry and before delivery. Only the host reads the private
/// FileSystem.Data config. A paired device uses a separate instance, never the host session or its install cache.
/// </summary>
public sealed class SBRegistryHost
{
	public const string DefaultUrl = "https://api.chomnr.com/sbox/superuser";
	const string OriginalUrl = "https://sbox-superuser-server.pointless-ai-business.workers.dev";
	const string Config = "superuser/private/registry.cfg";
	static readonly List<SBRegistryHost> Sessions = new List<SBRegistryHost>();
	SuperuserRemoteNativeText _text = new SuperuserRemoteNativeText();
	string _url = "";
	string _author = "";
	SBRegistryWire _active;
	string _activeKey;
	SuperuserRemoteLink _link;
	List<System.Action<string>> _waiting;
	double _retryAt;
	string _deviceViewer;
	public bool SignInRequired { get; private set; }

	public static bool Paused() => Sessions.Count != 0 && RealTime.NowDouble < Sessions[0]._retryAt;

	string Pause( bool steam )
	{
		_verified.Clear();
		var seconds = steam ? 15 : 60;
		_retryAt = RealTime.NowDouble + seconds;
		return SBRegistryWire.Unavailable( seconds, steam );
	}

	// Dedicated servers have no local Steam user. Signed interactive requests still require a real viewer.
	static bool HostIdentified() => Networking.IsDedicatedServer || SBRegistryWire.Identified( Game.SteamId.ToString() );

	static SBRegistryHost Session()
	{
		if ( Sessions.Count == 0 ) Sessions.Add( new SBRegistryHost() );
		return Sessions[0];
	}

	public static string Hash( string source ) => SBRegistryWire.Hash( Session()._text, source );
	public static bool Busy() => Session()._active is not null;
	public static bool Configured() => FileSystem.Data.FileExists( Config );
	public static bool PublicCatalog() => Session()._author == "";

	public static string Origin()
	{
		var session = Session();
		try { session.Configure(); }
		catch ( Exception ) { throw new Exception( "Check the host's private registry configuration." ); }
		// Preserve opted-in subscriptions across the first-party hostname change only.
		return Hash( (session._url == DefaultUrl ? OriginalUrl : session._url) + ":" + session._author );
	}

	static string Error( string message ) => SBHub.Failure( message );

	// Re-read on a user request so a host can provision or rotate credentials without restarting.
	// Parse failures never leave this boundary: even a malformed JSON exception can include private text.
	void Configure()
	{
		// A missing file selects the public catalog. Never redirect a broken mirror or retry a refused key publicly.
		if ( !Configured() ) { Connect( DefaultUrl, "" ); return; }
		var config = SuperuserJson.Parse( FileSystem.Data.ReadAllText( Config ) );
		var url = DefaultUrl;
		if ( config["url"] is not null ) url = SuperuserRemoteAddress.Tidy( SuperuserJson.Text( config, "url", 200, "registry" ) );
		if ( url == OriginalUrl ) url = DefaultUrl;
		var key = SuperuserJson.Text( config, "key", 128, "registry" );
		if ( !url.StartsWith( "https://" ) || SuperuserRemoteAddress.KeyProblem( key ) is not null ) throw new Exception( "Invalid config." );
		Connect( url, key );
	}

	void Connect( string url, string key )
	{
		var author = key == "" ? "" : SBRegistryWire.Hash( _text, key );
		if ( _url == url && _author == author && _link is not null ) return;
		if ( _active is not null ) throw new Exception( "Registry changed during a request." );
		_verified.Clear();
		_url = url;
		_author = author;
		_link = new SuperuserRemoteLink( url, key == "" ? null : _text.Utf8( key ) );
	}

	// Independent queue for signed searches. No publication state, callbacks or credentials cross the wire.
	public static SBRegistryHost Transport()
	{
		var transport = new SBRegistryHost();
		transport.Configure();
		if ( transport._author == "" ) throw new Exception( "This service requires a Registry account." );
		return transport;
	}

	public SuperuserRemoteLink Link => _link;
	public string Selector => _author.Substring( 0, 16 );

	// A device never reads registry.cfg, enters Sessions, or accepts a viewer from an RPC.
	public static SBRegistryHost Device( string viewer, string key )
	{
		if ( !SuperuserHost.HasLocalPlayer() || viewer != Game.SteamId.ToString() || !SBRegistryWire.Identified( viewer ) || !SBRegistryWire.Digest( key ) )
			throw new Exception( "Invalid Steam session." );
		var device = new SBRegistryHost();
		device._deviceViewer = viewer;
		device.Connect( DefaultUrl, key );
		return device;
	}

	public void DeviceRequest( string op, string json, System.Action<string> callback )
	{
		if ( _deviceViewer is null || _deviceViewer != Game.SteamId.ToString() || SignInRequired || op == "registry.subscribe" || op == "registry.install" )
		{
			callback( Error( "Steam session changed. Reopen the Registry." ) );
			return;
		}
		Begin( op, json, _deviceViewer, callback );
	}

	public void TickDevice()
	{
		if ( _deviceViewer is not null ) Pump();
	}

	public void CancelDevice()
	{
		if ( _deviceViewer is null ) return;
		_link.Clear();
		_active = null;
		_activeKey = null;
		_waiting = null;
	}

	public static void Request( string op, string json, string viewer, System.Action<string> callback )
	{
		if ( !SuperuserHost.IsHostMachine() ) { callback( Error( "The registry is host-only." ) ); return; }
		Session().Begin( op, json, viewer, callback );
	}

	void Begin( string op, string json, string viewer, System.Action<string> callback )
	{
		var remaining = _retryAt - RealTime.NowDouble;
		if ( remaining > 0 ) { callback( SBRegistryWire.Unavailable( (int)Math.Ceiling( remaining ), false ) ); return; }
		var publishing = op == "registry.publish";
		var write = publishing || op == "registry.mod" || op == "registry.rate" || op == "registry.subscribe" || op == "registry.review" || op == "registry.helpful";
		if ( _active is null && _deviceViewer is null )
		{
			try { Configure(); }
			catch ( Exception )
			{
				_verified.Clear();
				_link = null;
				_author = "";
				callback( Error( "Invalid host configuration in " + Config + ". Check the Registry URL and key." ) );
				return;
			}
		}
		if ( _author == "" )
		{
			if ( !SBRegistryWire.PublicRead( op ) ) { callback( Error( "This action requires a Registry account. Installing modules does not." ) ); return; }
		}
		else
		{
			if ( viewer != "" && !SBRegistryWire.Identified( viewer ) ) { callback( SBRegistryWire.Unavailable( 15, true ) ); return; }
			if ( !HostIdentified() ) { callback( Pause( true ) ); return; }
		}
		SBRegistryWire wire;
		SuperuserRemoteRequest request;
		try
		{
			var input = SuperuserJson.Parse( json );
			wire = new SBRegistryWire( op, input, _text, _author, viewer );
			if ( publishing )
			{
				var program = SBCompiler.Compile( wire.Source );
				if ( SBPropContract.Official( program.Id ) && _url != DefaultUrl ) throw new Exception( "Use the official registry for prop modules." );
				if ( program.Id != wire.Id ) throw new Exception( "Project ID mismatch." );
				// Live addon and import checks require host state. Remote devices still compile and map
				// the bundle here; publication validation is authoritative at the Registry.
				var local = SuperuserHost.IsHostMachine();
				var problem = local ? SBAddons.Problem( program, true ) : "";
				if ( local && problem == "" )
				{
					var host = SuperuserHost.Find( Game.ActiveScene );
					var projects = host.State.Modules.Scripts.Projects;
					foreach ( var id in program.Imports.Keys )
					{
						problem = SBHooks.Problem( program, id, projects.ContainsKey( id ) ? projects[id].Program : null );
						if ( problem != "" ) break;
					}
				}
				if ( problem != "" ) { callback( Error( problem ) ); return; }
			}
			if ( publishing && input["files"] is not null )
				wire.Map( Json.Deserialize<Dictionary<string, string>>( input["files"].ToJsonString() ) );
			request = Next( wire );
		}
		catch ( Exception ) { callback( Error( "Invalid registry request or project bundle." ) ); return; }

		// Only coalesce identical in-flight reads. Cached answers could outlive bans, deletions or a role change.
		var key = op + "?" + request.Query;
		if ( _active is not null )
		{
			// Never share diagnostic maps between two projects whose joined source happens to be identical.
			if ( !write && _activeKey == key && _waiting.Count < 8 ) _waiting.Add( callback );
			else callback( Error( "A registry request is still in progress." ) );
			return;
		}
		_waiting = new List<System.Action<string>>();
		_waiting.Add( callback );
		_active = wire;
		_activeKey = key;
		_link.Send( request );
	}

	// Only a version fetched, recompiled and hash-checked on this host may be installed as a registry release.
	Dictionary<string, SBRegistryEntry> _verified = new Dictionary<string, SBRegistryEntry>();
	public static SBRegistryEntry Reviewed( string id, string hash )
	{
		var verified = Session()._verified;
		if ( !verified.ContainsKey( id ) || verified[id].Hash != hash ) throw new Exception( "Reopen this registry version before installing it." );
		var build = verified[id].MinSuperuser;
		if ( SBRegistryWire.Newer( build, SuperuserMenuParts.SuperuserVersion ) ) throw new Exception( "Update Superuser to " + build + " or choose an older release." );
		return verified[id];
	}

	// Scope persisted writes to the registry and immutable publisher, not a rotatable signing key.
	public static string StorageOwner( string id, string hash, bool legacy )
	{
		var session = Session();
		session.Configure();
		var release = Reviewed( id, hash );
		if ( release.Publisher == "" ) throw new Exception( "The registry must identify the publisher before installing a module." );
		if ( legacy && session._url != DefaultUrl ) throw new Exception( "This existing project has no registry pin. Review its original release before changing registries." );
		return Hash( session._url + "\n" + release.Publisher );
	}

	static SuperuserRemoteRequest Next( SBRegistryWire wire )
	{
		var request = wire.Next();
		if ( wire.Operation == "get" || wire.Operation == "publish" || wire.Operation == "list" ) request.Query += "&su=" + SuperuserMenuParts.SuperuserVersion.Replace( '.', '_' );
		return request;
	}

	public static void Tick()
	{
		if ( Sessions.Count != 0 ) Sessions[0].Pump();
	}

	void Pump()
	{
		if ( _active is null ) return;
		string reply;
		try
		{
			if ( _deviceViewer is null ? !SuperuserHost.IsHostMachine() : _deviceViewer != Game.SteamId.ToString() )
			{
				_link.Clear();
				reply = Error( "Registry request interrupted by a session change." );
			}
			else
			{
				_link.Tick( RealTime.Now );
				var received = _link.Next();
				if ( received is null ) return;
				reply = Receive( received.Answer );
				if ( reply is null ) return;
			}
		}
		catch ( Exception )
		{
			_link.Clear();
			reply = Error( "Registry response failed validation. Nothing was installed." );
		}
		// A completion can synchronously send the next request.
		var callbacks = _waiting;
		_waiting = null;
		_active = null;
		_activeKey = null;
		foreach ( var callback in callbacks ) callback( reply );
	}

	string Receive( string answer )
	{
		if ( string.IsNullOrEmpty( answer ) ) return Pause( false );
		if ( _author != "" && !HostIdentified() ) return Pause( true );
		if ( answer.Length > 196608 ) return Error( "Registry response is too large." );
		var result = SuperuserJson.Parse( answer );
		if ( !result["ok"].GetValue<bool>() )
		{
			if ( _deviceViewer is not null && result["signIn"] is not null && result["signIn"].GetValue<bool>() )
			{
				SignInRequired = true;
				return Error( "Your Registry session expired. Sign in with Steam again." );
			}
			if ( result["unavailable"] is not null && result["unavailable"].GetValue<bool>() ) return Pause( false );
			if ( result["banned"] is not null && result["banned"].GetValue<bool>() ) _verified.Clear();
			return _active.Refusal( result ).ToJsonString();
		}
		if ( _active.Operation == "mod" ) { _active.CheckModeration( result ); return answer; }
		if ( _active.Operation == "publish" )
		{
			if ( !_active.Published( result ) )
			{
				_link.Send( Next( _active ) );
				return null;
			}
			_verified.Clear();
			var published = SBCompiler.Compile( _active.Source );
			if ( published.Id != _active.Id || result["version"] is not null && result["version"].ToString() != published.Version
				&& !(result["legacy"] is not null && result["legacy"].GetValue<bool>()) ) return Error( "Publisher receipt does not match this project." );
			return answer;
		}
 		var op = _active.Operation;
 		if ( op == "rate" || op == "subscribe" || op == "stats" || op == "visit" || op == "reviews" || op == "review" || op == "helpful" )
 		{
 			if ( op == "reviews" || op == "review" || op == "helpful" ) _active.CheckReviews( result );
 			else if ( result["id"].GetValue<string>() != _active.Id ) return Error( "Unexpected module ID." );
 			if ( op == "rate" ) SBRegistryEntry.CheckRating( result );
 			if ( op == "subscribe" || op == "visit" ) SBRegistryEntry.CheckSubscription( result );
 			if ( op == "stats" ) new SBRegistrySeries( result );
			return answer;
		}
		if ( _active.Resolving ) return answer;
		if ( _active.Operation == "list" )
		{
			var count = result["count"].GetValue<int>();
			var items = SuperuserJson.Array( result, "items", SBRegistryWire.PageSize, "registry" );
			if ( count < 0 || count > 1000000 || items.Count != Math.Clamp( count - _active.Page * SBRegistryWire.PageSize, 0, SBRegistryWire.PageSize ) )
				return Error( "Registry returned an inconsistent page." );
			for ( var i = 0; i < items.Count; i++ )
			{
				var entry = new SBRegistryEntry( SuperuserJson.Item( items, i, "registry" ) );
				if ( !string.IsNullOrEmpty( _active.Id ) && entry.Id != _active.Id ) return Error( "Unexpected release in version history." );
			}
		}
		else
		{
			_active.CheckPin( result );
			var item = new SBRegistryEntry( result );
			// Only the official registry can attest to the account behind a release. Display names are mutable.
			if ( SBPropContract.Official( item.Id ) && (_url != DefaultUrl || !item.Verified || item.Publisher == ""
				|| !result.ContainsKey( "official" ) || !result["official"].GetValue<bool>()) )
				return Error( "Prop modules require a verified release from the official registry." );
			var source = SuperuserJson.Text( result, "source", SBRegistryWire.MaxSource, "registry" );
			if ( source == "" || SBRegistryWire.Hash( _text, source ) != _active.Pin ) return Error( "Source does not match the requested SHA-256 pin." );
			// Never run registry code. Replace remote claims with the compiler's own inferred capability set.
			SBRegistryWire.Unpack( result, source );
			var program = SBCompiler.Compile( source );
			if ( item.Security ) return Error( "This release was removed for security reasons." );
			try { SBUpdates.Pin( program, item.Id, item.Version, item.Hash, _active.Pin, item.MinSuperuser, SuperuserMenuParts.SuperuserVersion, item.Legacy ); }
			catch ( Exception error ) { return Error( error.Message ); }
			if ( _deviceViewer is null )
			{
				if ( _verified.Count >= 128 ) _verified.Clear();
				_verified[_active.Id] = item;
			}
			result["capabilities"] = SuperuserJson.TextArray( program.Capabilities );
			answer = result.ToJsonString();
		}
		return answer;
	}
}
