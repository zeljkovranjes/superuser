/// <summary>A single asynchronous review, bound to one scene, owner, project revision and registry.</summary>
public sealed class SBSubscription
{
	SuperuserHost _host;
	SBProject _old;
	SBProject _next;
	SBRegistryEntry _selected;
	string _id;
	string _actor;
	string _hash;
	bool _enable;
	string _origin;
	string _op;
	System.Action<string> _done;

	public void Start( SuperuserHost host, SBProject old, string id, string actor, string hash, bool enable, System.Action<string> done )
	{
		_host = host;
		_old = old;
		_id = id;
		_actor = actor;
		_hash = hash;
		_enable = enable;
		_done = done;
		try
		{
			if ( old is not null && !old.Registry ) throw new Exception( "A local project uses this ID." );
			_origin = SBRegistryHost.Origin();
			if ( actor == "" && old.Origin != _origin ) throw new Exception( "Registry changed. Review this subscription again." );
			if ( !enable ) { _next = old; Send( "subscribe" ); }
			else Send( "history" );
		}
		catch ( Exception e ) { Fail( e.Message ); }
	}

	void Send( string op )
	{
		_op = op;
		var payload = new JsonObject();
		payload["id"] = JsonValue.Create( _id );
		if ( op == "history" ) payload["page"] = JsonValue.Create( 0 );
		if ( op == "get" ) payload["hash"] = JsonValue.Create( _selected.Hash );
		if ( op == "subscribe" ) payload["enabled"] = JsonValue.Create( _enable );
		System.Action<string> answer = Receive;
		SBRegistryHost.Request( "registry." + op, payload.ToJsonString(), _actor, answer );
	}

	void Check()
	{
		if ( !_host.IsValid() || !SuperuserHost.IsHostMachine() || Game.ActiveScene != _host.Scene || !_host.State.IsReady || _host.State.IsMigrated ) throw new Exception( "Session changed." );
		var state = _host.State;
		if ( _actor != "" && (state.FindPlayer( _actor ) is null || state.Resolver.RankGroup( _actor ) != SuperuserGroup.OwnerId) ) throw new Exception( "Owner access expired." );
		var projects = state.Modules.Scripts.Projects;
		if ( (projects.ContainsKey( _id ) ? projects[_id] : null) != _old || _origin != SBRegistryHost.Origin() ) throw new Exception( "Project or registry changed. Reopen the module." );
	}

	void Receive( string reply )
	{
		try
		{
			Check();
			var result = SuperuserJson.Parse( reply );
			if ( !result["ok"].GetValue<bool>() )
			{
				if ( _actor != "" ) _done( reply );
				else Fail( SuperuserJson.Text( result, "error", 1024, "registry" ) );
				return;
			}
			if ( _op == "history" ) { Latest( result ); return; }
			if ( _op == "get" )
			{
				var reviewed = SBRegistryHost.Reviewed( _id, _selected.Hash );
				if ( reviewed.Version != _selected.Version ) throw new Exception( "Release metadata changed." );
				var source = SuperuserJson.Text( result, "source", SBRegistryWire.MaxSource, "registry" );
				_next = new SBProject();
				_next.Id = _id;
				_next.Files = SBRegistryWire.Unpack( result, source );
				_next.Source = source;
				_next.Hash = reviewed.Hash;
				_next.Registry = true;
				_next.ReleaseBuild = reviewed.MinSuperuser;
				_next.Program = SBCompiler.Compile( source );
				_next.Program.Version = reviewed.Version;
				if ( _old is not null )
				{
					if ( _old.Program is null ) throw new Exception( "Repair the installed version before subscribing." );
					var reason = SBUpdates.Review( _old.Program, _next.Program );
					if ( reason != "" ) throw new Exception( reason + " Review the diff and approve manually." );
				}
				SBModule.Validate( _host.State, _next.Program );
				_host.State.Modules.Scripts.CheckPublisher( _id, reviewed.Hash );
				foreach ( var project in _host.State.Modules.Scripts.Projects.Values )
					if ( project.Program is not null && project.Program.Imports.ContainsKey( _id ) && project.Program.Imports[_id] != reviewed.Version )
						throw new Exception( project.Id + " requires a different version. Update it before switching releases." );
				if ( _actor != "" ) { Send( "subscribe" ); return; }
			}
			else if ( result["subscribed"].GetValue<bool>() != _enable ) throw new Exception( "Subscription changed. Refresh this module." );
			Commit( result );
		}
		catch ( Exception e ) { Fail( e.Message ); }
	}

	void Latest( JsonObject result )
	{
		var items = SuperuserJson.Array( result, "items", SBRegistryWire.PageSize, "registry" );
		if ( items.Count == 0 ) throw new Exception( "No published releases." );
		var row = SuperuserJson.Item( items, 0, "registry" );
		_selected = new SBRegistryEntry( row );
		if ( _actor == "" && !row["subscribed"].GetValue<bool>() )
		{
			_enable = false;
			_next = _old;
			Commit( result );
			return;
		}
		if ( _old is null && _hash != _selected.Hash ) throw new Exception( "Open the latest release before subscribing." );
		if ( _old is not null && _old.Hash == _selected.Hash )
		{
			if ( _old.Program is null ) throw new Exception( "Repair the installed version before subscribing." );
			var problem = SBAddons.LiveProblem( _old.Program );
			if ( problem != "" ) throw new Exception( problem );
			if ( _actor == "" ) { _old.UpdateError = ""; _done( "" ); return; }
			// An explicit subscription must pin the publisher even for a previously installed hash.
		}
		if ( SBRegistryWire.Newer( _selected.MinSuperuser, SuperuserMenuParts.SuperuserVersion ) ) throw new Exception( "Update Superuser to " + _selected.MinSuperuser + " first." );
		Send( "get" );
	}

	void Commit( JsonObject result )
	{
		if ( _next is not null )
		{
			var state = _host.State;
			if ( _next == _old )
			{
				var copy = new SBProject();
				copy.Id = _id;
				copy.Hash = _old.Hash;
				copy.Files = _old.Files;
				copy.Source = _old.Source;
				copy.Registry = true;
				copy.Program = _old.Program;
				copy.ReleaseBuild = _old.ReleaseBuild;
				_next = copy;
			}
			_next.Follow = _enable;
			_next.Origin = _enable ? _origin : "";
			state.Modules.Scripts.Commit( state, _host, _id, _old is null ? "" : _old.Hash, _next );
			var who = _actor == "" ? "server" : _actor;
			state.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, who, _actor == "" ? "Server" : state.Who( who ), "sbreen." + (_actor == "" && _enable ? "update" : _enable ? "subscribe" : "unsubscribe"), _id, new List<string>(), "success", "[sBreen: " + _id + "] " + _next.Program.Version + " " + _next.Hash );
			result["project"] = _next.Export( true );
		}
		_done( _actor == "" ? "" : result.ToJsonString() );
	}

	void Fail( string message )
	{
		if ( _actor == "" && _old is not null ) _old.UpdateError = message;
		_done( SBHub.Failure( message ) );
	}
}
