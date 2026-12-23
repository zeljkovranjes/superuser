/// <summary>Fan out only to subscribed modules. The last subscription tears down the scene observer and its body taps.</summary>
public sealed class SBWorldSignalFeed
{
	SBWorldSignalHub _hub;
	List<SBWorldSignalSandbox> _readers = new List<SBWorldSignalSandbox>();
	List<SBWorldSignalTap> _taps = new List<SBWorldSignalTap>();
	List<Rigidbody> _bodies = new List<Rigidbody>();
	int _cursor;
	float _scan;
	float _players;
	bool _fire;
	bool _batch;
	bool _ammo;
	bool _grips;
	bool _projectiles;
	SBCombatFeed _combat;
	List<SBInstance> _batchScripts = new List<SBInstance>();
	double _nextProjectile;
	int _frame;
	Dictionary<Guid, SBWorldSignalAmmo> _samples = new Dictionary<Guid, SBWorldSignalAmmo>();
	List<Guid> _expired = new List<Guid>();
	List<SBWorldSignalRequest> _pending = new List<SBWorldSignalRequest>();
	public SBWorldSignalRequest Request;
	public ISpawner Spawner;
	public List<GameObject> Created;
	Component.IDamageable.DamageEvent _hit;
	PlayerDiedParams _death;
	// Destroy removes roots from the scene index before the tool's post event.
	List<GameObject> _before = new List<GameObject>();
	List<Connection> _owners = new List<Connection>();
	List<int> _removed = new List<int>();
	Connection _remover;

	public SBWorldSignalFeed( SBWorldSignalHub hub ) { _hub = hub; }

	public void Join( SBWorldSignalSandbox view )
	{
		_readers.Add( view );
		if ( view.WatchFire && !_fire ) _players = 0f;
		if ( view.WatchGrips && !_grips ) _scan = 0f;
		_fire |= view.WatchFire;
		if ( view.WatchBatch )
		{
			_batch = true;
			_combat ??= new SBCombatFeed( view.Host );
			if ( !_batchScripts.Contains( view.Script ) ) _batchScripts.Add( view.Script );
		}
		_ammo |= view.WatchAmmo;
		_grips |= view.WatchGrips;
		_projectiles |= view.WatchProjectiles;
	}

	public void FlushCombat()
	{
		if ( _batch && _combat is not null && _batchScripts.Count > 0 ) _combat.FlushNow( _batchScripts );
	}

	public void Leave( SBWorldSignalSandbox view )
	{
		if ( !_readers.Remove( view ) ) return;
		if ( _readers.Count == 0 )
		{
			Close();
			if ( _hub.IsValid() ) _hub.Close();
			return;
		}
		_fire = false;
		_batch = false;
		_ammo = false;
		_grips = false;
		_projectiles = false;
		_batchScripts.Clear();
		foreach ( var reader in _readers )
		{
			_fire |= reader.WatchFire;
			if ( reader.WatchBatch )
			{
				_batch = true;
				_batchScripts.Add( reader.Script );
			}
			_ammo |= reader.WatchAmmo;
			_grips |= reader.WatchGrips;
			_projectiles |= reader.WatchProjectiles;
		}
		if ( !_batch ) { _combat?.Clear(); _combat = null; }
		if ( !_ammo ) _samples.Clear();
		if ( !_grips ) { _bodies.Clear(); _pending.Clear(); }
		Prune();
	}

	public void Close()
	{
		_readers.Clear();
		_projectiles = false;
		_fire = false;
		_batch = false;
		_grips = false;
		_ammo = false;
		_batchScripts.Clear();
		_combat?.Clear();
		_combat = null;
		Prune();
		_pending.Clear();
		_samples.Clear();
		_bodies.Clear();
	}

	void Prune()
	{
		for ( int i = _taps.Count - 1; i >= 0; i-- )
		{
			var tap = _taps[i];
			if ( tap.IsValid() && tap.Feed == this )
			{
				var go = tap.GameObject;
				if ( !go.IsDestroyed && (_grips && go.IsRoot || _fire && go.Components.Get<Player>() is not null) ) continue;
				tap.Feed = null;
				tap.Destroy();
			}
			_taps.RemoveAt( i );
		}
	}

	void Attach( GameObject go )
	{
		if ( go is null || !go.IsValid() || go.IsDestroyed || _taps.Count >= 4352 || go.Scene != _hub.Scene ) return;
		var tap = go.Components.Get<SBWorldSignalTap>();
		if ( tap is not null && tap.Feed == this ) return;
		if ( tap is null )
		{
			tap = go.Components.Create<SBWorldSignalTap>();
			tap.Flags = tap.Flags | ComponentFlags.NotNetworked | ComponentFlags.NotSaved;
		}
		tap.Feed = this;
		_taps.Add( tap );
	}

	public void Watch( GameObject hit )
	{
		if ( _grips && hit.Components.GetInAncestorsOrSelf<Rigidbody>() is not null ) Attach( hit.Root );
	}

	public void SpawnPlayer( Player player )
	{
		if ( _fire && player is not null && player.IsValid() ) Attach( player.GameObject );
	}

	public void Update()
	{
		if ( _remover is not null ) ClearTool();
		if ( _readers.Count == 0 || _hub.Scene.IsLoading ) return;
		var now = RealTime.Now;
		if ( _fire && now >= _players )
		{
			_players = now + 1f;
			if ( !_grips ) Prune();
			var seen = 0;
			foreach ( var player in _hub.Scene.GetAllComponents<Player>() )
			{
				if ( ++seen > 256 ) break;
				SpawnPlayer( player );
			}
		}
		if ( _grips && now >= _scan && _cursor >= _bodies.Count )
		{
			Prune();
			_scan = now + 10f;
			_cursor = 0;
			_bodies.Clear();
			foreach ( var body in _hub.Scene.GetAllComponents<Rigidbody>() )
			{
				if ( _bodies.Count >= 16384 ) break;
				_bodies.Add( body );
			}
		}
		var end = Math.Min( _cursor + 128, _bodies.Count );
		while ( _cursor < end )
		{
			var body = _bodies[_cursor++];
			if ( body.IsValid() ) Attach( body.GameObject.Root );
		}
		if ( _ammo ) Poll();
		if ( _batch && _combat is not null ) _combat.Tick( _batchScripts );
		if ( _projectiles && RealTime.NowDouble >= _nextProjectile )
		{
			_nextProjectile = RealTime.NowDouble + 0.1;
			var seen = 0;
			var scene = _hub.Scene;
			foreach ( var projectile in scene.GetAllComponents<ProjectileEntity>() )
			{
				if ( ++seen > 32 ) break;
				var actor = projectile.Instigator;
				if ( actor is not null && actor.IsValid() ) Projectile( actor.Network.Owner, projectile.GameObject );
			}
			seen = 0;
			foreach ( var explosive in scene.GetAllComponents<TimedExplosive>() )
			{
				if ( ++seen > 32 ) break;
				Projectile( SBGameContacts.PlayerOwner( explosive.Attacker ), explosive.GameObject );
			}
		}
	}

	void Projectile( Connection owner, GameObject item )
	{
		if ( owner is null || !item.WorldPosition.IsFinite ) return;
		for ( int i = _readers.Count - 1; i >= 0; i-- )
		{
			var view = _readers[i];
			if ( !view.WatchProjectiles || !view.Listening( "observe.projectile" ) ) continue;
			var id = SBMotion.Visible( view.Script, owner );
			if ( id is null ) continue;
			var key = view.Objects.Observe( item );
			if ( key != "" ) view.Emit( "observe.projectile", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( key ) }, item );
		}
	}

	void Poll()
	{
		_frame++;
		var walked = 0;
		var inspected = 0;
		foreach ( var inventory in _hub.Scene.GetAllComponents<PlayerInventory>() )
		{
			if ( ++walked > 256 || inspected >= 2048 ) break;
			var owner = inventory.Network.Owner;
			if ( owner is null ) continue;
			foreach ( var item in inventory.Items )
			{
				if ( ++inspected > 2048 ) break;
				if ( item is not BaseCombatWeapon gun || !gun.IsValid() || !gun.UsesAmmo ) continue;
				var id = gun.GameObject.Id;
				if ( !_samples.ContainsKey( id ) ) _samples[id] = new SBWorldSignalAmmo();
				if ( _samples[id].Sample( _frame, owner, gun ) ) Weapon( "combat.ammo", owner, gun );
				if ( !_ammo ) return;
			}
		}
		_expired.Clear();
		foreach ( var id in _samples.Keys ) if ( _samples[id].Frame != _frame ) _expired.Add( id );
		foreach ( var id in _expired ) _samples.Remove( id );
	}

	public void WeaponEvent( Connection owner, BaseCombatWeapon weapon, bool reload )
	{
		if ( !_fire ) return;
		if ( !reload && _batch && _combat is not null && weapon is not null && weapon.IsValid() )
		{
			WeaponIdentity( weapon.GameObject, out var wid, out var wname );
			_combat.OnShot( owner, wid, wname, false );
		}
		if ( !reload ) Weapon( "combat.fired", owner, weapon );
		if ( weapon.IsValid() ) Weapon( reload ? "weapon.reload" : "weapon.fired", owner, weapon );
	}

	void WeaponIdentity( GameObject go, out string id, out string name )
	{
		id = "";
		name = "";
		if ( go is null || !go.IsValid() ) return;
		var gun = go.GetComponent<BaseCombatWeapon>( true );
		if ( gun is not null && gun.IsValid() )
		{
			if ( _readers.Count > 0 && _readers[0].Adapter?.ScriptWeapons() is SBGameWeapons provider )
			{
				var raw = provider.Identity( gun );
				id = raw.StartsWith( "class:" ) ? "class:" + SBWorldSignalSandbox.Label( raw.Substring( 6 ) ) : SBWorldSignalSandbox.Asset( raw );
			}
			// The ID keeps the object name: stored data is keyed by it. Only the shown name is the game's own.
			var label = SBWorldSignalSandbox.Label( gun.GameObject.Name );
			if ( id == "" ) id = label == "" ? "" : "object:" + label;
			name = SBWorldSignalSandbox.Label( SBWorldSignalEngineHub.WeaponTitle( gun, id, label ) );
			if ( string.IsNullOrWhiteSpace( name ) ) name = label;
			return;
		}
		name = SBWorldSignalSandbox.Label( go.Name );
		id = name == "" ? "" : "object:" + name;
	}

	// A handler can fail and detach itself synchronously. Walk backwards and never reuse another VM's object key.
	void Weapon( string name, Connection owner, BaseCombatWeapon gun )
	{
		for ( int i = _readers.Count - 1; i >= 0; i-- )
		{
			var view = _readers[i];
			if ( !view.Listening( name ) ) continue;
			var id = view.Id( owner );
			if ( id == "" ) continue;
			var key = view.Objects.Observe( gun.GameObject );
			if ( key != "" ) view.Emit( name, new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( key ) }, gun.GameObject );
		}
	}

	public void Grip( GameObject root, Connection who, string mode, IPhysgunEvent.GrabEvent beam, PlayerCarryEvent hand )
	{
		if ( !_grips || who is null || _pending.Count >= 512 ) return;
		var request = new SBWorldSignalRequest { Root = root, Actor = who, Mode = mode, Beam = beam, Hand = hand };
		var dropped = beam is null && hand is null;
		var name = dropped ? "gripState.dropped" : "gripState.request";
		var queued = false;
		Request = request;
		try
		{
			for ( int i = _readers.Count - 1; i >= 0; i-- )
			{
				var view = _readers[i];
				if ( !view.WatchGrips ) continue;
				if ( !dropped && (view.Script.Listens( "gripState.settled" ) || view.Script.Listens( "observe.grab" )) ) queued = true;
				if ( dropped ) Grab( view, request );
				if ( !view.Listening( name ) || !view.Objects.Visible( root ) ) continue;
				var id = view.Id( who );
				if ( id == "" ) continue;
				var arg = dropped ? SBDataValue.Bool( mode == "throw" ) : SBDataValue.Text( mode );
				if ( !view.Emit( name, new List<SBValue> { new SBValue( "player", id ), arg }, root ) ) continue;
				if ( hand is not null ) hand.Cancelled = true;
				if ( beam is not null ) beam.Cancelled = true;
			}
		}
		finally { Request = null; }
		if ( queued && _grips ) _pending.Add( request );
	}

	static void Grab( SBWorldSignalSandbox view, SBWorldSignalRequest request )
	{
		if ( request.Cancelled || !view.Listening( "observe.grab" ) ) return;
		var id = SBMotion.Visible( view.Script, request.Actor );
		if ( id is null ) return;
		var key = view.Objects.Observe( request.Root );
		if ( key != "" ) view.Emit( "observe.grab", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( key ), SBDataValue.Text( request.Mode ) }, request.Root );
	}

	public void Settle()
	{
		if ( _pending.Count == 0 ) return;
		try
		{
			for ( int n = 0; n < _pending.Count; n++ )
			{
				Request = _pending[n];
				for ( int i = _readers.Count - 1; i >= 0; i-- )
				{
					var view = _readers[i];
					Grab( view, Request );
					if ( !view.Listening( "gripState.settled" ) || !view.Objects.Visible( Request.Root ) ) continue;
					var id = view.Id( Request.Actor );
					if ( id != "" ) view.Emit( "gripState.settled", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( Request.Mode ), SBDataValue.Bool( Request.Cancelled ) }, Request.Root );
				}
			}
		}
		finally { Request = null; _pending.Clear(); }
	}

	static bool Private( SBWorldSignalSandbox view, GameObject go ) => go is not null && go.IsValid() && !view.Objects.Visible( go );

	public void Damage( Component.IDamageable.DamageEvent e )
	{
		var info = e.DamageInfo;
		if ( info is null || e.Victim is null ) return;
		var previous = _hit;
		_hit = e;
		try
		{
			for ( int i = _readers.Count - 1; i >= 0; i-- )
			{
				var view = _readers[i];
				var damage = view.Listening( "combat.damage" );
				if ( !damage && !view.Listening( "combat.strike" ) ) continue;
				if ( !view.Objects.Visible( e.Victim ) || Private( view, e.Instigator ) || Private( view, info.Attacker ) || Private( view, info.Weapon ) ) continue;
				if ( damage && view.Emit( "combat.damage", new List<SBValue>(), e.Victim ) ) { e.Cancelled = true; break; }
				if ( !view.Listening( "combat.strike" ) || info.Weapon is null || !info.Weapon.IsValid() ) continue;
				var gun = info.Weapon.GetComponent<BaseCombatWeapon>( true );
				if ( gun is null || !gun.IsValid() || gun.Network.Owner is null || gun.Network.Owner != SBGameContacts.Source( e ) ) continue;
				var shooter = SBMotion.Visible( view.Script, gun.Network.Owner );
				if ( shooter is null ) continue;
				if ( view.Emit( "combat.strike", new List<SBValue> { new SBValue( "player", shooter ) }, e.Victim ) ) { e.Cancelled = true; break; }
			}
		}
		finally { _hit = previous; }
	}

	public void Hurt( Component.IDamageable.DamageEvent e )
	{
		var info = e.DamageInfo;
		if ( info is null || !float.IsFinite( e.AcceptedDamage ) || e.AcceptedDamage <= 0f ) return;
		if ( e.Victim is null || !e.Victim.IsValid() || e.Victim.IsDestroyed ) return;
		var victim = e.Victim.Components.Get<Player>()?.Network.Owner;
		if ( victim is null ) return;
		var source = SBGameContacts.Source( e );
		if ( _batch && _combat is not null && source is not null )
		{
			WeaponIdentity( info.Weapon, out var wid, out var wname );
			_combat.OnDamage( source, victim, e.Victim, wid, wname, info, e.AcceptedDamage );
		}
		var previous = _hit;
		_hit = e;
		try
		{
			for ( int i = _readers.Count - 1; i >= 0; i-- )
			{
				var view = _readers[i];
				if ( !view.Listening( "observe.hurt" ) || !view.Objects.Visible( e.Victim ) || Private( view, e.Instigator ) || Private( view, info.Attacker ) || Private( view, info.Weapon ) ) continue;
				var target = SBMotion.Visible( view.Script, victim );
				var actor = source is null ? "" : SBMotion.Visible( view.Script, source );
				if ( target is null || actor is null ) continue;
				view.Emit( "observe.hurt", new List<SBValue> { new SBValue( "player", target ), SBDataValue.Text( actor ), SBDataValue.Number( e.AcceptedDamage ) }, e.Victim );
			}
		}
		finally { _hit = previous; }
	}

	public void Death( Player victim, PlayerDiedParams death )
	{
		if ( victim is null || !victim.IsValid() ) return;
		if ( _batch && _combat is not null )
		{
			WeaponIdentity( death.Weapon, out var wid, out var wname );
			_combat.OnDeath( victim.Network.Owner, SBGameContacts.PlayerOwner( death.Instigator ), wid, wname, "", null, death.Tags );
		}
		var previous = _death;
		_death = death;
		try
		{
			for ( int i = _readers.Count - 1; i >= 0; i-- )
			{
				var view = _readers[i];
				if ( !view.Listening( "combat.died" ) && !view.Listening( "player.death" ) || Private( view, death.Instigator ) || Private( view, death.Weapon ) ) continue;
				var id = view.Id( victim.Network.Owner );
				if ( id == "" ) continue;
				var by = view.Id( SBGameContacts.PlayerOwner( death.Instigator ) );
				if ( view.Listening( "combat.died" ) ) view.Emit( "combat.died", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( by ) }, victim.GameObject );
				if ( view.Listening( "player.death" ) ) view.Emit( "player.death", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( by ), SBDataValue.Text( view.Objects.Observe( death.Weapon ) ) }, victim.GameObject );
			}
		}
		finally { _death = previous; }
	}

	public bool Tag( SBWorldSignalSandbox view, string tag )
	{
		if ( tag.Length == 0 || tag.Length > 64 || !SuperuserKey.IsValid( tag ) ) return false;
		if ( view.Script.EventName == "combat.died" ) return _death.Tags is not null && _death.Tags.Has( tag );
		return HasHit( view ) && (_hit.DamageInfo.Tags.Has( tag ) || _hit.DamageInfo.Hitbox?.Tags is TagSet htags && htags.Has( tag ));
	}

	bool HasHit( SBWorldSignalSandbox view ) => _hit is not null && (view.Script.EventName == "combat.damage" || view.Script.EventName == "combat.strike" || view.Script.EventName == "observe.hurt");

	public string HitField( SBWorldSignalSandbox view, string field )
	{
		var death = view.Script.EventName == "combat.died";
		if ( !death && !HasHit( view ) ) return "";
		var source = death ? _death.Instigator : _hit.Instigator;
		var info = death ? null : _hit.DamageInfo;
		var weapon = death ? _death.Weapon : info.Weapon;
		switch ( field )
		{
			case "instigator": return view.Objects.Observe( source );
			case "weapon": return view.Objects.Observe( weapon );
			case "victim": return view.Objects.Observe( view.Script.Subject );
			case "target": return view.Id( SBGameContacts.PlayerOwner( view.Script.Subject ) );
			case "source": return view.Id( death ? SBGameContacts.PlayerOwner( source ) : SBGameContacts.Source( _hit ) );
			case "shooter":
				var gun = weapon is null || !weapon.IsValid() ? null : weapon.GetComponent<BaseCombatWeapon>( true );
				return gun is null ? "" : view.Id( gun.Network.Owner );
		}
		if ( info is null ) return "";
		if ( field == "attacker" ) return view.Objects.Observe( info.Attacker );
		if ( field == "amount" ) return SBWorldSignalSandbox.Number( info.Damage );
		if ( field == "impulse" ) return info.Impulse.HasValue ? SBWorldSignalSandbox.Point( info.Impulse.Value ) : "";
		if ( field == "bone" || field == "boneLocal" ) return SBObservationSandbox.Bone( view, _hit.Victim, info, field );
		if ( field == "position" ) return SBWorldSignalSandbox.Point( info.Position );
		if ( field == "origin" ) return SBWorldSignalSandbox.Point( info.Origin );
		return "";
	}

	public void Blast( ExplosionEvent e )
	{
		if ( !float.IsFinite( e.Radius ) || !e.Position.IsFinite ) return;
		for ( int i = _readers.Count - 1; i >= 0; i-- )
		{
			var view = _readers[i];
			if ( !view.Listening( "combat.blast" ) || Private( view, e.Attacker ) || Private( view, e.Source ) ) continue;
			view.Emit( "combat.blast", new List<SBValue> { SBDataValue.Text( SBWorldSignalSandbox.Point( e.Position ) ), SBDataValue.Number( e.Radius ) }, e.Source );
		}
	}

	void ClearTool()
	{
		_remover = null;
		_before.Clear();
		_owners.Clear();
		_removed.Clear();
	}

	public void Tool( IToolActionEvents.ActionData e )
	{
		if ( _remover is not null ) ClearTool();
		if ( !(e.Tool is RemoverTool) ) return;
		foreach ( var view in _readers )
		{
			if ( !view.Script.Program.Capabilities.Contains( "toolInfo.removed" ) || !view.Listening( "toolInfo.applied" ) || view.Id( e.Player ) == "" ) continue;
			_remover = e.Player;
			var seen = 0;
			foreach ( var claim in _hub.Scene.GetAllComponents<Ownable>() )
			{
				if ( ++seen > 4096 ) break;
				var root = claim.GameObject;
				if ( !root.IsRoot || root.IsDestroyed || root.Tags.Has( "world" ) || root.Components.Get<Player>() is not null ) continue;
				_before.Add( root );
				_owners.Add( claim.Owner );
			}
			break;
		}
	}

	void Removals()
	{
		for ( int i = 0; i < _before.Count && _removed.Count < 64; i++ )
			if ( _before[i].IsDestroyed ) _removed.Add( i );
	}

	public string Removed( SBWorldSignalSandbox view, int index, string field )
	{
		if ( view.Script.EventName != "toolInfo.applied" || index < 0 || index >= _removed.Count || _remover is null ) return "";
		var slot = _removed[index];
		var root = _before[slot];
		var owner = _owners[slot];
		if ( view.Hidden( owner ) || view.Hidden( root.Network.Owner ) ) return "";
		if ( field == "name" ) return SBWorldSignalSandbox.Label( root.Name );
		if ( field == "owner" ) return view.Id( owner );
		if ( field == "selectable" && view.Scan() ) return SBWorldSignalSandbox.Bool( SBWorldSignalScene.Selectable( root, _remover ) );
		return "";
	}

	public bool DenyWeld( Connection actor, string tool, GameObject first, GameObject second, Vector3 start, Vector3 end )
	{
		const string name = "toolInfo.weld";
		for ( int i = _readers.Count - 1; i >= 0; i-- )
		{
			var view = _readers[i];
			if ( !view.Script.Listens( name ) ) continue;
			var id = view.Id( actor );
			if ( id == "" ) continue;
			if ( !view.Listening( name ) ) return true;
			var a = view.Objects.Observe( first );
			var b = view.Objects.Observe( second );
			// Flatgrass and other compiled maps hide their world collision objects. Expose
			// the public surface hit, not a handle or the position of an arbitrary hidden entity.
			var firstMap = MapSelection( first, a );
			var secondMap = MapSelection( second, b );
			if ( view.Emit( name, new List<SBValue> {
				new SBValue( "player", id ), SBDataValue.Text( a ), SBDataValue.Text( b ),
				SBDataValue.Text( a != "" || firstMap ? SBWorldSignalSandbox.Point( start ) : "" ),
				SBDataValue.Text( b != "" || secondMap ? SBWorldSignalSandbox.Point( end ) : "" ),
				SBDataValue.Bool( firstMap ), SBDataValue.Bool( secondMap )
			}, a == "" ? null : first, tool ) ) return true;
		}
		return false;
	}

	static bool MapSelection( GameObject item, string key )
	{
		if ( key != "" ) return SBWorldSignalScene.MapFixture( item );
		return !item.Network.Active && (item.Tags.Has( "world" ) || item.Root.Tags.Has( "world" ));
	}

	public void Placed( Connection actor, List<GameObject> objects, ISpawner source, ToolMode tool )
	{
		var count = objects is null ? 0 : objects.Count;
		if ( _grips )
		{
			for ( int i = 0; i < count && i < 512; i++ )
			{
				var item = objects[i];
				if ( item is not null && item.IsValid() && !item.IsDestroyed && item.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) is not null ) Attach( item.Root );
			}
		}
		if ( actor is null ) return;
		var name = tool is null ? "spawnInfo.placed" : "toolInfo.applied";
		Created = objects;
		Spawner = source;
		try
		{
			if ( tool is RemoverTool && actor == _remover ) Removals();
			for ( int i = _readers.Count - 1; i >= 0; i-- )
			{
				var view = _readers[i];
				var optional = tool is null ? "observe.spawn" : "observe.tool";
				if ( view.Listening( optional ) )
				{
					var who = SBMotion.Visible( view.Script, actor );
					if ( who is not null )
					{
						var visible = 0;
						if ( tool is null )
							for ( int j = 0; j < count && j < 512; j++ ) if ( view.Objects.Visible( objects[j] ) ) visible++;
						if ( tool is not null || visible > 0 )
						{
							var value = tool is null ? SBDataValue.Int( visible ) : SBDataValue.Text( SBWorldSignalSandbox.Label( tool.Name ) );
							view.Emit( optional, new List<SBValue> { new SBValue( "player", who ), value }, null );
						}
					}
				}
				if ( !view.Listening( name ) ) continue;
				var id = view.Id( actor );
				if ( id == "" ) continue;
				var key = tool is null ? "" : tool.TypeDescription.ToString().ToLowerInvariant();
				view.Emit( name, new List<SBValue> { new SBValue( "player", id ), SBDataValue.Int( count ) }, count == 0 ? null : objects[0], key );
			}
		}
		finally
		{
			Created = null;
			Spawner = null;
			if ( tool is not null && _remover is not null ) ClearTool();
		}
	}
}
