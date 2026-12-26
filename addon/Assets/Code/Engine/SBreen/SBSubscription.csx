/// <summary>One bounded review, bound to a scene, owner, immutable catalog snapshot and registry.
/// Resolver metadata only selects pins. Every selected pin is downloaded and compiled on this host.</summary>
public sealed class SBSubscription
{
	SuperuserHost _host;
	SuperuserHostState _state;
	SBRuntime _runtime;
	Dictionary<string, SBProject> _before;
	SBProject _old;
	SBProject _draft;
	SBRegistryEntry _target;
	SBReleasePlan _plan;
	List<SBRegistryEntry> _rows = new List<SBRegistryEntry>();
	List<SBRegistryEntry> _downloads = new List<SBRegistryEntry>();
	List<SBProject> _changes = new List<SBProject>();
	int _cursor;
	JsonObject _input;
	string _id;
	string _actor;
	string _op;
	string _origin;
	bool _public;
	bool _follow;
	string _hold = "";
	bool _scoped;
	bool _partial;
	List<string> _requested;
	double _expires;
	public bool Expired => RealTime.NowDouble > _expires;
	System.Action<string> _done;
	bool Automatic => _op == "update";
	bool Subscribe => _op == "registry.subscribe";

	public void Start( SuperuserHost host, string actor, string op, JsonObject input, System.Action<string> done )
	{
		_host = host;
		_actor = actor;
		_op = op;
		_input = input;
		_done = done;
		_expires = RealTime.NowDouble + 80;
		try
		{
			_state = host.State;
			_runtime = _state.Modules.Scripts;
			_before = _runtime.Projects;
			_id = SuperuserJson.Text( input, "id", 48, "module" );
			if ( !SBProject.LegalId( _id ) ) throw new Exception( "Invalid module ID." );
			_old = Previous( _id );
			_plan = _runtime.Plan( _state );
			Check();
			if ( op == "save" )
			{
				_runtime.Previous( _id, input["hash"]?.ToString() ?? "" );
				_draft = SBProject.Read( input, false, null );
				_plan.Draft = _draft.Program;
				var used = _plan.DraftProblem();
				if ( used != "" ) throw new Exception( used );
				_draft.Localizing = input["customize"] is not null && input["customize"].GetValue<bool>();
				if ( _plan.Resolve( _draft.Program ) ) { Download(); return; }
			}
			else
			{
				if ( Automatic && _old is not null && !_old.Registry ) throw new Exception( "A local project uses this ID." );
				if ( !Automatic ) _runtime.Previous( _id, input["previous"]?.ToString() ?? "" );
				_follow = Automatic || Subscribe && input["enabled"].GetValue<bool>();
			}
			_origin = SBRegistryHost.Origin();
			_public = SBRegistryHost.PublicCatalog();
			if ( Subscribe && !_follow )
			{
				if ( _old is not null && _old.Registry ) _changes.Add( _old.Consent( false, "" ) );
				Publish();
				return;
			}
			Resolve( Automatic && _runtime.Subscriptions.Separate );
		}
		catch ( Exception e ) { Fail( e.Message ); }
	}

	SBProject Previous( string id ) => _before.ContainsKey( id ) ? _before[id] : null;

	void Check()
	{
		if ( !_host.IsValid() || !SuperuserHost.IsHostMachine() || Game.ActiveScene != _host.Scene || !_state.IsReady || _state.IsMigrated
			|| _host.State != _state || Expired ) throw new Exception( "Session changed or request expired. Try again." );
		if ( !Automatic && (_state.FindPlayer( _actor ) is null || _state.Resolver.RankGroup( _actor ) != SuperuserGroup.OwnerId) ) throw new Exception( "Owner access expired." );
		if ( _before != _runtime.Projects || _origin is not null && _origin != SBRegistryHost.Origin() ) throw new Exception( "Project or registry changed. Reopen the module." );
	}

	void Resolve( bool scoped )
	{
		_scoped = scoped;
		_requested = scoped ? _plan.Group( _id, _draft?.Program ) : new List<string> { _id };
		if ( !scoped )
		{
			if ( _draft is not null && _draft.Program.Requires != "" )
				foreach ( var id in _draft.Program.Requires.Split( ',' ) ) if ( !_requested.Contains( id ) ) _requested.Add( id );
			foreach ( var entry in _before.Values ) if ( entry.Registry && !_requested.Contains( entry.Id ) ) _requested.Add( entry.Id );
			_requested.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		}
		if ( _requested.Count > 25 && !scoped ) { Resolve( true ); return; }
		if ( _requested.Count > 25 ) throw new Exception( "Too many linked modules. Keep the installed releases." );
		if ( Automatic && scoped ) foreach ( var id in _requested ) _runtime.Subscriptions.Checked.Add( id );
		var installed = new List<string>();
		foreach ( var id in _requested )
		{
			var old = Previous( id );
			if ( old is not null && old.Registry ) installed.Add( id + "@" + old.Hash );
		}
		if ( !Automatic && _draft is null && (_old is null || !_old.Registry || _old.Hash != _input["hash"]?.ToString()) ) installed.Add( _id + "@" + _input["hash"]?.ToString() );
		var query = new JsonObject();
		query["ids"] = SuperuserJson.TextArray( _requested );
		query["installed"] = SuperuserJson.TextArray( installed );
		Send( "resolve", query );
	}

	void Send( string action, JsonObject query )
	{
		System.Action<string> receive = answer =>
		{
			try
			{
				Check();
				var reply = SuperuserJson.Parse( answer );
				if ( action == "resolve" && SBReleasePlan.Incomplete( reply ) )
				{
					if ( reply["items"] is JsonArray rows ) Notices( rows );
					if ( Automatic ) _runtime.Subscriptions.Separate = true;
					_partial = true;
					if ( reply["status"]?.ToString() == "413" || reply["items"] is not JsonArray available || available.Count == 0 )
					{
						if ( RetryGroup() ) return;
						throw new Exception( "The registry could not list releases for " + _id + ". Try again later." );
					}
				}
				if ( !reply["ok"].GetValue<bool>() )
				{
					if ( Automatic ) Fail( SuperuserJson.Text( reply, "error", 1024, "registry" ), action == "resolve" );
					else _done( answer );
					return;
				}
				if ( action == "resolve" ) Select( reply );
				else if ( action == "get" ) { Receive( reply ); Fetch(); }
				else
				{
					if ( reply["subscribed"].GetValue<bool>() != _follow ) throw new Exception( "Subscription changed. Review again." );
					Commit( reply );
				}
			}
			catch ( Exception e ) { Fail( e.Message ); }
		};
		SBRegistryHost.Request( "registry." + action, query.ToJsonString(), _actor, receive );
	}

	// A partial page is still usable. Ask once for just this component only if the
	// first page cannot produce the requested solution; never discard a working plan.
	bool RetryGroup()
	{
		if ( !_partial || _scoped || _requested.Count <= 1 ) return false;
		_plan = _runtime.Plan( _state );
		_plan.Draft = _draft?.Program;
		_rows.Clear();
		_target = null;
		_partial = false;
		Resolve( true );
		return true;
	}

	bool CanMove( SBProject old, SBRegistryEntry row )
	{
		if ( old is null ) return !Automatic;
		if ( !old.Registry || old.Program is null ) return false;
		if ( !Automatic ) return true;
		return old.Origin == _origin && (_public || row.Subscribed)
			&& SBReleasePlan.Automatic( old.Follow, old.Registry, old.Program.Version, old.FailedVersion, row.Version );
	}

	void Select( JsonObject result )
	{
		var items = SuperuserJson.Array( result, "items", 256, "registry" );
		SBRegistryEntry latest = null;
		var seen = new HashSet<string>();
		for ( int i = 0; i < items.Count; i++ )
		{
			var row = new SBRegistryEntry( SuperuserJson.Item( items, i, "release" ), SuperuserMenuParts.SuperuserVersion );
			if ( !seen.Add( row.Id + "@" + row.Version ) ) throw new Exception( "Conflicting registry versions." );
			var old = Previous( row.Id );
			if ( old is not null && old.Registry && row.Hash == old.Hash && row.Security ) Security( old, row.Removal );
			if ( row.Id == _id && !row.Removed && !row.Security && (latest is null || SBRegistryWire.Newer( row.Version, latest.Version )) ) latest = row;
			if ( row.Links is null ) continue;
			_rows.Add( row );
			if ( row.Id == _id )
			{
				if ( Automatic ? _target is null || SBRegistryWire.Newer( row.Version, _target.Version ) : row.Hash == _input["hash"]?.ToString() ) _target = row;
			}
			if ( (Automatic || row.Id != _id) && CanMove( old, row ) ) _plan.Offer( row.Links );
		}
		if ( Automatic ) Checked();
		if ( _draft is not null ) { Download(); return; }
		if ( Automatic && (!_old.Follow || _old.Security || _old.Program is null) ) { Notice( "" ); _done( "" ); return; }
		if ( _target is null )
		{
			if ( RetryGroup() ) return;
			if ( latest is not null && latest.Links is null ) throw new Exception( "Update Superuser to " + latest.MinSuperuser + " first." );
			throw new Exception( "No matching release is available. The installed version is unchanged." );
		}
		if ( Automatic )
		{
			if ( _old.Origin != _origin ) throw new Exception( "Registry changed. Review this subscription again." );
			if ( _old.Program.Version == _target.Version && _target.Hash != _old.Hash ) throw new Exception( "Registry content changed without a new version." );
			var chosen = _plan.Newest( _id );
			if ( chosen is null )
			{
				if ( RetryGroup() ) return;
				if ( _plan.Reason != "" ) throw new Exception( _plan.Reason );
				if ( latest != _target && latest.Links is null ) Notice( "Version " + latest.Version + " needs Superuser " + latest.MinSuperuser + "." );
				else if ( _target.Version == _old.Program.Version ) Notice( "" );
				_done( "" );
				return;
			}
			foreach ( var row in _rows ) if ( row.Links == chosen ) { _target = row; break; }
		}
		else if ( _input["version"]?.ToString() != _target.Version || _input["legacy"].GetValue<bool>() != _target.Legacy ) throw new Exception( "Release changed. Review it again." );
		Download();
	}

	// A security probe may be the first successful group response after an outage.
	// Only an exact installed pin confirms recovery; do not hide other update errors.
	void Checked()
	{
		foreach ( var id in _requested ) _runtime.Subscriptions.Checked.Add( id );
		foreach ( var row in _rows )
		{
			if ( row.Id == _id || row.Security || row.Removed || !_requested.Contains( row.Id ) ) continue;
			var old = Previous( row.Id );
			if ( old is null || !old.ResolveUnavailable || !old.Follow || old.Origin != _origin || old.FailedVersion != "" ) continue;
			if ( old.Hash != row.Hash || old.Program?.Version != row.Version ) continue;
			old.UpdateError = "";
			old.ResolveUnavailable = false;
			SBHub.Ensure( _host ).CatalogVersion++;
		}
	}

	void Notices( JsonArray items )
	{
		for ( int i = 0; i < items.Count && i < 256; i++ )
		{
			var raw = SuperuserJson.Item( items, i, "release" );
			if ( raw["security"] is null || !raw["security"].GetValue<bool>() ) continue;
			var row = new SBRegistryEntry( raw, SuperuserMenuParts.SuperuserVersion );
			var old = Previous( row.Id );
			if ( old is not null && old.Registry && old.Hash == row.Hash ) Security( old, row.Removal );
		}
	}
	void Security( SBProject old, string reason )
	{
		if ( old.Security ) return;
		old.Security = true;
		old.Removal = reason == "" ? "Removed for security reasons. Disable this module or review another release." : reason;
		if ( old.Removal.Length > 512 ) old.Removal = old.Removal.Substring( 0, 512 );
		_runtime.SaveNotice( _state );
		_state.NotifyStaff( _host, old.Id + " " + old.Program?.Version + ": " + old.Removal );
		SBHub.Ensure( _host ).CatalogVersion++;
	}

	void Download()
	{
		var target = _draft is not null ? _draft.Program : _target.Links;
		if ( !Automatic && !_plan.Resolve( target ) )
		{
			if ( RetryGroup() ) return;
			throw new Exception( _plan.Reason );
		}
		if ( _draft is not null ) _changes.Add( _draft );
		foreach ( var p in _plan.Result )
		{
			if ( p == _draft?.Program || p == Previous( p.Id )?.Program ) continue;
			foreach ( var row in _rows ) if ( row.Links == p ) { _downloads.Add( row ); break; }
		}
		Fetch();
	}

	void Fetch()
	{
		if ( _cursor == _downloads.Count ) { Review(); return; }
		var row = _downloads[_cursor];
		var query = new JsonObject();
		query["id"] = JsonValue.Create( row.Id );
		query["hash"] = JsonValue.Create( row.Hash );
		Send( "get", query );
	}

	void Receive( JsonObject reply )
	{
		var selected = _downloads[_cursor++];
		var reviewed = SBRegistryHost.Reviewed( selected.Id, selected.Hash );
		if ( reviewed.Removed || reviewed.Security || reviewed.Version != selected.Version || reviewed.Legacy != selected.Legacy
			|| reviewed.MinSuperuser != selected.MinSuperuser || !Automatic && selected.Id == _id && reviewed.Publisher != _input["publisher"]?.ToString() )
			throw new Exception( "The release or publisher changed. Review it again." );
		_runtime.CheckPublisher( reviewed.Id, reviewed.Hash );
		var old = Previous( reviewed.Id );
		var source = SuperuserJson.Text( reply, "source", SBRegistryWire.MaxSource, "registry" );
		var next = new SBProject { Id = reviewed.Id, Hash = SBRegistryHost.Hash( source ), Source = source, Registry = true,
			Files = SBRegistryWire.Unpack( reply, source ), Program = SBCompiler.Compile( source ) };
		next.Pin( reviewed.Version, reviewed.Hash, reviewed.MinSuperuser, reviewed.Legacy );
		// Only the module the owner opened can take over a local ID. Review always asks first.
		next.Replacing = next.Id == _id && old is not null && !old.Registry;
		if ( old?.Program is not null && old.Registry && old.Hash == next.Hash )
		{
			if ( old.Program.Version != next.Program.Version ) throw new Exception( "Release metadata changed." );
			next = old.Consent( false, "" );
		}
		if ( Automatic )
		{
			var reason = SBUpdates.Review( old.Program, next.Program );
			if ( reason != "" )
			{
				_hold = "needs review";
				throw new Exception( next.Id + ": " + reason + (reason.EndsWith( "." ) ? " " : ". ") + "Review the changes manually." );
			}
		}
		next.Follow = next.Id == _id ? _follow : old is not null && old.Follow;
		next.Origin = next.Follow ? _origin : "";
		_changes.Add( next );
	}

	void Review()
	{
		if ( Automatic ) { Publish(); return; }
		var pins = new StringBuilder();
		pins.Append( _op + ":" + _actor + ":" + _origin + "\n" );
		var lines = new List<string>();
		var confirm = _changes.Count > 1;
		foreach ( var p in _changes )
		{
			var old = Previous( p.Id );
			var owner = p.Registry ? _runtime.CheckPublisher( p.Id, p.Hash ) : "local";
			pins.Append( p.Id + ":" + old?.Hash + ":" + p.Program.Version + ":" + p.Hash + ":" + owner + "\n" );
			lines.Add( p.Id + " " + p.Program.Version );
			if ( p.Replacing )
			{
				confirm = true;
				lines.Add( "Replaces the local copy" + (old.Program is null ? "" : " " + old.Program.Version) + " and any edits made to it. Settings stay." );
				lines.Add( "Data the local copy saved, such as areas, records or clips, stays on disk but isn't carried over." );
			}
			if ( p.Program.Capabilities.Count > 0 ) lines.Add( "Access: " + string.Join( ", ", p.Program.Capabilities ) );
			if ( p.Program.Permissions.Count > 0 ) lines.Add( "Permissions: " + string.Join( ", ", p.Program.Permissions ) );
			if ( p.Program.Grants.Count > 0 ) lines.Add( "Grants: " + string.Join( ", ", p.Program.Grants.ToList() ) );
			if ( p.Program.PermissionRanks is not null ) foreach ( var key in p.Program.PermissionRanks.Keys )
				if ( p.Program.PermissionRanks[key] != "" ) lines.Add( key + ": " + p.Program.PermissionRanks[key] );
			var audience = SBUpdates.Audience( old?.Program, p.Program );
			if ( audience != "" ) { confirm = true; lines.Add( audience ); }
		}
		var approval = SBRegistryHost.Hash( pins.ToString() );
		if ( !confirm || _input["approval"]?.ToString() == approval ) { Publish(); return; }
		var reply = new JsonObject();
		reply["ok"] = JsonValue.Create( true );
		reply["approval"] = JsonValue.Create( approval );
		reply["review"] = JsonValue.Create( string.Join( "\n", lines ) );
		_done( reply.ToJsonString() );
	}

	void Publish()
	{
		if ( !Subscribe || _public ) { Commit( new JsonObject() ); return; }
		var query = new JsonObject();
		query["id"] = JsonValue.Create( _id );
		query["enabled"] = JsonValue.Create( _follow );
		Send( "subscribe", query );
	}

	void Commit( JsonObject reply )
	{
		Check();
		if ( _changes.Count > 0 )
		{
			try { _runtime.CommitSet( _state, _host, _changes ); }
			finally { if ( _runtime.FailedStart ) _hold = "did not start"; }
		}
		var rows = new JsonArray();
		foreach ( var p in _changes )
		{
			rows.Add( p.Export( true ) );
			if ( p.Id == _id )
			{
				if ( Subscribe ) reply["project"] = p.Export( true );
				else reply = p.Export( true );
			}
			_state.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, Automatic ? "server" : _actor,
				Automatic ? "Server" : _state.Who( _actor ), "sbreen." + _op, p.Id, new List<string>(), "success", "[sBreen: " + p.Id + "] " + p.Recorded + " " + p.Hash );
		}
		reply["ok"] = JsonValue.Create( true );
		reply["changed"] = rows;
		_done( Automatic ? "" : reply.ToJsonString() );
	}

	void Notice( string message, bool unavailable = false )
	{
		if ( _old.FailedVersion != "" && _old.Follow || Expired || !_host.IsValid() || _host.State != _state || _state.IsMigrated ) return;
		if ( message.Length > 512 ) message = message.Substring( 0, 512 );
		_old.ResolveUnavailable = unavailable;
		if ( _old.UpdateError == message ) return;
		_old.UpdateError = message;
		SBHub.Ensure( _host ).CatalogVersion++;
	}

	void Fail( string message, bool unavailable = false )
	{
		if ( Automatic && _old is not null && _old.Follow && _before == _runtime.Projects )
		{
			// Dependency holds are re-solved from metadata when companions appear. Never fetch a
			// failed candidate again until the owner requests it or a newer version becomes available.
			if ( _hold != "" )
			{
				var reason = _target.Version + " " + _hold + "; " + _old.Program.Version + " keeps running. " + message;
				try { Check(); _runtime.Remember( _state, _old, reason, _target.Version, _target.Hash ); SBHub.Ensure( _host ).CatalogVersion++; }
				catch ( Exception e ) { Log.Warning( "sBreen update: " + e.Message ); }
			}
			else Notice( message, unavailable );
		}
		_done( SBHub.Failure( message ) );
	}
}
