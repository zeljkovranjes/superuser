/// <summary>Multipliers sit above ordinary movement overrides. Only put back values this lease still owns.</summary>
public sealed class SBContactMotion
{
	PlayerController _controller;
	Rigidbody _physics;
	float[] _base = new float[4];
	float[] _last = new float[4];
	bool[] _applied = new bool[4];
	public Vector3 Speed = Vector3.One;
	public float Gravity = 1f;
	public Guid Weapon;
	public float FrozenUntil;
	public Vector3 Anchor;
	public float Until;
	public Guid Body;
	public SuperuserSandboxAdapter Adapter;

	public void Apply( Player player )
	{
		var controller = player.Controller;
		if ( controller is null || !controller.IsValid() || controller.Body is null || !controller.Body.IsValid() || !player.GameObject.IsRoot )
		{
			Restore();
			return;
		}
		if ( _controller != controller || _physics != controller.Body )
		{
			Restore();
			_controller = controller;
			_physics = controller.Body;
		}
		Scale( 0, Speed.x );
		Scale( 1, Speed.y );
		Scale( 2, Speed.z );
		Scale( 3, Gravity );
	}

	void Scale( int i, float factor )
	{
		if ( !_applied[i] && factor == 1f ) return;
		var current = i == 3 ? _physics.GravityScale : SBGameMovement.Read( _controller, i == 2 ? 3 : i );
		if ( !_applied[i] || current != _last[i] ) _base[i] = current;
		_applied[i] = factor != 1f;
		var value = _base[i] * factor;
		_last[i] = value;
		if ( value == current ) return;
		if ( i == 0 ) _controller.WalkSpeed = value;
		else if ( i == 1 ) _controller.RunSpeed = value;
		else if ( i == 2 ) _controller.JumpSpeed = value;
		else _physics.GravityScale = value;
	}

	public void Restore()
	{
		if ( _controller is null ) return;
		for ( var i = 0; i < 4; i++ )
		{
			if ( i == 3 ? _physics.IsValid() : _controller.IsValid() ) Scale( i, 1f );
			_applied[i] = false;
		}
		_controller = null;
		_physics = null;
	}

	public Player Local()
	{
		if ( RealTime.Now >= Until || Adapter is null || !Adapter.IsValid() || Adapter.GameObject.IsDestroyed ) return null;
		var player = Player.FindLocalPlayer();
		return player is not null && player.IsValid() && player.Health >= 1f && player.GameObject.Id == Body && player.Network.Owner == Connection.Local ? player : null;
	}

	public bool Start()
	{
		var player = Local();
		if ( player is null ) return false;
		Apply( player );
		if ( Weapon != Guid.Empty )
		{
			var inventory = player.GetComponent<PlayerInventory>();
			var weapon = inventory is null ? null : inventory.ActiveWeapon;
			if ( weapon is not null && weapon.IsValid() && weapon.GameObject.Id == Weapon )
			{
				Input.Clear( "attack1" );
				Input.Clear( "attack2" );
				if ( weapon is Toolgun ) Input.Clear( "reload" );
				if ( weapon.CanPrimaryAttack() ) weapon.SetNextPrimaryFire( 0.1f );
				if ( weapon.CanSecondaryAttack() ) weapon.SetNextSecondaryFire( 0.1f );
			}
		}
		if ( RealTime.Now < FrozenUntil )
		{
			Input.AnalogMove = Vector3.Zero;
			Input.Clear( "noclip" );
			Input.Clear( "use" );
			Input.Clear( "attack1" );
			Input.Clear( "attack2" );
			Input.Clear( "reload" );
			Input.Clear( "jump" );
			Input.Clear( "duck" );
		}
		return true;
	}
}
