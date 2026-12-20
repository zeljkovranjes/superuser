/// <summary>Host overrides and the owner's matching lease. An unset stat never writes the game's value.</summary>
public sealed class SBGameMovement
{
	const int Count = 6;
	float[] _values = new float[] { -1f, -1f, -1f, -1f, -1f, -1f };
	float[] _original;
	PlayerController _controller;

	public static int Index( string stat )
	{
		switch ( stat )
		{
			case "walk": return 0;
			case "run": return 1;
			case "crouch": return 2;
			case "jump": return 3;
			case "acceleration": return 4;
			case "deceleration": return 5;
		}
		return -1;
	}

	public static float Read( PlayerController controller, int index )
	{
		switch ( index )
		{
			case 0: return controller.WalkSpeed;
			case 1: return controller.RunSpeed;
			case 2: return controller.DuckedSpeed;
			case 3: return controller.JumpSpeed;
			case 4: return controller.AccelerationTime;
			case 5: return controller.DeaccelerationTime;
		}
		return 0f;
	}

	public float Value( PlayerController controller, int index ) => _values[index] < 0f ? Read( controller, index ) : _values[index];

	public bool Set( string value )
	{
		var split = value.IndexOf( ':' );
		if ( split < 1 || split > 12 ) return false;
		var index = Index( value.Substring( 0, split ) );
		var text = value.Substring( split + 1 );
		if ( index < 0 || !SuperuserArgumentParser.IsNumber( text ) ) return false;
		var amount = SuperuserArgumentParser.ReadNumber( text );
		var maximum = index == 1 ? 4000 : index == 3 ? 3000 : index >= 4 ? 5 : 2000;
		if ( amount < 0 || amount > maximum ) return false;
		_values[index] = (float)amount;
		return true;
	}

	public void Send( SuperuserSandboxAdapter adapter, Connection owner, Guid body )
	{
		adapter.SendMovement( owner, body, new Vector3( _values[0], _values[1], _values[2] ), new Vector3( _values[3], _values[4], _values[5] ) );
	}

	// Only the local controller simulates movement. Save each changed value at first write, not at spawn.
	public void Apply( PlayerController controller, Vector3 speed, Vector3 timing )
	{
		if ( _controller != controller )
		{
			Restore();
			_controller = controller;
			_original = new float[Count];
		}
		Change( 0, speed.x );
		Change( 1, speed.y );
		Change( 2, speed.z );
		Change( 3, timing.x );
		Change( 4, timing.y );
		Change( 5, timing.z );
	}

	void Change( int index, float next )
	{
		var last = _values[index];
		if ( last < 0f && next < 0f ) return;
		_values[index] = next;
		var current = Read( _controller, index );
		if ( last < 0f || current != last ) _original[index] = current;
		var value = next < 0f ? _original[index] : next;
		if ( current == value ) return;
		switch ( index )
		{
			case 0: _controller.WalkSpeed = value; break;
			case 1: _controller.RunSpeed = value; break;
			case 2: _controller.DuckedSpeed = value; break;
			case 3: _controller.JumpSpeed = value; break;
			case 4: _controller.AccelerationTime = value; break;
			case 5: _controller.DeaccelerationTime = value; break;
		}
	}

	public void Restore()
	{
		if ( _controller is null ) return;
		for ( int i = 0; i < Count; i++ )
		{
			if ( _controller.IsValid() ) Change( i, -1f );
			else _values[i] = -1f;
		}
		_controller = null;
	}
}
