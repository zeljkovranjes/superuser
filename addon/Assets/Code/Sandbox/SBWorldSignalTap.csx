/// <summary>Never answer for another held object higher in a hierarchy or for another occupant of a vehicle.</summary>
public sealed class SBWorldSignalTap : Component, BaseCombatWeapon.IEvents, IPhysgunEvent, ICarryEvent
{
	public SBWorldSignalFeed Feed;
	public void OnWeaponEvent( BaseCombatWeapon weapon, string name )
	{
		if ( Feed is null || !Networking.IsHost || name != "attack" && name != "reload" || !weapon.IsValid() ) return;
		var player = weapon.Components.GetInAncestorsOrSelf<Player>();
		if ( player is not null && player.GameObject == GameObject ) Feed.WeaponEvent( player.Network.Owner, weapon, name == "reload" );
	}

	public void OnPhysgunGrab( IPhysgunEvent.GrabEvent e )
	{
		if ( Feed is null || !Networking.IsHost || !GameObject.IsRoot || e is null || e.Grabber is null ) return;
		Feed.Grip( GameObject, e.Grabber, Scene.IsFixedUpdate ? "hold" : "action", e, null );
	}

	public void OnCarryGrab( PlayerCarryEvent e )
	{
		if ( Feed is null || !Networking.IsHost || !GameObject.IsRoot || e is null || e.Player is null ) return;
		Feed.Grip( GameObject, e.Player.Network.Owner, "hand", null, e );
	}

	public void OnCarryDrop( Player player, bool thrown )
	{
		if ( Feed is null || !Networking.IsHost || !GameObject.IsRoot || player is null ) return;
		Feed.Grip( GameObject, player.Network.Owner, thrown ? "throw" : "drop", null, null );
	}
}
