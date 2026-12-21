/// <summary>Per-module host contact tracking. The store supplies validated records in winner order.
/// Only scalar callback arguments enter the VM. The subject, issuer and scene stay here.</summary>
public sealed class SBContacts
{
	public SBInstance Instance;
	public SuperuserHost Host;
	public SBContactGame Gameplay;
	public float Scale = 1f;
	public DamageInfo Hit;
	SBContactScope _scope;
	int _revision = -2;
	List<SBContactRow> _rows = new List<SBContactRow>();
	Dictionary<string, SBContactRow> _index = new Dictionary<string, SBContactRow>();
	Dictionary<Guid, SBContactSubject> _players = new Dictionary<Guid, SBContactSubject>();
	Dictionary<Guid, SBContactSubject> _objects = new Dictionary<Guid, SBContactSubject>();
	List<Guid> _stale = new List<Guid>();
	List<GameObject> _roots = new List<GameObject>();
	SBContactPath _path = new SBContactPath();
	int _frame;
	float _next;
	bool _stopped;
	float _entityWindow;
	int _entityActions;

	public SBContacts( SBInstance instance )
	{
		Instance = instance;
		if ( !instance.Records.Schema.Spatial ) return;
		Host = SuperuserHost.Find( Game.ActiveScene );
		if ( Host is null || Host.State != instance.State || Host.Adapter is null || !SuperuserHost.IsHostMachine() )
			throw new Exception( "A game host is required for spatial records." );
		Gameplay = Host.Adapter.ScriptContacts( instance );
		if ( Gameplay is null ) throw new Exception( "The active game does not support contact callbacks." );
	}

	bool Live() => !_stopped && !Instance.Failed && Gameplay is not null && Host.IsValid() && Host.State == Instance.State
		&& Instance.State.IsReady && !Instance.State.IsMigrated && Host.Scene == Game.ActiveScene && !Host.Scene.IsLoading && SuperuserHost.IsHostMachine();

	void Refresh()
	{
		var records = Instance.Records;
		if ( _revision == records.Revision ) return;
		var next = new Dictionary<string, SBContactRow>();
		_rows.Clear();
		foreach ( var source in records.Rows )
		{
			var id = source["id"].GetValue<string>();
			var author = records.Author( id );
			var snapshot = source.ToJsonString();
			var row = _index.ContainsKey( id ) ? _index[id] : null;
			if ( row is null || row.Author != author || row.Snapshot != snapshot ) row = new SBContactRow( source, author, snapshot );
			next.Add( id, row );
			_rows.Add( row );
		}
		_index = next;
		_revision = records.Revision;
		_next = 0f;
	}

	public int Count( string id )
	{
		if ( !Live() ) return 0;
		Refresh();
		if ( !_index.ContainsKey( id ) ) return 0;
		var n = 0;
		foreach ( var player in _players.Values )
			if ( player.Row == _index[id] && !Instance.State.Vanish.IsVanished( SuperuserHostState.PlayerId( player.Actor ) ) ) n++;
		return n;
	}

	SBContactRow Point( string text )
	{
		var point = SBGeometry.Single( text );
		if ( point is null || Gameplay is null ) return null;
		foreach ( var row in _rows ) if ( row.Volume.Includes( point ) ) return row;
		return null;
	}

	SBContactRow At( BBox bounds )
	{
		foreach ( var row in _rows ) if ( row.Volume.Touches( bounds ) ) return row;
		return null;
	}

	public SBValue Call( string name, List<SBValue> args )
	{
		if ( name.StartsWith( "contact." ) )
		{
			if ( _scope is null || _stopped || Instance.Failed ) throw new Exception( "No current contact." );
			return _scope.Call( name, args );
		}
		Refresh();
		if ( name == "records.count" ) return SBDataValue.Int( _rows.Count );
		var value = args[0].Text;
		if ( name == "records.current" )
		{
			var id = SBDataValue.Handle( args[0] );
			var caller = SuperuserHostState.PlayerId( Instance.Caller );
			if ( !Instance.IsCommand || caller is null || !Live() || Instance.State.Vanish.IsVanished( id ) && !Instance.State.Vanish.MayFind( Instance.State, caller ) )
				return SBDataValue.Text( "" );
			var actor = Instance.State.FindPlayer( id );
			var pawn = actor is null ? null : Host.Adapter.Body( actor );
			if ( pawn is null || !pawn.IsValid() || pawn.IsDestroyed || !pawn.Active ) return SBDataValue.Text( "" );
			var current = At( SBContactSubject.Hull( pawn ) );
			return SBDataValue.Text( current is null ? "" : current.Id );
		}
		if ( name == "records.id" )
		{
			var index = SuperuserArgumentParser.ReadInteger( value );
			return SBDataValue.Text( index < 0 || index >= _rows.Count ? "" : _rows[(int)index].Id );
		}
		if ( name == "records.find" )
		{
			var result = "";
			var key = value.Trim().ToLowerInvariant();
			if ( _index.ContainsKey( key ) ) return SBDataValue.Text( key );
			foreach ( var item in _rows )
			{
				if ( item.Name.ToLowerInvariant() != key ) continue;
				if ( result != "" ) return SBDataValue.Text( "" );
				result = item.Id;
			}
			return SBDataValue.Text( result );
		}
		if ( name == "records.at" )
		{
			var match = Point( value );
			return SBDataValue.Text( match is null ? "" : match.Id );
		}
		var row = _index.ContainsKey( value ) ? _index[value] : null;
		if ( name == "records.enabled" )
		{
			if ( row is not null ) foreach ( var kind in row.Kinds ) if ( kind.Text == args[1].Text ) return SBDataValue.Bool( true );
			return SBDataValue.Bool( false );
		}
		if ( name == "records.shape" ) return SBDataValue.Text( row is null ? "" : row.Shape );
		if ( name == "records.name" ) return SBDataValue.Text( row is null ? "" : row.Name );
		if ( name == "records.center" ) return SBDataValue.Text( row is null || row.Volume is null ? "" : Instance.Records.Center( value ) );
		throw new Exception( "Unknown record query." );
	}

	// The editor is the issuer, not console, and not the subject of the contact. Recheck the
	// live resolver, including later revocations. A manager can opt their own character in.
	public bool Granted( SBContactRow row, string permission, string target )
	{
		var state = Instance.State;
		if ( !SuperuserSteamId.IsValid( row.Author ) || !state.Has( row.Author, Instance.Records.Schema.Perm ) || !state.Has( row.Author, permission ) ) return false;
		return target is null || target == row.Author || state.Resolver.MayAct( row.Author, permission, target ).IsAllowed;
	}

	public bool Audit( SBContactRow row, string effect, string target )
	{
		var targets = new List<string>();
		if ( target is not null ) targets.Add( target );
		return Instance.State.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, row.Author, row.Author,
			"event." + Instance.Program.Id + ".contact", effect + " " + row.Id, targets, "success", "Authorized contact" ) is not null;
	}

	public SBContactSubject ForActor( Connection actor )
	{
		if ( !_players.ContainsKey( actor.Id ) || _players[actor.Id].Actor != actor ) _players[actor.Id] = new SBContactSubject { Actor = actor };
		return _players[actor.Id];
	}

	void Dispatch( SBContactScope scope )
	{
		if ( !Instance.Listens( scope.Event ) || scope.Row.Kinds.Count == 0 || !Instance.State.Has( scope.Row.Author, Instance.Records.Schema.Perm ) ) return;
		var args = new List<SBValue>();
		if ( scope.Event == "contact.entity" )
		{
			args.Add( SBDataValue.Text( scope.Subject.Family ) );
			args.Add( SBDataValue.Text( scope.Asset ) );
		}
		else
		{
			args.Add( new SBValue( "player", scope.Actor.SteamId.ToString() ) );
			args.Add( SBDataValue.Text( scope.Phase ) );
			if ( scope.Event == "contact.attempt" ) args.Add( SBDataValue.Text( scope.Asset ) );
		}
		args.Add( null );
		_scope = scope;
		try
		{
			for ( var i = 0; i < scope.Row.Kinds.Count; i++ )
			{
				scope.Part = i;
				args[args.Count - 1] = scope.Row.Kinds[i];
				Instance.Event( scope.Event, args );
				if ( Instance.Failed || _stopped || scope.Terminal != "" ) break;
			}
		}
		finally { _scope = null; }
		if ( !_stopped && !Instance.Failed ) scope.FlushSignal();
	}

	public bool Attempt( Connection actor, string action, string asset, string point, Connection other ) => Decide( actor, action, asset, point, other, false );
	public bool Probe( Connection actor, string action, string asset ) => Decide( actor, action, asset, "", null, true );

	bool CanDecide( Connection actor )
	{
		Scale = 1f;
		if ( !Live() || !Instance.Listens( "contact.attempt" ) || _scope is not null ) return false;
		var id = SuperuserHostState.PlayerId( actor );
		if ( id is null || Instance.State.FindPlayer( id ) != actor || Instance.State.Vanish.IsVanished( id ) ) return false;
		Refresh();
		return _rows.Count > 0;
	}

	bool Decide( Connection actor, string action, string asset, string point, Connection other, bool probe )
	{
		if ( !CanDecide( actor ) ) return false;
		var pawn = Host.Adapter.Body( actor );
		var target = point == "" ? null : Point( point );
		if ( target is not null && Review( actor, action, asset, other, probe, target ) ) return true;
		if ( point != "" && action != "tool" && action != "carry" && action != "physgun" ) return false;
		if ( pawn is null || !pawn.IsValid() || pawn.IsDestroyed || _stopped || Instance.Failed ) return false;
		var row = At( SBContactSubject.Hull( pawn ) );
		return row is not null && row != target && Review( actor, action, asset, other, probe, row );
	}

	public bool DeniesSpan( Connection actor, string tool, Vector3 a, Vector3 b )
	{
		if ( !CanDecide( actor ) ) return false;
		Sweep( new BBox( a, a ), new BBox( b, b ) );
		foreach ( var index in _path.Winners )
			if ( index >= 0 && Review( actor, "tool", tool, null, false, _rows[index] ) ) return true;
		return false;
	}

	// The pre-action event doesn't carry placement transforms. Check the actual outputs,
	// including the line between paired anchors, using the same priority rules as movement.
	public bool DeniesPlacement( Connection actor, string tool, List<GameObject> created, bool constraint )
	{
		var first = 0;
		if ( constraint && created.Count >= 2 && created[0].IsValid() && created[1].IsValid() )
		{
			if ( DeniesSpan( actor, tool, created[0].WorldPosition, created[1].WorldPosition ) ) return true;
			first = 2;
		}
		if ( first == created.Count || !CanDecide( actor ) ) return false;
		SBContactRow previous = null;
		for ( int i = first; i < created.Count; i++ )
		{
			var item = created[i];
			if ( item is null || !item.IsValid() || item.IsDestroyed ) continue;
			var at = item.WorldPosition;
			var row = At( new BBox( at, at ) );
			if ( row is not null && row != previous && Review( actor, "tool", tool, null, false, row ) ) return true;
			previous = row;
		}
		return false;
	}

	bool Review( Connection actor, string action, string asset, Connection other, bool probe, SBContactRow row )
	{
		if ( row.Kinds.Count == 0 ) return false;
		var track = ForActor( actor );
		var scope = new SBContactScope( this, track, row, actor, "contact.attempt", action );
		scope.Asset = SBChatText.Clean( asset ?? "", 256 ).Replace( '\\', '/' ).ToLowerInvariant();
		scope.Other = other;
		scope.Probe = probe;
		Dispatch( scope );
		if ( _stopped || Instance.Failed ) return false;
		scope.CompleteDecision();
		Scale = scope.Scale;
		return scope.Denied;
	}

	public void Tick( float now )
	{
		if ( !Live() ) return;
		Refresh();
		if ( now < _next ) return;
		_next = now + 0.05f;
		_frame++;
		if ( _rows.Count > 0 )
		{
			foreach ( var actor in Connection.All )
			{
				var id = SuperuserHostState.PlayerId( actor );
				if ( id is null || Instance.State.Vanish.IsVanished( id ) ) continue;
				var pawn = Host.Adapter.Body( actor );
				if ( pawn is null || !pawn.IsValid() || pawn.IsDestroyed || !pawn.Active ) continue;
				var subject = ForActor( actor );
				if ( subject.Root != pawn )
				{
					if ( subject.Row is not null ) Gameplay.Exit( actor );
					subject.Row = null;
					subject.Root = pawn;
					subject.Sampled = false;
				}
				Visit( subject, SBContactSubject.Hull( pawn ), now );
				if ( _stopped || Instance.Failed ) return;
			}
		}
		Cull( _players, now );
		if ( _stopped || Instance.Failed ) return;
		if ( _rows.Count > 0 && Instance.Listens( "contact.entity" ) ) Entities( now );
		if ( _stopped || Instance.Failed ) return;
		Cull( _objects, now );
		Gameplay.Tick( now );
	}

	void Cull( Dictionary<Guid, SBContactSubject> pool, float now )
	{
		_stale.Clear();
		foreach ( var key in pool.Keys ) if ( pool[key].Seen != _frame ) _stale.Add( key );
		foreach ( var key in _stale )
		{
			var subject = pool[key];
			pool.Remove( key );
			if ( subject.Actor is null || subject.Row is null ) continue;
			var id = SuperuserHostState.PlayerId( subject.Actor );
			if ( id is not null && Instance.State.FindPlayer( id ) == subject.Actor && !Instance.State.Vanish.IsVanished( id ) && subject.Root.IsValid() && !subject.Root.IsDestroyed )
				PlayerPhase( subject, "exit", now );
			if ( _stopped || Instance.Failed ) return;
			Gameplay.Exit( subject.Actor );
		}
	}

	void Entities( float now )
	{
		// Destroying a root can change the scene's child collection synchronously.
		_roots.Clear();
		foreach ( var item in Host.Scene.Children )
		{
			if ( !item.Active || item.IsDestroyed || item.IsStatic ) continue;
			_roots.Add( item );
		}
		foreach ( var item in _roots )
		{
			if ( !item.IsValid() || item.IsDestroyed || !item.IsRoot ) continue;
			var subject = _objects.ContainsKey( item.Id ) ? _objects[item.Id] : null;
			if ( subject is null || subject.Root != item )
			{
				var family = SBContactSubject.Classify( item, Gameplay );
				if ( family == "" ) continue;
				subject = new SBContactSubject { Root = item, Family = family, Refresh = now + 0.25f, Revision = _revision };
				_objects[item.Id] = subject;
			}
			else if ( subject.Sampled && subject.Revision == _revision && subject.Refresh > now && item.WorldTransform == subject.Previous )
			{
				subject.Seen = _frame;
				continue;
			}
			if ( subject.Refresh <= now || subject.Revision != _revision )
			{
				var family = SBContactSubject.Classify( item, Gameplay );
				if ( family == "" ) continue;
				if ( family != subject.Family ) { subject.Sampled = false; subject.Row = null; subject.Family = family; }
				subject.Refresh = now + 0.25f;
			}
			Visit( subject, item.GetBounds(), now );
			if ( _stopped || Instance.Failed ) return;
		}
		_roots.Clear();
	}

	void Sweep( BBox from, BBox to )
	{
		_path.Begin( _rows.Count );
		for ( var i = 0; i < _rows.Count; i++ ) _rows[i].Volume.Sweep( _path, i, from, to );
		_path.Finish();
	}

	void Visit( SBContactSubject subject, BBox bounds, float now )
	{
		if ( !bounds.Mins.IsFinite || !bounds.Maxs.IsFinite || !subject.Root.WorldPosition.IsFinite || !subject.Root.WorldRotation.IsFinite || !subject.Root.WorldScale.IsFinite ) return;
		subject.Seen = _frame;
		var transform = subject.Root.WorldTransform;
		var old = subject.Bounds;
		var moving = subject.Sampled && (old.Mins != bounds.Mins || old.Maxs != bounds.Maxs);
		if ( moving )
		{
			Sweep( old, bounds );
			foreach ( var index in _path.Winners )
				if ( !Transition( subject, index < 0 ? null : _rows[index], bounds, now ) ) return;
		}
		else
		{
			var row = subject.Sampled && subject.Revision == _revision ? subject.Row : At( bounds );
			if ( !Transition( subject, row, bounds, now ) ) return;
		}
		subject.Bounds = bounds;
		subject.Previous = transform;
		subject.Sampled = true;
		subject.Revision = _revision;
	}

	bool Transition( SBContactSubject subject, SBContactRow row, BBox bounds, float now )
	{
		var changed = row != subject.Row;
		if ( changed && subject.Row is not null )
		{
			var proceed = true;
			if ( subject.Actor is not null )
			{
				proceed = PlayerPhase( subject, "exit", now );
				if ( _stopped || Instance.Failed ) return false;
				Gameplay.Exit( subject.Actor );
			}
			subject.Leave( now, row is null || subject.Row.Id != row.Id );
			if ( !proceed ) { subject.Sampled = false; return false; }
		}
		if ( row is null ) return true;
		if ( changed )
		{
			subject.Row = row;
			subject.Entered = now;
			subject.AuditAt = 0f;
		}
		else if ( now - subject.Updated < (subject.Actor is null ? 0.5f : 0.2f) ) return true;
		var proceedInside = subject.Actor is null ? EntityPhase( subject, bounds, now ) : PlayerPhase( subject, changed ? "enter" : "stay", now );
		if ( _stopped || Instance.Failed ) return false;
		subject.Updated = now;
		if ( !proceedInside )
		{
			if ( subject.Actor is not null ) Gameplay.Exit( subject.Actor );
			subject.Leave( now, false );
			subject.Sampled = false;
		}
		return proceedInside;
	}

	bool PlayerPhase( SBContactSubject subject, string phase, float now )
	{
		if ( subject.Row.Kinds.Count == 0 ) return true;
		if ( phase != "exit" ) Gameplay.Begin( subject.Actor, phase == "enter" ? 0f : Math.Min( 0.5f, now - subject.Updated ) );
		var proceed = true;
		if ( Instance.Listens( "contact.player" ) )
		{
			var scope = new SBContactScope( this, subject, subject.Row, subject.Actor, "contact.player", phase );
			Dispatch( scope );
			if ( _stopped || Instance.Failed ) return false;
			if ( scope.Terminal != "" )
			{
				proceed = false;
				if ( now >= subject.MoveAt && Audit( subject.Row, scope.Terminal, SuperuserHostState.PlayerId( subject.Actor ) ) )
				{
					subject.MoveAt = now + 0.25f;
					Gameplay.Effect( subject.Actor, scope.Terminal, scope.TerminalArgs, phase, subject.Row.Shape );
				}
			}
		}
		if ( phase != "exit" ) Gameplay.End( subject.Actor );
		return proceed;
	}

	bool EntityPhase( SBContactSubject subject, BBox bounds, float now )
	{
		if ( subject.Row.Kinds.Count == 0 ) return true;
		var owner = Host.Adapter.ScriptOwner( subject.Root );
		var scope = new SBContactScope( this, subject, subject.Row, owner, "contact.entity", "" );
		var model = subject.Model();
		var prefab = SBSpaceValues.Asset( subject.Root.PrefabInstanceSource );
		var preferModel = subject.Family == "prop" || prefab == "";
		scope.Asset = preferModel && model != "" ? model : prefab;
		scope.Alternate = scope.Asset == model ? prefab : model;
		Dispatch( scope );
		if ( _stopped || Instance.Failed ) return false;
		if ( scope.Terminal == "" || !subject.Mutable( Gameplay, Host.Adapter ) ) return true;
		if ( now >= _entityWindow ) { _entityWindow = now + 1f; _entityActions = 0; }
		if ( _entityActions >= 256 || !Audit( subject.Row, scope.Terminal, SuperuserHostState.PlayerId( owner ) ) ) return true;
		_entityActions++;
		if ( scope.Terminal == "contact.remove" )
		{
			Gameplay.Release( subject.Root );
			subject.Root.Destroy();
		}
		else subject.Revert( Gameplay, subject.Row.Volume, bounds );
		return false;
	}

	public void Stop()
	{
		if ( _stopped ) return;
		_stopped = true;
		_scope = null;
		_players.Clear();
		_objects.Clear();
		_roots.Clear();
		_rows.Clear();
		_index.Clear();
		if ( Gameplay is not null ) Gameplay.Stop();
	}
}
