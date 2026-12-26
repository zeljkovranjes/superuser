/// <summary>Movement is simulated on the owning client. Leases expire even if a reload loses the host state.</summary>
public sealed class SBGameInput : GameObjectSystem, Component.ISceneStage
{
	SuperuserSandboxAdapter _adapter;
	Guid _body;
	Vector3 _anchor;
	float _radius;
	float _expires;
	float _movementExpires;
	SBGameMovement _movement;
	SBContactMotion _contact;
	List<Vector3> _velocities = new List<Vector3>();
	Guid _blastBody;
	float _blastAt;
	SuperuserSandboxAdapter _input;
	SBGameWeapons _weaponInput;
	Guid _leaseBody;
	float _leaseUntil;
	Vector3 _leaseAnchor;
	float _leaseRadius;
	bool _leaseDisarm;
	bool _sending;
	float _ping;
	float _find;
	string _noNoclip;
	bool _denyNoclip;

	public void Lease( SuperuserSandboxAdapter adapter, Guid body, Vector3 point, float radius, bool disarm, Vector3 velocity, Angles facing, bool turn )
	{
		var player = Local( body );
		if ( player is null ) return;
		_input = adapter;
		if ( radius < 0f )
		{
			if ( body != _leaseBody ) return;
			_leaseUntil = 0f;
			if ( turn )
			{
				Place( player, point );
				player.Controller.EyeAngles = facing;
			}
			player.Controller.Body.Velocity = velocity;
			return;
		}
		_leaseBody = body;
		_leaseUntil = RealTime.Now + 2.5f;
		_leaseAnchor = point;
		_leaseRadius = radius;
		_leaseDisarm = disarm;
		Confine();
	}

	void Confine()
	{
		if ( _leaseUntil <= RealTime.Now ) return;
		var player = Local( _leaseBody );
		if ( player is null || _input is null || !_input.IsValid() || _input.GameObject.IsDestroyed ) { _leaseUntil = 0f; return; }
		if ( _leaseRadius <= 0f || player.WorldPosition.Distance( _leaseAnchor ) > _leaseRadius ) Place( player, _leaseAnchor );
	}

	void SendGesture( int code )
	{
		if ( SuperuserHost.IsHostMachine() ) _input.Interactions?.Gesture( Connection.Local, code );
		else _input.RequestGesture( code );
	}

	void Gestures()
	{
		if ( Connection.Local is null || Connection.Local.IsDedicatedServer || Scene.IsEditor ) return;
		var now = RealTime.Now;
		if ( _input is null || !_input.IsValid() || _input.GameObject.IsDestroyed )
		{
			_sending = false;
			_leaseUntil = 0f;
			if ( now < _find ) return;
			_find = now + 1f;
			_input = SuperuserHost.Find( Scene )?.Adapter as SuperuserSandboxAdapter;
			if ( _input is null ) return;
		}
		_input.SpectateInput();
		if ( _noNoclip != _input.NoNoclip )
		{
			_noNoclip = _input.NoNoclip;
			_denyNoclip = !string.IsNullOrEmpty( _noNoclip ) && _noNoclip.Contains( Connection.Local.Id.ToString() );
		}
		if ( _denyNoclip )
		{
			Input.Clear( "noclip" );
			// Use Sandbox's toggle to end an active flight (including console toggles) and sync the movement mode.
			var local = Player.FindLocalPlayer();
			if ( local is not null && local.IsValid() && local.IsNoclipping ) Player.Noclip();
		}
		if ( now < _leaseUntil && Local( _leaseBody ) is not null )
		{
			Input.Clear( "noclip" );
			Input.Clear( "use" );
			Input.Clear( "drop" );
			Input.Clear( "die" );
			if ( _leaseDisarm ) _input.Quiet();
			if ( _leaseRadius <= 0f )
			{
				Input.AnalogMove = Vector3.Zero;
				Input.Clear( "jump" );
				Input.Clear( "duck" );
			}
			return;
		}
		if ( !_input.PlayerGestures ) { _sending = false; return; }
		var primary = Input.Down( "attack1" );
		var secondary = Input.Pressed( "attack2" );
		if ( !_sending && !Input.Pressed( "attack1" ) && !secondary ) return;
		var player = Player.FindLocalPlayer();
		var inventory = !SBGameActions.Movable( player, Connection.Local ) ? null : player.GetComponent<PlayerInventory>();
		var gun = inventory is null ? null : inventory.ActiveWeapon as Physgun;
		if ( gun is null || !gun.IsValid() || !gun.Enabled || gun._state.IsValid() || !primary && _sending )
		{
			if ( _sending ) SendGesture( 0 );
			_sending = false;
			return;
		}
		if ( !_sending )
		{
			if ( SBLeaseSpace.Aim( player ) is null ) return;
			if ( primary )
			{
				_sending = true;
				_ping = now + 0.3f;
				SendGesture( 1 );
			}
		}
		if ( secondary ) { SendGesture( 2 ); Input.Clear( "attack2" ); }
		if ( !_sending ) return;
		if ( Input.Pressed( "reload" ) ) { SendGesture( 3 ); Input.Clear( "reload" ); }
		if ( Input.MouseWheel.y != 0f )
		{
			SendGesture( Input.MouseWheel.y < 0f ? 5 : 6 );
			Input.MouseWheel = Vector2.Zero;
		}
		else if ( now >= _ping ) { SendGesture( 4 ); _ping = now + 0.3f; }
	}

	public SBGameInput( Scene scene ) : base( scene )
	{
	}

	public void Apply( SuperuserSandboxAdapter adapter, Guid body, string action, Vector3 position, float radius )
	{
		if ( action == "unfreeze" || action == "resetmovement" )
		{
			if ( _body != body || _adapter != adapter ) return;
			if ( action == "unfreeze" ) _expires = 0f;
			else RestoreMovement();
			return;
		}
		var player = Local( body );
		if ( player is null || !position.IsFinite ) return;
		if ( action == "exitnoclip" )
		{
			// Sandbox only exposes a toggle. Never turn flight on if the player already landed.
			if ( player.IsNoclipping ) Player.Noclip();
			return;
		}
		if ( action == "move" )
		{
			Place( player, position );
			return;
		}
		if ( action != "freeze" && action != "jail" ) return;
		Bind( adapter, body );
		_anchor = position;
		_radius = radius;
		_expires = RealTime.Now + 3f;
		Constrain( player );
	}

	public void Movement( SuperuserSandboxAdapter adapter, Guid body, Vector3 speed, Vector3 timing )
	{
		var player = Local( body );
		if ( player is null ) return;
		Bind( adapter, body );
		if ( _contact is not null ) _contact.Restore();
		_movement ??= new SBGameMovement();
		_movement.Apply( player.Controller, speed, timing );
		_movementExpires = RealTime.Now + 3f;
		if ( _contact is not null && _contact.Local() == player ) _contact.Apply( player );
	}

	public void Contact( SuperuserSandboxAdapter adapter, Guid body, Vector3 speed, float gravity, Guid weapon, Vector3 anchor, float duration )
	{
		var player = Player.FindLocalPlayer();
		if ( player is null || !player.IsValid() || player.GameObject.Id != body || player.Network.Owner != Connection.Local ) return;
		if ( _contact is not null && (_contact.Body != body || _contact.Adapter != adapter) ) ReleaseContact();
		if ( speed == Vector3.One && gravity == 1f && weapon == Guid.Empty && duration <= 0f )
		{
			ReleaseContact();
			return;
		}
		_contact ??= new SBContactMotion { Body = body, Adapter = adapter };
		_contact.Speed = speed;
		_contact.Gravity = gravity;
		_contact.Weapon = weapon;
		_contact.Anchor = anchor;
		_contact.FrozenUntil = RealTime.Now + duration;
		_contact.Until = RealTime.Now + 3f;
		_contact.Apply( player );
	}

	void ReleaseContact()
	{
		if ( _contact is not null ) _contact.Restore();
		_contact = null;
	}

	public void Blast( Guid body, bool begin )
	{
		var player = Local( body );
		if ( player is null ) return;
		if ( _blastBody != body || RealTime.Now - _blastAt > 0.5f ) _velocities.Clear();
		_blastBody = body;
		_blastAt = RealTime.Now;
		if ( begin )
		{
			if ( _velocities.Count < 32 ) _velocities.Add( player.Controller.Body.Velocity );
			return;
		}
		if ( _velocities.Count == 0 ) return;
		player.Controller.Body.Velocity = _velocities[_velocities.Count - 1];
		_velocities.RemoveAt( _velocities.Count - 1 );
	}

	void Bind( SuperuserSandboxAdapter adapter, Guid body )
	{
		if ( _body != body || _adapter != adapter ) ReleaseAdmin();
		_adapter = adapter;
		_body = body;
	}

	static Player Local( Guid body )
	{
		var player = Player.FindLocalPlayer();
		if ( Connection.Local is null || !SBGameActions.Movable( player, Connection.Local ) || player.GameObject.Id != body ) return null;
		return player;
	}

	void Constrain( Player player )
	{
		if ( _radius <= 0f || player.WorldPosition.Distance( _anchor ) > _radius ) Place( player, _anchor );
	}

	static void Place( Player player, Vector3 position )
	{
		player.Controller.WishVelocity = Vector3.Zero;
		player.Controller.Body.Velocity = Vector3.Zero;
		if ( player.WorldPosition.Distance( position ) < 0.1f ) return;
		player.WorldPosition = position;
		player.Transform.ClearInterpolation();
	}

	void RestoreMovement()
	{
		if ( _contact is not null ) _contact.Restore();
		if ( _movement is not null ) _movement.Restore();
		_movement = null;
	}

	public void Release()
	{
		_input = null;
		_sending = false;
		_leaseUntil = 0f;
		ReleaseContact();
		_velocities.Clear();
		ReleaseAdmin();
	}

	void ReleaseAdmin()
	{
		RestoreMovement();
		_adapter = null;
		_expires = 0f;
	}

	// Clear actions before the controller reads them. Never disable the controller or change its input settings.
	public void Start()
	{
		if ( _contact is not null && !_contact.Start() ) ReleaseContact();
		if ( !Networking.IsHost ) SuperuserPropProtectionNet.Find( Scene )?.BeforeTools();
		Gestures();
		_weaponInput = _input is not null && _input.IsValid() ? _input.Weapons : null;
		if ( _weaponInput is not null ) _weaponInput.BeforeInput();
		if ( _adapter is null ) return;
		if ( !_adapter.IsValid() || _adapter.GameObject.IsDestroyed || Local( _body ) is null )
		{
			ReleaseAdmin();
			return;
		}
		if ( _movement is not null && RealTime.Now >= _movementExpires ) RestoreMovement();
		if ( RealTime.Now >= _expires )
		{
			if ( _movement is null ) _adapter = null;
			return;
		}
		Input.Clear( "noclip" );
		Input.Clear( "use" );
		Input.Clear( "attack1" );
		Input.Clear( "attack2" );
		Input.Clear( "reload" );
		if ( _radius > 0f ) return;
		Input.AnalogMove = Vector3.Zero;
		Input.Clear( "jump" );
		Input.Clear( "duck" );
	}

	public void End()
	{
		if ( _weaponInput is not null ) _weaponInput.AfterInput();
		_weaponInput = null;
		Confine();
		if ( _contact is not null && RealTime.Now < _contact.FrozenUntil )
		{
			var frozen = Local( _contact.Body );
			if ( frozen is not null ) Place( frozen, _contact.Anchor );
		}
		if ( _adapter is null || RealTime.Now >= _expires ) return;
		var player = Local( _body );
		if ( player is not null ) Constrain( player );
	}
}
