/// <summary>
/// Applies the movement settings to the local player's controller, on their own machine (the one that moves them). The
/// original values come back when the player's entry is missing or the module stops. Reads the host's text again
/// only when it changes; otherwise a few comparisons a frame.
/// </summary>
public sealed class SuperuserGameplayMover
{
	PlayerController _controller;
	SuperuserGameplayOriginals _originals;
	int[] _values = new int[SuperuserGameplayMovement.Values];
	string _text;
	bool _hasEntry;

	/// <summary>The host: one player's movement settings, as published (speeds in units, times in milliseconds).</summary>
	public static void Values( Connection player, int[] values )
	{
		values[SuperuserGameplayMovement.Walk] = SuperuserGameplaySettings.Whole( SuperuserGameplaySettings.WalkSpeed, player, 2000 );
		values[SuperuserGameplayMovement.Run] = SuperuserGameplaySettings.Whole( SuperuserGameplaySettings.RunSpeed, player, 4000 );
		values[SuperuserGameplayMovement.Crouch] = SuperuserGameplaySettings.Whole( SuperuserGameplaySettings.CrouchSpeed, player, 2000 );
		values[SuperuserGameplayMovement.Jump] = SuperuserGameplaySettings.Whole( SuperuserGameplaySettings.JumpSpeed, player, 3000 );
		values[SuperuserGameplayMovement.Acceleration] = Milliseconds( SuperuserGameplaySettings.Acceleration, player );
		values[SuperuserGameplayMovement.Deceleration] = Milliseconds( SuperuserGameplaySettings.Deceleration, player );
		values[SuperuserGameplayMovement.Scale] = (int)Math.Round( SuperuserGameplayLimits.Scale( player, true ) * 100.0 );
	}

	static int Milliseconds( string key, Connection player ) => (int)Math.Clamp( Math.Round( (double)SuperuserGameplaySettings.Number( key, player ) * 1000.0 ), 0.0, 5000.0 );

	/// <summary>Every frame on every machine: the local player's controller follows their entry in <c>text</c>.</summary>
	public void Apply( string text )
	{
		var player = Player.FindLocalPlayer();
		var controller = player is null || !player.IsValid() ? null : player.Controller;
		if ( controller is null || !controller.IsValid() ) return;
		if ( controller != _controller )
		{
			_controller = controller;
			_originals = SuperuserGameplayOriginals.Of( controller.GameObject );
			_originals.RememberMovement( controller );
			_text = null;
			_hasEntry = false;
		}

		if ( text != _text )
		{
			_text = text;
			_hasEntry = SuperuserGameplayMovement.Find( text, SuperuserHostState.PlayerId( Connection.Local ), _values );
		}

		if ( _hasEntry ) SuperuserGameplayLimits.ClampScale( player.GameObject, _values[SuperuserGameplayMovement.Scale] / 100f );
		Set( controller, _hasEntry ? _values : null );
	}

	/// <summary>Puts the game's own values back on the controller this machine changed.</summary>
	public void Restore()
	{
		if ( _controller is null || !_controller.IsValid() || _originals is null ) return;
		Set( _controller, null );
	}

	void Set( PlayerController controller, int[] values )
	{
		var walk = SuperuserGameplayMovement.Value( values, SuperuserGameplayMovement.Walk, _originals.Walk );
		if ( controller.WalkSpeed != walk ) controller.WalkSpeed = walk;
		var run = SuperuserGameplayMovement.Value( values, SuperuserGameplayMovement.Run, _originals.Run );
		if ( controller.RunSpeed != run ) controller.RunSpeed = run;
		var crouch = SuperuserGameplayMovement.Value( values, SuperuserGameplayMovement.Crouch, _originals.Crouch );
		if ( controller.DuckedSpeed != crouch ) controller.DuckedSpeed = crouch;
		var jump = SuperuserGameplayMovement.Value( values, SuperuserGameplayMovement.Jump, _originals.Jump );
		if ( controller.JumpSpeed != jump ) controller.JumpSpeed = jump;
		var accelerate = SuperuserGameplayMovement.Value( values, SuperuserGameplayMovement.Acceleration, _originals.Acceleration );
		if ( controller.AccelerationTime != accelerate ) controller.AccelerationTime = accelerate;
		var decelerate = SuperuserGameplayMovement.Value( values, SuperuserGameplayMovement.Deceleration, _originals.Deceleration );
		if ( controller.DeaccelerationTime != decelerate ) controller.DeaccelerationTime = decelerate;
	}
}
