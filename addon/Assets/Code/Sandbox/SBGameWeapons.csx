/// <summary>Scene-local host and prediction service. The only wire is the host's current validated sparse set.
/// A client has no RPC for supplying IDs, addresses, stats, owners, prefabs or shots.</summary>
public sealed class SBGameWeapons : SBWeaponHost
{
	const string Waiting = "Waiting for a weapon resource.";
	SuperuserSandboxAdapter _adapter;
	SBWeaponCatalog _catalog = new SBWeaponCatalog();
	Dictionary<string, SBWeaponPlan> _plans = new Dictionary<string, SBWeaponPlan>();
	Dictionary<BaseCombatWeapon, SBWeaponInstance> _applied = new Dictionary<BaseCombatWeapon, SBWeaponInstance>();
	List<BaseCombatWeapon> _dead = new List<BaseCombatWeapon>();
	List<SBWeaponInstance> _resized = new List<SBWeaponInstance>();
	List<BaseCombatWeapon> _placing = new List<BaseCombatWeapon>();
	HashSet<BaseCombatWeapon> _rejected = new HashSet<BaseCombatWeapon>();
	SBWeaponEffects _effects = new SBWeaponEffects();
	SBWeaponInput _input = new SBWeaponInput();
	float _sweep;
	float _retry;
	string _wire = "";
	string _lastError = "";
	bool _context;
	string _incoming;
	List<SBStatItem> _attempted;
	Dictionary<string, Dictionary<string, string>> _changes;
	List<string> _icons = new List<string>();
	Dictionary<string, Texture> _images = new Dictionary<string, Texture>();
	Task _index;

	public SBGameWeapons( SuperuserSandboxAdapter adapter )
	{
		_adapter = adapter;
	}

	public override List<SBStatItem> Items() => _catalog.Snapshot( _adapter.Scene );
	public override bool Ready( Dictionary<string, Dictionary<string, string>> selection, bool refresh ) => _catalog.Discover( _adapter.Scene, selection, refresh );
	public override bool Scanning() => _catalog.Busy;
	public string Identity( BaseCombatWeapon gun ) => _catalog.Identify( gun );
	public bool Installed( string id ) => _catalog.Entries.ContainsKey( id );
	public string RequiredMount( string id ) => _catalog.Required.ContainsKey( id ) ? _catalog.Required[id] : "";
	public string EntityPath( string id ) => _catalog.Entities.ContainsKey( id ) ? _catalog.Entities[id] : "";

	// Only the installed catalog and active overrides. Don't discover, instantiate or serialize an unknown weapon here.
	public string Observation( BaseCombatWeapon gun, string field )
	{
		var id = SBGameExports.Path( gun.GameObject );
		if ( id == "" || !_catalog.Entries.ContainsKey( id ) ) return "";
		var schema = _catalog.Entries[id];
		if ( field == "class" ) return SBWorldSignalSandbox.Label( schema.Type );
		var plan = _plans.ContainsKey( id ) ? _plans[id] : null;
		if ( field == "penetration" ) return plan is not null && plan.Number( "ballistics.penetration", 0f ) > 0 ? "true" : "";
		if ( field != "headMultiplier" || !schema.Fields.ContainsKey( "damage.head" ) ) return "";
		return plan is not null && plan.Has( "damage.head" ) ? SBWorldSignalSandbox.Number( plan.Number( "damage.head", 0f ) ) : schema.Fields["damage.head"].Info.Default;
	}

	public string Live( BaseCombatWeapon gun, string field )
	{
		_catalog.Active( gun );
		var id = Identity( gun );
		if ( !_catalog.Entries.ContainsKey( id ) || !_catalog.Entries[id].Fields.ContainsKey( field ) ) return "";
		var binding = _catalog.Entries[id].Fields[field];
		if ( binding.Path is not null ) return SBWeaponField.Text( binding.Read( gun ) );
		if ( _plans.ContainsKey( id ) && _plans[id].Has( field ) ) return SBWeaponField.Text( _plans[id].Values[field] );
		return binding.Info.Default;
	}

	public override Texture Image( string id )
	{
		if ( _catalog.Entries.ContainsKey( id ) )
		{
			var gun = _catalog.Entries[id].Template;
			return gun is not null && gun.IsValid() ? gun.DisplayIcon : null;
		}
		if ( SuperuserHost.IsHostMachine() || id.StartsWith( "class:" ) ) return null;
		if ( _images.ContainsKey( id ) ) return _images[id];
		if ( !_icons.Contains( id ) ) _icons.Add( id );
		return null;
	}

	public override bool PendingImage( string id ) => _icons.Contains( id );

	// A remote administrator may have no prediction overrides or loaded templates at all.
	// Rendering a list must not synchronously build one prefab per visible row.
	void NextImage()
	{
		var id = _icons[0];
		if ( id.StartsWith( "mount://" ) )
		{
			var end = id.IndexOf( '/', 8 );
			var game = end > 8 ? Sandbox.Mounting.Directory.Get( id.Substring( 8, end - 8 ) ) : null;
			if ( game is not null && game.IsMounted && !game.IsIndexed )
			{
				_index ??= game.PrepareAsync();
				if ( !_index.IsCompleted ) return;
			}
		}
		_index = null;
		_icons.RemoveAt( 0 );
		_images[id] = null;
		try
		{
			var gun = SBWeaponCatalog.Load( id );
			if ( gun is not null && gun.IsValid() ) _images[id] = gun.DisplayIcon;
		}
		catch ( Exception e ) { Log.Warning( "Superuser: cannot read weapon icon " + id + ": " + e.Message ); }
	}

	public override string Check( string id, Dictionary<string, string> fields )
	{
		if ( !SuperuserHost.IsHostMachine() ) return "Only the host can validate a weapon.";
		if ( !_catalog.Entries.ContainsKey( id ) ) Items();
		if ( !_catalog.Entries.ContainsKey( id ) ) return "That weapon is no longer installed.";
		return new SBWeaponPlan().Prepare( _catalog.Entries[id], fields );
	}

	public override string Equip( Connection actor, string id )
	{
		if ( !SuperuserHost.IsHostMachine() || actor is null || actor.IsDedicatedServer || Connection.Find( actor.Id ) != actor ) return "A connected player is required.";
		if ( !_catalog.Entries.ContainsKey( id ) ) return "That weapon is no longer installed.";
		var actorBody = Player.FindForConnection( actor );
		if ( actorBody is null || !actorBody.IsValid() || actorBody.Health < 1 || actorBody.Network.Owner != actor ) return "Spawn first to test this weapon.";
		var inventory = actorBody.GetComponent<PlayerInventory>();
		if ( inventory is null || !inventory.IsValid() ) return "This player has no inventory.";
		var gun = Held( inventory, id );
		if ( gun is null )
		{
			var template = _catalog.Entries[id].Template;
			if ( template is null || !template.IsValid() ) return "That runtime-only weapon has no registered pickup prefab.";
			var slot = _plans.ContainsKey( id ) ? (int)_plans[id].Number( "inventory.preferredslot", -1f ) : -1;
			if ( slot >= inventory.MaxSlots || slot >= 0 && inventory.GetSlot( slot ) is not null ) slot = -1;
			if ( !inventory.Pickup( template.GameObject, slot, true ) ) return "Sandbox refused the pickup. Check permissions and free slots.";
			gun = Held( inventory, id );
		}
		if ( gun is null || !gun.IsValid() ) return "The inventory did not accept that weapon.";
		Pickup( gun );
		if ( _rejected.Contains( gun ) ) return "The weapon refused its active overrides.";
		if ( inventory.ActiveWeapon != gun ) inventory.SwitchWeapon( gun );
		return inventory.ActiveWeapon == gun ? "" : "The weapon is in your inventory, but switching was refused.";
	}

	BaseCombatWeapon Held( PlayerInventory inventory, string id )
	{
		foreach ( var gun in inventory.Weapons ) if ( Identity( gun ) == id ) return gun;
		return null;
	}

	public override string Replace( Dictionary<string, Dictionary<string, string>> overrides )
	{
		if ( !SuperuserHost.IsHostMachine() ) return "Only the host can update weapons.";
		if ( overrides.Count == 0 )
		{
			if ( _plans.Count == 0 && _adapter.WeaponStats == "" ) return "";
			var restoreError = Restore();
			if ( restoreError != "" ) return restoreError;
			FinishResize();
			_plans.Clear();
			_context = false;
			_wire = "";
			_adapter.WeaponStats = "";
			return "";
		}
		var wire = SBStatWire.Export( overrides );
		// Discovering another gun must not reset clip state or redo the inventory sweep for unchanged plans.
		if ( wire == _wire && CurrentPlans() ) return "";
		var problem = Install( overrides );
		if ( problem != "" ) return problem;
		_adapter.WeaponStats = wire;
		_wire = wire;
		return "";
	}

	bool CurrentPlans()
	{
		foreach ( var id in _plans.Keys )
			if ( !_catalog.Entries.ContainsKey( id ) || _catalog.Entries[id] != _plans[id].Schema ) return false;
		return true;
	}

	string Install( Dictionary<string, Dictionary<string, string>> changes )
	{
		Items();
		var next = new Dictionary<string, SBWeaponPlan>();
		var pending = false;
		foreach ( var id in changes.Keys )
		{
			if ( !_catalog.Entries.ContainsKey( id ) )
			{
				if ( SuperuserHost.IsHostMachine() ) return "A weapon is no longer installed: " + id;
				pending = true;
				continue;
			}
			var plan = new SBWeaponPlan();
			var problem = plan.Prepare( _catalog.Entries[id], changes[id] );
			if ( problem != "" ) return problem;
			next[id] = plan;
		}
		var previous = _plans;
		var error = SetPlans( next );
		if ( error != "" )
		{
			var rollback = SetPlans( previous );
			if ( rollback != "" ) Log.Warning( "Superuser: failed to restore previous weapon stats: " + rollback );
			return error;
		}
		return pending ? Waiting : "";
	}

	string SetPlans( Dictionary<string, SBWeaponPlan> next )
	{
		var problem = Restore();
		if ( problem != "" ) return problem;
		_plans = next;
		_context = false;
		foreach ( var plan in next.Values ) if ( plan.Contextual ) _context = true;
		try
		{
			Sweep( true );
			FinishResize();
			foreach ( var item in _applied.Values ) item.ClampClip();
			_effects.Configure( next );
		}
		catch ( Exception e ) { return "Weapon update failed: " + e.Message; }
		return "";
	}

	void FinishResize()
	{
		foreach ( var item in _resized ) if ( item.Gun.IsValid() ) item.ClampClip();
		_resized.Clear();
	}

	string Restore()
	{
		_input.Reset();
		_effects.Clear();
		var problem = "";
		foreach ( var item in _applied.Values )
		{
			if ( item.Plan.Has( "ammo.clipmaxsize" ) || item.Plan.Has( "secondary.clipsize" ) ) _resized.Add( item );
			var error = item.Restore();
			if ( error != "" ) problem = error;
		}
		_placing.Clear();
		_applied.Clear();
		_rejected.Clear();
		return problem;
	}

	public override void Release()
	{
		_catalog.Cancel();
		_icons.Clear();
		_images.Clear();
		_index = null;
		_incoming = null;
		_attempted = null;
		_changes = null;
		_retry = 0f;
		Restore();
		FinishResize();
		_plans.Clear();
		_context = false;
		_wire = "";
		if ( SuperuserHost.IsHostMachine() && _adapter.IsValid() ) _adapter.WeaponStats = "";
	}

	void Receive( string wire )
	{
		if ( string.IsNullOrEmpty( wire ) ) { Release(); return; }
		var error = "";
		try
		{
			if ( wire != _incoming )
			{
				_changes = SBStatWire.ReadChanges( JsonNode.Parse( wire ) as JsonObject );
				_incoming = wire;
				_attempted = null;
			}
			if ( !Ready( _changes, true ) ) return;
			var items = Items();
			// If an addon isn't installed here, retain the compatible predictions while waiting.
			// Only repeat the transaction when a pickup, remount or a new host packet changes the inputs.
			if ( _attempted == items )
			{
				_retry = RealTime.Now + 2f;
				return;
			}
			error = Install( _changes );
			_attempted = error == Waiting ? items : null;
		}
		catch ( Exception e ) { error = e.Message; }
		if ( error == "" )
		{
			_wire = wire;
			_incoming = null;
			_changes = null;
		}
		else
		{
			_retry = RealTime.Now + 2f;
			if ( _lastError != error ) Log.Warning( "Superuser: weapon prediction: " + error );
		}
		_lastError = error;
	}

	void Track( BaseCombatWeapon gun, bool transaction )
	{
		if ( gun is null || !gun.IsValid() || gun.GameObject.IsDestroyed || gun.Scene != _adapter.Scene || gun.GameObject is PrefabScene || _applied.ContainsKey( gun ) || _rejected.Contains( gun ) ) return;
		var id = Identity( gun );
		if ( !_plans.ContainsKey( id ) ) return;
		var item = new SBWeaponInstance();
		try
		{
			var plan = _plans[id];
			if ( plan.Custom && SBWeaponCatalog.ClassName( gun.Serialize() as JsonObject ) != plan.Schema.Type ) throw new Exception( "The weapon class has changed." );
			item.Apply( gun, plan );
			_applied.Add( gun, item );
			if ( !transaction ) item.ClampClip();
		}
		catch ( Exception e )
		{
			item.Restore();
			if ( transaction ) throw new Exception( id + ": " + e.Message );
			_rejected.Add( gun );
			Log.Warning( "Superuser: cannot apply " + id + ": " + e.Message );
		}
	}

	// OnAdding runs before the engine seeds clips and shared ammo. A template is never a live target.
	public void Pickup( BaseCombatWeapon gun )
	{
		if ( gun is null || !gun.IsValid() || gun.Scene != _adapter.Scene ) return;
		_catalog.Observe( gun );
		if ( _plans.Count == 0 ) return;
		Track( gun, false );
		// OnAdding has already selected its slot. Move only a newly accepted pickup to an otherwise empty slot.
		if ( SuperuserHost.IsHostMachine() && gun.Inventory is null && _applied.ContainsKey( gun ) && _applied[gun].Plan.Has( "inventory.preferredslot" ) )
			_placing.Add( gun );
	}

	void PlacePickups()
	{
		foreach ( var gun in _placing )
		{
			if ( !gun.IsValid() || gun.GameObject.IsDestroyed || gun.Inventory is not PlayerInventory inventory ) continue;
			var slot = gun.PreferredSlot;
			if ( slot < 0 || slot >= inventory.MaxSlots || slot == gun.Slot || inventory.GetSlot( slot ) is not null ) continue;
			if ( gun.Slot >= 0 && inventory.GetSlot( gun.Slot ) == gun ) inventory.MoveSlot( gun.Slot, slot );
		}
		_placing.Clear();
	}

	public void Switching( BaseCombatWeapon gun )
	{
		_catalog.Observe( gun );
		if ( _plans.Count > 0 ) Track( gun, false );
	}

	void Sweep( bool transaction )
	{
		_sweep = RealTime.Now + 0.25f;
		foreach ( var gun in _applied.Keys )
		{
			if ( !gun.IsValid() || gun.GameObject.IsDestroyed ) { _dead.Add( gun ); continue; }
			try { _applied[gun].Refresh(); }
			catch ( Exception e )
			{
				Log.Warning( "Superuser: cannot refresh " + Identity( gun ) + ": " + e.Message );
				_applied[gun].Restore();
				_rejected.Add( gun );
				_dead.Add( gun );
			}
		}
		foreach ( var gun in _dead ) _applied.Remove( gun );
		_dead.Clear();
		if ( _rejected.Count > 0 ) _rejected.RemoveWhere( g => !g.IsValid() );
		if ( _plans.Count == 0 ) return;
		foreach ( var gun in _adapter.Scene.GetAllComponents<BaseCombatWeapon>() ) Track( gun, transaction );
		// Scene.GetAllComponents deliberately omits holstered (disabled) items.
		foreach ( var inventory in _adapter.Scene.GetAllComponents<BaseInventoryComponent>() )
			foreach ( var item in inventory.Items ) if ( item is BaseCombatWeapon gun ) Track( gun, transaction );
	}

	public void Update()
	{
		_catalog.Step();
		if ( !SuperuserHost.IsHostMachine() )
		{
			var wire = _adapter.WeaponStats;
			if ( _incoming is not null && _incoming != wire )
			{
				_catalog.Cancel();
				// A partially installed packet superseded the previous plan, even if the host reverts.
				if ( _attempted is not null ) _wire = _incoming;
				_incoming = null;
				_attempted = null;
				_changes = null;
				_retry = 0f;
			}
			if ( _wire != wire && (string.IsNullOrEmpty( wire ) || !_catalog.Busy && RealTime.Now >= _retry) ) Receive( wire );
			else if ( !_catalog.Busy && _icons.Count > 0 ) NextImage();
		}
		if ( _plans.Count == 0 ) return;
		if ( _placing.Count > 0 ) PlacePickups();
		if ( RealTime.Now >= _sweep ) Sweep( false );
		if ( _context ) foreach ( var entry in _applied.Values ) if ( entry.Plan.Contextual && entry.Gun.IsValid() ) entry.Context();
		if ( SuperuserHost.IsHostMachine() ) _effects.Projectiles( _adapter.Scene );
	}

	public void BeforeInput()
	{
		if ( _plans.Count == 0 || Connection.Local is null || Connection.Local.IsDedicatedServer ) return;
		var player = Player.FindLocalPlayer();
		var inventory = player is null || !player.IsValid() ? null : player.GetComponent<PlayerInventory>();
		var gun = inventory is null ? null : inventory.ActiveWeapon;
		if ( gun is null || !gun.IsValid() || player.Health < 1f || player.Network.Owner != Connection.Local ) { _input.Reset(); return; }
		Track( gun, false );
		var current = _applied.ContainsKey( gun ) ? _applied[gun] : null;
		if ( current is not null && current.Plan.Contextual ) current.Context();
		_input.Start( player, gun, current is null ? null : current.Plan );
	}

	public void AfterInput() { _input.End(); }
	public void Exploding( ExplosionEvent e ) { _effects.Exploding( e ); }
	public void Damaging( Component.IDamageable.DamageEvent e, Player victim ) { _effects.Damage( e, victim, _plans, _catalog ); }
	public void Penetrate( Component.IDamageable.DamageEvent e ) { _effects.Penetrate( e, _plans, _catalog ); }
}
