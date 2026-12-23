/// <summary>Adapter contract. Capture helpers are native-only; scripts receive bounded scalar projections.</summary>
public class SBWorldSignalGame
{
	const string Missing = "This game does not support world observations.";
	public virtual void Start( SBInstance script, SuperuserHost host ) => throw new Exception( Missing );
	public virtual void Stop() => throw new Exception( Missing );
	public virtual void FlushCombat() { }
	public virtual SBValue Call( string name, List<SBValue> args ) => throw new Exception( Missing );
	public virtual SuperuserCommandResult Execute( string name, List<SBValue> args, Connection caller, string permission ) => throw new Exception( Missing );
	// Detached sampler, like the replay capture helpers. No script or event context.
	public virtual string MotionField( GameObject body, string field ) => "";
	public virtual string ObservationKey( GameObject item ) => "";
	public virtual bool MapSolid( GameObject go ) => throw new Exception( Missing );
	public virtual Rigidbody Grip( BaseCombatWeapon weapon ) => throw new Exception( Missing );
	public virtual Vector3 GripOffset( BaseCombatWeapon weapon ) => throw new Exception( Missing );
	public virtual bool Pulling( BaseCombatWeapon weapon ) => throw new Exception( Missing );
	public virtual bool Aiming( BaseCombatWeapon weapon ) => throw new Exception( Missing );
	public virtual BBox MountBounds( Rigidbody body ) => throw new Exception( Missing );
	public virtual string MountTitle( Rigidbody body ) => throw new Exception( Missing );
}
