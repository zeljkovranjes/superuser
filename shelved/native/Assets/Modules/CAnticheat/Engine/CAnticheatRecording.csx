/// <summary>
/// The engine side of one track. Respawn replaces the controller, fire hook and inventory, not the ring.
/// The inventory gives its active item directly: no scene scan, weapon list, key formatting or name copies.
/// </summary>
public sealed class CAnticheatRecording
{
	public CAnticheatClipBuffer Buffer { get; private set; } = new CAnticheatClipBuffer();
	public double LastSeen { get; private set; }
	PlayerController _controller;
	CAnticheatFireHook _hook;
	BaseInventoryComponent _inventory;
	BaseCombatWeapon _active;
	CAnticheatGunTrack _gun = new CAnticheatGunTrack();
	CAnticheatPropCapture _prop = new CAnticheatPropCapture();
	string _name = "";
	double _inventoryAt;
	bool _grounded;

	public void Sample( CAnticheatModule module, CAnticheatWeaponView view, PlayerController controller, double now, Vector3 feet, Angles eyes, bool grounded )
	{
		if ( controller != _controller || _hook is null || !_hook.IsValid() )
		{
			Detach();
			_controller = controller;
			_hook = CAnticheatFireHook.Attach( controller.GameObject, module );
		}

		LastSeen = now;
		if ( !module.Config.CaptureReplays || !Buffer.Due( now ) ) return;
		_grounded = grounded;
		// Some games add the inventory after spawning the body, or don't use one at all.
		if ( (_inventory is null || !_inventory.IsValid()) && now >= _inventoryAt )
		{
			_inventory = controller.GameObject.Components.Get<BaseInventoryComponent>();
			_inventoryAt = now + 1.0;
		}

		var active = _inventory is null || !_inventory.IsValid() ? null : _inventory.ActiveItem as BaseCombatWeapon;
		if ( active is not null && !active.IsValid() ) active = null;
		if ( active != _active )
		{
			_active = active;
			_name = active is null ? "" : active.GameObject.Name ?? "";
		}

		var flags = view.Flags( controller, active, grounded );
		Buffer.Frame( now, feet, eyes, controller.Velocity + controller.GroundVelocity, _name, flags );
		_gun.Sample( Buffer, now, active );
		view.SampleProp( active, _prop, Buffer.Props, now );
	}

	public void Trace( double now, Vector3 start, Vector3 end, bool hit )
	{
		LastSeen = now;
		Buffer.Trace( now, start, end, hit );
	}

	// OnDied is the last chance to see a Sandbox body: it is destroyed before another host frame runs.
	public void Died( GameObject victim, double now )
	{
		var controller = _controller;
		if ( controller is null || !controller.IsValid() || controller.GameObject != victim ) return;
		LastSeen = now;
		var flags = CAnticheatClipBuffer.Dead;
		if ( _grounded ) flags |= CAnticheatClipBuffer.Grounded;
		if ( controller.IsDucking ) flags |= CAnticheatClipBuffer.Ducked;
		Buffer.Frame( now, controller.WorldPosition, controller.EyeAngles, controller.Velocity + controller.GroundVelocity, _name, flags );
		_prop.Sample( Buffer.Props, now, Vector3.Zero, SuperuserReplayProps.Released );
	}

	public void Detach()
	{
		if ( _hook is not null && _hook.IsValid() )
		{
			_hook.Module = null;
			_hook.Destroy();
		}

		_controller = null;
		_hook = null;
		_inventory = null;
		_inventoryAt = 0.0;
		_active = null;
		_name = "";
	}
}
