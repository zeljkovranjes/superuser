/// <summary>An exclusive effect on exactly one spawn. Neither game god flags nor saved loadouts are rewritten.</summary>
public sealed class SBPlayerLease
{
	public SBInstance Script;
	public string Gate;
	public string Permission;
	public string OwnerRank;
	public string TargetRank;
	public Connection Owner;
	public Player OwnerBody;
	public Connection Target;
	public Player Body;
	public Guid Spawn;
	public Vector3 Origin;
	public Angles Facing;
	public Vector3 Anchor;
	public SBSession Group;
	public bool Pin;
	public bool Protect;
	public bool Disarm;
	public bool Cushion;
	public bool Brake;
	public float Distance;
	public float Reach;
	public Vector3 Offset;
	public float Until;
	public float Next;
	public Vector3 Velocity;
	public string PinPermission = "";
	BaseCombatWeapon _weapon;

	public SBPlayerLease( SBInstance script, Connection owner, Player body, string permission )
	{
		Script = script;
		Gate = script.Gate;
		Permission = permission;
		Owner = owner;
		OwnerBody = Player.FindForConnection( owner );
		Target = body.Network.Owner;
		OwnerRank = script.State.Resolver.RankGroup( owner.SteamId.ToString() );
		TargetRank = script.State.Resolver.RankGroup( Target.SteamId.ToString() );
		Body = body;
		Spawn = body.GameObject.Id;
		Anchor = Origin = body.WorldPosition;
		Facing = body.Controller.EyeAngles;
	}

	public bool Current() => Connection.Find( Target.Id ) == Target && SBGameActions.Movable( Body, Target ) && Player.FindForConnection( Target ) == Body;
	public bool Dragging => Group is null && !Pin;

	public void Holster()
	{
		if ( !Disarm ) return;
		var inventory = Body.GetComponent<PlayerInventory>();
		var weapon = inventory is null ? null : inventory.ActiveWeapon;
		if ( weapon is null || !weapon.IsValid() ) return;
		if ( _weapon is null || !_weapon.IsValid() ) _weapon = weapon;
		inventory.ForceHolster();
	}

	public void Enforce( SuperuserSandboxAdapter adapter, float now )
	{
		Holster();
		var radius = Group is null ? 0f : 40f;
		if ( Body.WorldPosition.Distance( Anchor ) > radius + 2f )
		{
			Body.WorldPosition = Anchor;
			Body.Transform.ClearInterpolation();
		}
		if ( now < Next ) return;
		Next = now + (Dragging ? 0.05f : 0.65f);
		adapter.LeaseInput( Target, Spawn, Anchor, radius, Disarm, Vector3.Zero, Facing, false );
		if ( !Dragging ) adapter.LeaseGhost( Body.GameObject, Group is null ? 6 : 7 );
	}

	public void Restore( SuperuserSandboxAdapter adapter, bool move )
	{
		if ( !Body.IsValid() || Body.GameObject.IsDestroyed || Body.Network.Owner != Target ) return;
		if ( !Dragging ) adapter.LeaseGhost( Body.GameObject, 0 );
		if ( !Current() ) return;
		var at = Body.WorldPosition;
		if ( move && SBContactTravel.Free( adapter, Body, Target ) )
		{
			var home = SBLeaseSpace.Landing( Body, Origin, null );
			if ( home is not null ) at = home.Point;
			else
			{
				move = false;
				var host = SuperuserHost.Find( adapter.Scene );
				if ( host is not null ) Script.State.Notify( host, Target, "Your original position is blocked; you have been released here." );
			}
		}
		else move = false;
		if ( move )
		{
			Body.WorldPosition = at;
			Body.Transform.ClearInterpolation();
			Superuser.Moved( Target );
		}
		adapter.LeaseInput( Target, Spawn, at, -1f, false, Brake || !Dragging ? Vector3.Zero : Velocity, Facing, move );
		if ( _weapon is null || !_weapon.IsValid() ) return;
		var inventory = Body.GetComponent<PlayerInventory>();
		if ( inventory is null || _weapon.Inventory != inventory || inventory.ActiveWeapon is not null && inventory.ActiveWeapon.IsValid() ) return;
		inventory.SwitchWeapon( _weapon );
	}
}
