/// <summary>
/// The host sees each volley and its aim, not the client's randomized pellet spread. Show that ray to the first
/// obstruction; damage claims have their own exact endpoints. Games can supply their bullet filters and sight state.
/// </summary>
public class CAnticheatWeaponView
{
	public virtual int Flags( PlayerController controller, BaseCombatWeapon weapon, bool grounded )
	{
		var flags = grounded ? CAnticheatClipBuffer.Grounded : 0;
		if ( controller.IsDucking ) flags |= CAnticheatClipBuffer.Ducked;
		return flags;
	}

	// Keep sampling the last target's actual motion after release, including while another item is active.
	public virtual void SampleProp( BaseCombatWeapon weapon, CAnticheatPropCapture capture, CAnticheatPropBuffer buffer, double now )
	{
		capture.Sample( buffer, now, Vector3.Zero, SuperuserReplayProps.Released );
	}

	public virtual SceneTrace Filter( BaseCombatWeapon weapon, SceneTrace trace )
	{
		return trace.IgnoreGameObjectHierarchy( weapon.GameObject.Root );
	}
}
