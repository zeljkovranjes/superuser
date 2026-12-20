/// <summary>Sample the world weapon, never a first-person viewmodel. A dedicated server may only have its hold-bone prefab.</summary>
public sealed class CAnticheatGunTrack
{
	BaseCombatWeapon _active;
	GameObject _world;
	ModelRenderer _renderer;
	CAnticheatGun _gun;
	Transform _local;

	public void Sample( CAnticheatClipBuffer buffer, double now, BaseCombatWeapon active )
	{
		if ( active is null )
		{
			_active = null;
			_world = null;
			_renderer = null;
			_gun = null;
			return;
		}
		var world = active.WorldModel;
		if ( active != _active || world != _world || (_renderer is not null && !_renderer.IsValid()) )
		{
			_active = active;
			_world = world;
			var relative = world is null || !world.IsValid();
			var source = relative ? active.WorldModelPrefab : world;
			_renderer = source is null || !source.IsValid() ? null : source.Components.Get<ModelRenderer>( FindMode.EverythingInSelfAndDescendants );
			_gun = null;
			if ( relative && _renderer is not null )
			{
				var basis = source.WorldTransform;
				var mesh = _renderer.WorldTransform;
				_local = new Transform( SuperuserReplayProps.LocalPoint( basis, mesh.Position ),
					basis.Rotation.Inverse * mesh.Rotation, SuperuserReplayProps.Divide( mesh.Scale, basis.Scale ) );
			}
		}
		if ( _renderer is null || _renderer.Model is null || _renderer.Model.IsError ) return;
		if ( _gun is null )
		{
			var model = _renderer.Model;
			var bounds = model.RenderBounds;
			if ( !CAnticheatClipBuffer.Point( bounds.Mins ) || !CAnticheatClipBuffer.Point( bounds.Maxs ) ) return;
			_gun = new CAnticheatGun();
			_gun.Path = SuperuserAuditEntry.Brief( model.ResourcePath ?? model.Name ?? "", 256 );
			_gun.Source = SuperuserAuditEntry.Brief( CAnticheatPropCapture.Source( _gun.Path ), 256 );
			_gun.Mins = bounds.Mins;
			_gun.Maxs = bounds.Maxs;
			_gun.Hold = SuperuserAuditEntry.Brief( active.HoldType ?? "", 64 );
			_gun.Fallback = SuperuserAuditEntry.Brief( active.HoldFallback ?? "", 64 );
			_gun.HandRelative = world is null || !world.IsValid();
		}
		if ( _gun.HandRelative ) buffer.Guns.Sample( now, _gun, _local.Position, _local.Rotation, _local.Scale );
		else buffer.Guns.Sample( now, _gun, _renderer.WorldPosition, _renderer.WorldRotation, _renderer.WorldScale );
	}
}
