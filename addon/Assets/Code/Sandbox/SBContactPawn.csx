/// <summary>Compose effects before touching Sandbox. Restoring one subscription must not release another's hold.</summary>
public sealed class SBContactPawn
{
	SBGameContacts _game;
	public Connection Owner;
	public Player Body;
	public Guid BodyId;
	public List<SBContactLease> Layers = new List<SBContactLease>();
	public List<ExplosionEvent> Blasts = new List<ExplosionEvent>();
	public bool BlockPush;
	public float FrozenUntil;
	Vector3 _anchor;
	BaseCombatWeapon _holstered;
	bool _deferEquip;
	Guid _checked;
	ToolMode _checkedMode;
	Vector3 _motion = Vector3.One;
	float _gravity = 1f;
	Guid _fire;
	int _ghost;
	float _renew;
	float _refresh;

	public SBContactPawn( SBGameContacts game, Connection owner, Player body )
	{
		_game = game;
		Owner = owner;
		Body = body;
		BodyId = body.GameObject.Id;
	}

	public bool Current() => Body.IsValid() && !Body.GameObject.IsDestroyed && Body.Health >= 1f && Body.Network.Owner == Owner && Connection.Find( Owner.Id ) == Owner && _game.Find( Owner ) == this;

	public bool Disarmed( string path )
	{
		foreach ( var layer in Layers ) if ( layer.Inside && layer.Denies( path ) ) return true;
		return false;
	}

	public void Remove( SBContactLease layer, bool stopping )
	{
		Layers.Remove( layer );
		// An exit and the next winner's enter run back to back. Keep the original selection
		// through that hand-off, rather than re-equipping into an as-yet unapplied restriction.
		_deferEquip = !stopping && Layers.Count == 0 && _holstered is not null && Current();
		Apply();
		if ( Layers.Count == 0 && !_deferEquip ) _game.Detach( this );
		_deferEquip = false;
	}

	public bool ChangedWeapon()
	{
		if ( !Current() ) return false;
		if ( FrozenUntil > RealTime.Now && SBGameActions.Movable( Body, Owner ) && Body.WorldPosition.Distance( _anchor ) > 2f )
		{
			Body.WorldPosition = _anchor;
			Body.Transform.ClearInterpolation();
		}
		var inventory = Body.GetComponent<PlayerInventory>();
		if ( inventory is null ) return false;
		var weapon = inventory.ActiveWeapon;
		if ( weapon is null || !weapon.IsValid() ) { _checked = Guid.Empty; return false; }
		return _checked != weapon.GameObject.Id || weapon is Toolgun gun && _checkedMode != gun.GetCurrentMode();
	}

	public void Enforce()
	{
		if ( Layers.Count == 0 )
		{
			Apply();
			if ( Layers.Count == 0 ) _game.Detach( this );
			return;
		}
		if ( !Current() ) return;
		var weapon = Equipped();
		for ( var i = Layers.Count - 1; i >= 0; i-- ) Layers[i].Probe( weapon );
		Apply();
	}

	// Inventory.Switch can also be called directly, bypassing the game's switch event. Recheck the actual item.
	void Check( PlayerInventory inventory, BaseCombatWeapon weapon )
	{
		_checked = weapon.GameObject.Id;
		_checkedMode = weapon is Toolgun gun ? gun.GetCurrentMode() : null;
		var deny = Disarmed( SBGameExports.Path( weapon.GameObject ) );
		foreach ( var layer in Layers ) if ( layer.Holster && layer.Weapon == _checked ) deny = true;
		if ( !deny ) { _holstered = null; return; }
		if ( _holstered is null || !_holstered.IsValid() ) _holstered = weapon;
		_checked = Guid.Empty;
		inventory.ForceHolster();
	}

	void Equipment()
	{
		var inventory = Body.GetComponent<PlayerInventory>();
		if ( inventory is null ) return;
		var weapon = inventory.ActiveWeapon;
		if ( weapon is not null && weapon.IsValid() ) { Check( inventory, weapon ); return; }
		_checked = Guid.Empty;
		if ( _holstered is null || !_holstered.IsValid() || _holstered.Inventory != inventory ) return;
		if ( Disarmed( SBGameExports.Path( _holstered.GameObject ) ) ) return;
		foreach ( var layer in Layers ) if ( layer.Holster && layer.Weapon == _holstered.GameObject.Id ) return;
		var previous = _holstered;
		_holstered = null;
		inventory.SwitchWeapon( previous );
	}

	public BaseCombatWeapon Equipped()
	{
		var inventory = Body.GetComponent<PlayerInventory>();
		if ( inventory is null ) return null;
		var weapon = inventory.ActiveWeapon;
		if ( weapon is not null && weapon.IsValid() ) return weapon;
		return _holstered is not null && _holstered.IsValid() && _holstered.Inventory == inventory ? _holstered : null;
	}

	public void Apply()
	{
		var adapter = _game.Adapter;
		if ( !SuperuserHost.IsHostMachine() || !adapter.IsValid() || adapter.GameObject.IsDestroyed || !Current() ) return;
		var speed = Vector3.One;
		var gravity = 1f;
		var ghost = 0;
		var fire = Guid.Empty;
		var freeze = 0f;
		BlockPush = false;
		foreach ( var layer in Layers )
		{
			if ( layer.FrozenUntil > RealTime.Now && layer.FrozenUntil > freeze )
			{
				freeze = layer.FrozenUntil;
				_anchor = layer.Anchor;
			}
			if ( !layer.Inside ) continue;
			speed = new Vector3( MathF.Min( 10f, speed.x * layer.Walk ), MathF.Min( 10f, speed.y * layer.Run ), MathF.Min( 10f, speed.z * layer.Jump ) );
			gravity = MathF.Min( 10f, gravity * layer.Gravity );
			ghost |= layer.Ghost;
			if ( layer.BlockPush ) BlockPush = true;
			if ( layer.Fire ) fire = layer.Weapon;
		}
		var changed = _motion != speed || _gravity != gravity || _fire != fire || FrozenUntil != freeze;
		_motion = speed;
		_gravity = gravity;
		_fire = fire;
		FrozenUntil = freeze;
		if ( changed || RealTime.Now >= _renew && (speed != Vector3.One || gravity != 1f || fire != Guid.Empty || freeze > 0f) )
		{
			_renew = RealTime.Now + 0.75f;
			var duration = Math.Clamp( freeze - RealTime.Now, 0f, 2.5f );
			using ( Rpc.FilterInclude( Owner ) ) adapter.ContactInput( BodyId, speed, gravity, fire, _anchor, duration );
		}
		if ( _ghost != ghost || ghost != 0 && RealTime.Now >= _refresh )
		{
			_ghost = ghost;
			_refresh = RealTime.Now + 1f;
			adapter.ContactCollision( Body.GameObject, ghost );
		}
		if ( !_deferEquip ) Equipment();
	}
}
