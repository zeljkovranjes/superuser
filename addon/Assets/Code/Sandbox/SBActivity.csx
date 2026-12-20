/// <summary>Only settled game events can enter activity. Multiple matching policies produce one row.</summary>
public sealed class SBActivity
{
	// Negative between joining and the first successful spawn (which another addon may delay).
	Dictionary<Guid, double> _spawned = new Dictionary<Guid, double>();
	List<PlayerPickupEvent> _pending = new List<PlayerPickupEvent>();
	public bool Pending => _pending.Count > 0;

	public static bool Watching( SuperuserHostState state, bool weaponOnly = false )
	{
		if ( state is null || !state.IsReady || !SuperuserHost.IsHostMachine() ) return false;
		foreach ( var script in state.Modules.Scripts.Active )
			if ( script.Listens( "weapon.acquired" ) || !weaponOnly && script.Listens( "player.spawned" ) ) return true;
		return false;
	}

	public void Join( Connection player ) => _spawned[player.Id] = -1;
	public void Leave( Connection player ) => _spawned.Remove( player.Id );

	public void Spawn( SuperuserHostState state, Connection owner )
	{
		var initial = _spawned.ContainsKey( owner.Id ) && _spawned[owner.Id] < 0;
		_spawned[owner.Id] = RealTime.NowDouble;
		var id = SuperuserHostState.PlayerId( owner );
		if ( id is null || state.Vanish.IsVanished( id ) ) return;
		var limit = Select( state, "player.spawned", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Bool( initial ) } );
		if ( limit > 0 ) state.Activity.Write( state, "respawns", owner, initial ? "spawned on join" : "respawned", null, "", limit );
	}

	// Sandbox posts a vetoable OnAdding, then a second notice on the owner's machine (even for ammo donations).
	// Never queue an already-held weapon. Wait until all listeners have voted and the actual inventory has changed.
	public void Queue( PlayerPickupEvent pickup )
	{
		if ( _pending.Count >= 256 || !pickup.Player.IsValid() || !pickup.Weapon.IsValid() ) return;
		var inventory = pickup.Player.GetComponent<PlayerInventory>();
		if ( inventory is null || (pickup.Slot >= 0 && inventory.GetSlot( pickup.Slot ) == pickup.Weapon) ) return;
		_pending.Add( pickup );
	}

	public void Flush( SuperuserHostState state )
	{
		if ( Watching( state, true ) )
		{
			foreach ( var pickup in _pending )
			{
				var player = pickup.Player;
				var weapon = pickup.Weapon;
				if ( pickup.Cancelled || !player.IsValid() || player.GameObject.IsDestroyed || !weapon.IsValid() || weapon.GameObject.IsDestroyed ) continue;
				var owner = player.Network.Owner;
				var id = SuperuserHostState.PlayerId( owner );
				if ( id is null || state.FindPlayer( id ) != owner || state.Vanish.IsVanished( id ) ) continue;
				var inventory = player.GetComponent<PlayerInventory>();
				if ( inventory is null || weapon.Inventory != inventory ) continue;
				var age = _spawned.ContainsKey( owner.Id ) && _spawned[owner.Id] >= 0 ? RealTime.NowDouble - _spawned[owner.Id] : -1;
				var path = SBGameExports.Path( weapon.GameObject );
				var limit = Select( state, "weapon.acquired", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( path ), SBDataValue.Number( age ) } );
				if ( limit > 0 ) state.Activity.Write( state, "pickups", owner, "acquired weapon", null, path, limit );
			}
		}
		_pending.Clear();
	}

	static int Select( SuperuserHostState state, string name, List<SBValue> args )
	{
		var limit = 0;
		foreach ( var script in state.Modules.Scripts.Active )
		{
			if ( !script.Listens( name ) ) continue;
			script.IncludeActivity = 0;
			script.Event( name, args );
			if ( !script.Failed ) limit = Math.Max( limit, script.IncludeActivity );
		}
		return limit;
	}

	public static void Damage( SuperuserHostState state, Component.IDamageable.DamageEvent hit, Connection victim )
	{
		var listening = false;
		foreach ( var script in state.Modules.Scripts.Active )
			if ( script.Listens( "damage.applied" ) ) { listening = true; break; }
		if ( !listening ) return;
		var target = SuperuserHostState.PlayerId( victim );
		if ( target is null || state.Vanish.IsVanished( target ) || !float.IsFinite( hit.AcceptedDamage ) ) return;
		var attacker = SBGameContacts.Source( hit );
		var actor = SuperuserHostState.PlayerId( attacker );
		if ( state.Vanish.IsVanished( actor ) ) return;
		var source = actor is null ? "other" : actor == target ? "self" : "player";
		var amount = SBDataValue.Number( hit.AcceptedDamage );
		var limit = Select( state, "damage.applied", new List<SBValue> { new SBValue( "player", target ), SBDataValue.Text( source ), amount } );
		if ( limit == 0 ) return;
		var text = amount.Text + (actor == target ? " self damage" : " damage");
		var cause = Cause( hit.DamageInfo );
		if ( cause != "" ) text += " (" + cause + ")";
		state.Activity.Damage( state, actor, attacker is null ? "" : attacker.DisplayName, target, victim.DisplayName, text, limit );
	}

	static string Cause( DamageInfo info )
	{
		if ( info is null ) return "";
		if ( info.Tags.Has( "fall" ) ) return "fall";
		if ( info.Tags.Has( "crush" ) ) return "crush";
		if ( info.Tags.Has( "impact" ) ) return "impact";
		var weapon = SBGameExports.Path( info.Weapon );
		if ( info.Tags.Has( "explosion" ) ) return weapon == "" ? "explosion" : "explosion, " + weapon;
		return weapon;
	}
}
