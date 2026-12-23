/// <summary>Generic host-only engine fallback for combat and damage events when a game adapter provides no ScriptWorld.</summary>
public sealed class SBWorldSignalEngine : SBWorldSignalGame
{
	const int MaxKeys = 256;
	const int MaxEventsPerSecond = 512;
	public SBInstance Script;
	public SuperuserHost Host;
	public bool WatchFire;
	public bool WatchBatch;
	SBWorldSignalEngineHub _hub;
	Dictionary<GameObject, string> _keys = new Dictionary<GameObject, string>();
	Dictionary<string, GameObject> _byKey = new Dictionary<string, GameObject>();
	Dictionary<BaseCombatWeapon, string> _weaponTypes = new Dictionary<BaseCombatWeapon, string>();
	string _salt;
	float _until;
	int _events;

	public static bool Interested( SBInstance script )
	{
		if ( script is null ) return false;
		return script.ListensAfterRun( "combat.batch" ) || script.ListensAfterRun( "combat.summary" )
			|| script.ListensAfterRun( "combat.fired" ) || script.ListensAfterRun( "weapon.fired" )
			|| script.ListensAfterRun( "combat.damage" ) || script.ListensAfterRun( "combat.strike" )
			|| script.ListensAfterRun( "observe.hurt" ) || script.ListensAfterRun( "combat.died" )
			|| script.ListensAfterRun( "player.death" );
	}

	public override void Start( SBInstance script, SuperuserHost host )
	{
		Script = script;
		Host = host;
		WatchBatch = script.ListensAfterRun( "combat.batch" ) || script.ListensAfterRun( "combat.summary" );
		WatchFire = WatchBatch || script.ListensAfterRun( "combat.fired" ) || script.ListensAfterRun( "weapon.fired" );
		_hub = SBWorldSignalEngineHub.Join( this );
	}

	public override void FlushCombat() => _hub?.FlushCombat();

	public override void Stop()
	{
		_hub?.Leave( this );
		_hub = null;
		_keys.Clear();
		_byKey.Clear();
		_weaponTypes.Clear();
	}

	public bool Listening( string name )
	{
		if ( !Script.Listens( name ) || !Script.State.IsReady || Host.State != Script.State || Host.Scene != Game.ActiveScene || Host.Scene.IsLoading || !SuperuserHost.IsHostMachine() ) return false;
		if ( RealTime.Now >= _until ) { _until = RealTime.Now + 1f; _events = 0; }
		return _events < MaxEventsPerSecond;
	}

	public bool Hidden( Connection connection )
	{
		if ( connection is null || Script.State.Vanish.Count == 0 ) return false;
		var id = SuperuserHostState.PlayerId( connection );
		if ( id is null || !Script.State.Vanish.IsVanished( id ) ) return false;
		var by = SuperuserHostState.PlayerId( Script.Caller );
		return by is null || !Script.State.Vanish.MayFind( Script.State, by );
	}

	public string Id( Connection connection ) => connection is null || Hidden( connection ) ? "" : SuperuserHostState.PlayerId( connection ) ?? "";

	public string Observe( GameObject go )
	{
		if ( go is null || !go.IsValid() || go.IsDestroyed ) return "";
		if ( _keys.ContainsKey( go ) ) return _keys[go];
		if ( _keys.Count >= MaxKeys ) { _keys.Clear(); _byKey.Clear(); }
		_salt ??= SuperuserNetworkHash.NewRandom();
		var key = SuperuserNetworkHash.Hash( _salt, go.Id.ToString( "N" ) );
		_keys[go] = key;
		_byKey[key] = go;
		return key;
	}

	public GameObject Resolve( string key )
	{
		if ( string.IsNullOrEmpty( key ) || !_byKey.ContainsKey( key ) ) return null;
		var go = _byKey[key];
		if ( go is null || !go.IsValid() || go.IsDestroyed ) { _byKey.Remove( key ); return null; }
		return go;
	}

	public override string ObservationKey( GameObject item ) => Observe( item );

	public bool Emit( string name, List<SBValue> args, GameObject subject )
	{
		_events++;
		var previous = Script.Subject;
		Script.Subject = subject;
		try { return Script.Observer( name, args ); }
		finally { Script.Subject = previous; }
	}

	public override SBValue Call( string name, List<SBValue> args )
	{
		if ( name == "combat.hit" ) return SBDataValue.Text( _hub?.HitField( this, args[0].Text ) ?? "" );
		if ( name == "combat.tag" ) return SBDataValue.Bool( _hub is not null && _hub.Tag( this, args[0].Text ) );
		if ( name == "combat.read" ) return SBDataValue.Text( ReadWeapon( args[0].Text, args[1].Text ) );
		if ( SBWorldSignalCatalog.Optional( name ) )
		{
			if ( name == "observe.near" ) return SBDataValue.Int( 0 );
			return name == "combat.tag" ? SBDataValue.Bool( false ) : SBDataValue.Text( "" );
		}
		throw new Exception( "This game does not support world observations." );
	}

	static string CleanLabel( string value ) => SBChatText.Clean( value ?? "", 64 );
	static string Num( double value ) => double.IsFinite( value ) ? SuperuserArgumentParser.Format( value ) : "";
	static string Pt( Vector3 v ) => v.IsFinite ? Num( v.x ) + "," + Num( v.y ) + "," + Num( v.z ) : "";

	string WeaponClass( BaseCombatWeapon gun )
	{
		if ( _weaponTypes.ContainsKey( gun ) ) return _weaponTypes[gun];
		if ( _weaponTypes.Count >= MaxKeys ) _weaponTypes.Clear();
		var data = gun.Serialize() as JsonObject;
		var raw = data is null || data["__type"] is null ? "" : data["__type"].GetValue<string>();
		var dot = raw.LastIndexOf( '.' );
		var label = CleanLabel( dot >= 0 && dot + 1 < raw.Length ? raw.Substring( dot + 1 ) : raw );
		_weaponTypes[gun] = label;
		return label;
	}

	string ReadWeapon( string key, string field )
	{
		var go = Resolve( key );
		if ( go is null ) return "";
		var gun = go.GetComponent<BaseCombatWeapon>( true );
		var owner = gun is not null && gun.IsValid() ? gun.Network.Owner : go.Root?.Network.Owner;
		if ( Hidden( owner ) ) return "";
		if ( gun is not null && gun.IsValid() )
		{
			var cls = WeaponClass( gun );
			switch ( field )
			{
				case "id": return cls == "" ? "object:" + CleanLabel( gun.GameObject.Name ) : "class:" + cls.ToLowerInvariant();
				case "class": return cls;
				case "name": return CleanLabel( string.IsNullOrWhiteSpace( gun.GameObject.Name ) ? cls : gun.GameObject.Name );
				case "owner": return Id( gun.Network.Owner );
				case "origin": return Pt( gun.AimRay.Position );
				case "direction": return Pt( gun.AimRay.Forward );
				case "usesAmmo": return gun.UsesAmmo ? "true" : "false";
				case "delay": return Num( gun.PrimaryDelay );
				case "range": return Num( gun.Ballistics.Range );
				case "pellets": return Num( gun.Ballistics.Pellets );
				case "damage": return Num( gun.Ballistics.Damage );
				case "kind": return gun.UsesAmmo ? "gun" : "melee";
				default: return "";
			}
		}
		switch ( field )
		{
			case "id": return "object:" + CleanLabel( go.Name );
			case "class": return CleanLabel( go.Name );
			case "name": return CleanLabel( go.Name );
			case "owner": return Id( owner );
			default: return "";
		}
	}
}

/// <summary>Shared host-only engine damage & weapon event subscription. Destroyed when its last reader leaves.</summary>
public sealed class SBWorldSignalEngineHub : Component, Component.IDamageable.IEvents
{
	List<SBWorldSignalEngine> _readers = new List<SBWorldSignalEngine>();
	List<SBWorldSignalEngineTap> _taps = new List<SBWorldSignalEngineTap>();
	SBCombatFeed _combat;
	List<SBInstance> _batchScripts = new List<SBInstance>();
	Dictionary<BaseCombatWeapon, string> _weaponTypes = new Dictionary<BaseCombatWeapon, string>();
	Component.IDamageable.DamageEvent _hit;
	Component.IDamageable.DeathEvent _death;
	float _nextScan;

	public static SBWorldSignalEngineHub Join( SBWorldSignalEngine reader )
	{
		var home = reader.Host.GameObject;
		var hub = home.Components.Get<SBWorldSignalEngineHub>();
		if ( hub is null || !hub.IsValid() )
		{
			hub = home.Components.Create<SBWorldSignalEngineHub>();
			hub.Flags = hub.Flags | ComponentFlags.NotNetworked | ComponentFlags.NotSaved;
		}
		if ( !hub._readers.Contains( reader ) ) hub._readers.Add( reader );
		if ( reader.WatchBatch )
		{
			hub._combat ??= new SBCombatFeed( reader.Host );
			if ( !hub._batchScripts.Contains( reader.Script ) ) hub._batchScripts.Add( reader.Script );
		}
		return hub;
	}

	public void FlushCombat()
	{
		if ( _combat is not null && _batchScripts.Count > 0 ) _combat.FlushNow( _batchScripts );
	}

	public void Leave( SBWorldSignalEngine reader )
	{
		_readers.Remove( reader );
		_batchScripts.Clear();
		for ( int i = 0; i < _readers.Count; i++ )
			if ( _readers[i].WatchBatch ) _batchScripts.Add( _readers[i].Script );
		if ( _batchScripts.Count == 0 ) { _combat?.Clear(); _combat = null; }
		if ( _readers.Count == 0 ) Destroy();
	}

	protected override void OnDestroy()
	{
		_batchScripts.Clear();
		_combat?.Clear();
		_combat = null;
		_weaponTypes.Clear();
		for ( int i = _taps.Count - 1; i >= 0; i-- )
		{
			var tap = _taps[i];
			if ( tap is not null && tap.IsValid() ) tap.Destroy();
		}
		_taps.Clear();
		_readers.Clear();
	}

	protected override void OnUpdate()
	{
		if ( !Networking.IsHost ) return;
		if ( _combat is not null && _batchScripts.Count > 0 ) _combat.Tick( _batchScripts );
		if ( RealTime.Now < _nextScan ) return;
		_nextScan = RealTime.Now + 0.5f;
		var needFire = false;
		for ( int i = 0; i < _readers.Count; i++ )
			if ( _readers[i].WatchFire ) { needFire = true; break; }
		if ( !needFire ) return;
		for ( int i = _taps.Count - 1; i >= 0; i-- )
			if ( _taps[i] is null || !_taps[i].IsValid() ) _taps.RemoveAt( i );
		foreach ( var controller in Scene.GetAllComponents<PlayerController>() )
		{
			if ( controller is null || !controller.IsValid() || controller.GameObject.IsDestroyed ) continue;
			var owner = controller.Network.Owner;
			if ( owner is null ) continue;
			var existing = controller.GameObject.Components.Get<SBWorldSignalEngineTap>();
			if ( existing is not null && existing.IsValid() ) continue;
			var tap = controller.GameObject.Components.Create<SBWorldSignalEngineTap>();
			tap.Flags = tap.Flags | ComponentFlags.NotNetworked | ComponentFlags.NotSaved;
			tap.Hub = this;
			_taps.Add( tap );
		}
	}

	/// <summary>
	/// The name the game shows for a weapon, or its object name when there is none or only a translation key, which scripts
	/// can't look up. The object name also stays when it alone tells an explosive apart, or stands in for a missing ID.
	/// </summary>
	public static string WeaponTitle( BaseCombatWeapon gun, string id, string label )
	{
		var title = gun.DisplayName;
		if ( id == "" || string.IsNullOrWhiteSpace( title ) || title.StartsWith( "#" ) ) return label;
		return SBCombatPulls.IsExplosive( id, title, null ) == SBCombatPulls.IsExplosive( id, label, null ) ? title : label;
	}

	void WeaponIdentity( GameObject go, out string id, out string name )
	{
		id = "";
		name = "";
		if ( go is null || !go.IsValid() ) return;
		var gun = go.GetComponent<BaseCombatWeapon>( true );
		if ( gun is not null && gun.IsValid() )
		{
			string cls;
			if ( !_weaponTypes.ContainsKey( gun ) )
			{
				if ( _weaponTypes.Count >= 256 ) _weaponTypes.Clear();
				var data = gun.Serialize() as JsonObject;
				var raw = data is null || data["__type"] is null ? "" : data["__type"].GetValue<string>();
				var dot = raw.LastIndexOf( '.' );
				cls = SBChatText.Clean( dot >= 0 && dot + 1 < raw.Length ? raw.Substring( dot + 1 ) : raw, 64 );
				_weaponTypes[gun] = cls;
			}
			else cls = _weaponTypes[gun];
			id = cls == "" ? "object:" + SBChatText.Clean( gun.GameObject.Name, 64 ) : "class:" + cls.ToLowerInvariant();
			var label = SBChatText.Clean( string.IsNullOrWhiteSpace( gun.GameObject.Name ) ? cls : gun.GameObject.Name, 64 );
			name = SBChatText.Clean( WeaponTitle( gun, id, label ), 64 );
			if ( string.IsNullOrWhiteSpace( name ) ) name = label;
			return;
		}
		name = SBChatText.Clean( go.Name, 64 );
		id = name == "" ? "" : "object:" + name;
	}

	public void WeaponAttack( Connection shooter, BaseCombatWeapon weapon )
	{
		if ( !Networking.IsHost || shooter is null || weapon is null || !weapon.IsValid() ) return;
		if ( _combat is not null && _batchScripts.Count > 0 )
		{
			WeaponIdentity( weapon.GameObject, out var wid, out var wname );
			_combat.OnShot( shooter, wid, wname, false );
		}
		for ( int i = _readers.Count - 1; i >= 0; i-- )
		{
			var view = _readers[i];
			if ( !view.WatchFire || view.Hidden( shooter ) ) continue;
			var id = view.Id( shooter );
			if ( id == "" ) continue;
			var key = view.Observe( weapon.GameObject );
			if ( view.Listening( "combat.fired" ) ) view.Emit( "combat.fired", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( key ) }, weapon.GameObject );
			if ( view.Listening( "weapon.fired" ) ) view.Emit( "weapon.fired", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( key ) }, weapon.GameObject );
		}
	}

	static Connection PlayerVictim( GameObject victim )
	{
		if ( victim is null || !victim.IsValid() || victim.IsDestroyed ) return null;
		var controller = victim.Components.GetInAncestorsOrSelf<PlayerController>();
		return controller is not null && controller.IsValid() ? controller.Network.Owner : null;
	}

	static Connection PlayerSource( GameObject instigator, DamageInfo info )
	{
		var controller = ControllerOwner( instigator ) ?? ControllerOwner( info?.Attacker );
		if ( controller is not null ) return controller;
		var weapon = info?.Weapon;
		if ( weapon is not null && weapon.IsValid() && !weapon.IsDestroyed )
		{
			var gun = weapon.GetComponent<BaseCombatWeapon>( true );
			if ( gun is not null && gun.IsValid() && gun.Network.Owner is not null ) return gun.Network.Owner;
			return ControllerOwner( weapon );
		}
		return null;
	}

	static Connection ControllerOwner( GameObject go )
	{
		if ( go is null || !go.IsValid() || go.IsDestroyed ) return null;
		var controller = go.Components.GetInAncestorsOrSelf<PlayerController>() ?? go.Components.GetInDescendantsOrSelf<PlayerController>();
		return controller is not null && controller.IsValid() && controller.Active ? controller.Network.Owner : null;
	}

	public void OnDamaging( Component.IDamageable.DamageEvent e )
	{
		if ( !Networking.IsHost || e is null || e.Cancelled || e.DamageInfo is null || e.Victim is null ) return;
		var previous = _hit;
		_hit = e;
		try
		{
			var info = e.DamageInfo;
			var source = PlayerSource( e.Instigator, info );
			for ( int i = _readers.Count - 1; i >= 0; i-- )
			{
				var view = _readers[i];
				var damage = view.Listening( "combat.damage" );
				var strike = view.Listening( "combat.strike" );
				if ( !damage && !strike ) continue;
				if ( view.Hidden( source ) || view.Hidden( PlayerVictim( e.Victim ) ) ) continue;
				if ( damage && view.Emit( "combat.damage", new List<SBValue>(), e.Victim ) ) { e.Cancelled = true; break; }
				if ( !strike || info.Weapon is null || !info.Weapon.IsValid() ) continue;
				var gun = info.Weapon.GetComponent<BaseCombatWeapon>( true );
				var shooter = gun is not null && gun.IsValid() ? gun.Network.Owner : source;
				if ( shooter is null || shooter != source ) continue;
				var id = view.Id( shooter );
				if ( id == "" ) continue;
				if ( view.Emit( "combat.strike", new List<SBValue> { new SBValue( "player", id ) }, e.Victim ) ) { e.Cancelled = true; break; }
			}
		}
		finally { _hit = previous; }
	}

	public void OnDamaged( Component.IDamageable.DamageEvent e )
	{
		if ( !Networking.IsHost || e is null || e.Cancelled || e.DamageInfo is null || !float.IsFinite( e.AcceptedDamage ) || e.AcceptedDamage <= 0f ) return;
		var victim = PlayerVictim( e.Victim );
		if ( victim is null ) return;
		var source = PlayerSource( e.Instigator, e.DamageInfo );
		if ( _combat is not null && _batchScripts.Count > 0 && source is not null )
		{
			WeaponIdentity( e.DamageInfo.Weapon, out var wid, out var wname );
			_combat.OnDamage( source, victim, e.Victim, wid, wname, e.DamageInfo, e.AcceptedDamage );
		}
		var previous = _hit;
		_hit = e;
		try
		{
			for ( int i = _readers.Count - 1; i >= 0; i-- )
			{
				var view = _readers[i];
				if ( !view.Listening( "observe.hurt" ) || view.Hidden( victim ) || view.Hidden( source ) ) continue;
				var target = view.Id( victim );
				if ( target == "" ) continue;
				var actor = source is null ? "" : view.Id( source );
				view.Emit( "observe.hurt", new List<SBValue> { new SBValue( "player", target ), SBDataValue.Text( actor ), SBDataValue.Number( e.AcceptedDamage ) }, e.Victim );
			}
		}
		finally { _hit = previous; }
	}

	public void OnDied( Component.IDamageable.DeathEvent e )
	{
		if ( !Networking.IsHost || e is null || e.Victim is null ) return;
		var victim = PlayerVictim( e.Victim );
		if ( victim is null ) return;
		var source = PlayerSource( e.Instigator, e.DamageInfo );
		if ( _combat is not null && _batchScripts.Count > 0 )
		{
			GameObject wgo = e.DamageInfo is null ? null : e.DamageInfo.Weapon;
			WeaponIdentity( wgo, out var wid, out var wname );
			_combat.OnDeath( victim, source, wid, wname, e.DamageInfo?.Hitbox?.Bone?.Name ?? "", e.DamageInfo?.Hitbox?.Tags, e.DamageInfo?.Tags );
		}
		var previous = _death;
		_death = e;
		try
		{
			for ( int i = _readers.Count - 1; i >= 0; i-- )
			{
				var view = _readers[i];
				if ( !view.Listening( "combat.died" ) && !view.Listening( "player.death" ) || view.Hidden( victim ) || view.Hidden( source ) ) continue;
				var id = view.Id( victim );
				if ( id == "" ) continue;
				var by = source is null ? "" : view.Id( source );
				if ( view.Listening( "combat.died" ) ) view.Emit( "combat.died", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( by ) }, e.Victim );
				if ( view.Listening( "player.death" ) ) view.Emit( "player.death", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( by ), SBDataValue.Text( view.Observe( e.DamageInfo?.Weapon ) ) }, e.Victim );
			}
		}
		finally { _death = previous; }
	}

	public bool Tag( SBWorldSignalEngine view, string tag )
	{
		if ( tag.Length == 0 || tag.Length > 64 || !SuperuserKey.IsValid( tag ) ) return false;
		if ( view.Script.EventName == "combat.died" ) return _death?.DamageInfo?.Tags is not null && _death.DamageInfo.Tags.Has( tag );
		return HasHit( view ) && (_hit.DamageInfo.Tags.Has( tag ) || _hit.DamageInfo.Hitbox?.Tags is TagSet htags && htags.Has( tag ));
	}

	bool HasHit( SBWorldSignalEngine view ) => _hit is not null && (view.Script.EventName == "combat.damage" || view.Script.EventName == "combat.strike" || view.Script.EventName == "observe.hurt");

	static string Num( double value ) => double.IsFinite( value ) ? SuperuserArgumentParser.Format( value ) : "";
	static string Pt( Vector3 v ) => v.IsFinite ? Num( v.x ) + "," + Num( v.y ) + "," + Num( v.z ) : "";

	public string HitField( SBWorldSignalEngine view, string field )
	{
		var death = view.Script.EventName == "combat.died";
		if ( !death && !HasHit( view ) ) return "";
		var info = death ? _death?.DamageInfo : _hit.DamageInfo;
		var instigator = death ? _death?.Instigator : _hit.Instigator;
		var weapon = info?.Weapon;
		switch ( field )
		{
			case "instigator": return view.Observe( instigator );
			case "weapon": return view.Observe( weapon );
			case "victim": return view.Observe( view.Script.Subject );
			case "target": return view.Id( PlayerVictim( view.Script.Subject ) );
			case "source": return view.Id( PlayerSource( instigator, info ) );
			case "shooter":
				var gun = weapon is null || !weapon.IsValid() ? null : weapon.GetComponent<BaseCombatWeapon>( true );
				return gun is null ? view.Id( PlayerSource( instigator, info ) ) : view.Id( gun.Network.Owner );
		}
		if ( info is null ) return "";
		if ( field == "attacker" ) return view.Observe( info.Attacker );
		if ( field == "amount" ) return Num( info.Damage );
		if ( field == "bone" ) return SBChatText.Clean( info.Hitbox?.Bone?.Name ?? "", 64 );
		if ( field == "position" ) return Pt( info.Position );
		if ( field == "origin" ) return Pt( info.Origin );
		return "";
	}
}

/// <summary>Engine-only weapon attack tap attached to player bodies while a script listens for shots.</summary>
public sealed class SBWorldSignalEngineTap : Component, BaseCombatWeapon.IEvents
{
	public SBWorldSignalEngineHub Hub;
	public void OnWeaponEvent( BaseCombatWeapon weapon, string name )
	{
		if ( Hub is null || !Networking.IsHost || name != "attack" || weapon is null || !weapon.IsValid() ) return;
		var controller = GameObject.Components.Get<PlayerController>();
		var owner = controller is not null && controller.IsValid() && controller.Active ? controller.Network.Owner : null;
		if ( owner is null ) return;
		if ( weapon.Network.Owner is not null && weapon.Network.Owner != owner ) return;
		var holder = weapon.GameObject.Components.GetInAncestorsOrSelf<PlayerController>();
		if ( holder is not null && holder != controller ) return;
		Hub.WeaponAttack( owner, weapon );
	}
}
