/// <summary>Host only. A single writer per spawn composes independent subscriptions. No static scene references.</summary>
public sealed class SBGameContacts
{
	public SuperuserSandboxAdapter Adapter;
	Dictionary<Guid, SBContactPawn> _pawns = new Dictionary<Guid, SBContactPawn>();
	Dictionary<Guid, float> _combat = new Dictionary<Guid, float>();
	List<SBContactPawn> _changed = new List<SBContactPawn>();
	float _sweep;

	public SBGameContacts( SuperuserSandboxAdapter adapter )
	{
		Adapter = adapter;
	}

	public static Connection PlayerOwner( GameObject item )
	{
		if ( item is null || !item.IsValid() ) return null;
		var player = item.Components.GetInAncestorsOrSelf<Player>();
		return player is null ? null : player.Network.Owner;
	}

	static bool Npc( GameObject item ) => item is not null && item.IsValid() && item.Components.GetInAncestorsOrSelf<Sandbox.Npcs.BaseNpc>() is not null;

	// A physics object's network simulator is not an attacker. Use the game's settled damage attribution.
	public static Connection Source( Component.IDamageable.DamageEvent e )
	{
		if ( Npc( e.Instigator ) ) return null;
		return PlayerOwner( e.Instigator ) ?? (e.DamageInfo is null ? null : PlayerOwner( e.DamageInfo.Attacker ));
	}

	public void Hit( Component.IDamageable.DamageEvent e, Connection target )
	{
		var source = Source( e );
		if ( source is null || target is null || source == target ) return;
		_combat[source.Id] = RealTime.Now;
		_combat[target.Id] = RealTime.Now;
	}

	public float Combat( Connection actor ) => actor is not null && _combat.ContainsKey( actor.Id ) ? MathF.Max( 0f, RealTime.Now - _combat[actor.Id] ) : 1000000f;

	public SBContactPawn Attach( Connection actor, Player body )
	{
		var pawn = Find( actor );
		if ( pawn is not null && pawn.Body == body ) return pawn;
		pawn = new SBContactPawn( this, actor, body );
		_pawns[actor.Id] = pawn;
		return pawn;
	}

	public SBContactPawn Find( Connection actor ) => actor is not null && _pawns.ContainsKey( actor.Id ) ? _pawns[actor.Id] : null;

	public void Detach( SBContactPawn pawn )
	{
		if ( Find( pawn.Owner ) == pawn ) _pawns.Remove( pawn.Owner.Id );
	}

	public bool Disarmed( Connection actor, string path )
	{
		var pawn = Find( actor );
		return pawn is not null && pawn.Current() && pawn.Disarmed( path );
	}

	public void Update()
	{
		if ( RealTime.Now >= _sweep )
		{
			_sweep = RealTime.Now + 15f;
			if ( _combat.Count > 0 ) foreach ( var id in _combat.Keys.ToList() ) if ( Connection.Find( id ) is null ) _combat.Remove( id );
		}
		foreach ( var pawn in _pawns.Values )
		{
			// Cancelled explosions have no matching end event. No stack crosses a frame.
			pawn.Blasts.Clear();
			if ( pawn.Layers.Count == 0 || pawn.ChangedWeapon() ) _changed.Add( pawn );
		}
		// A failed preflight can synchronously retire its subscription and remove a pawn.
		foreach ( var pawn in _changed ) pawn.Enforce();
		_changed.Clear();
	}

	public void Damage( SuperuserHostState state, Component.IDamageable.DamageEvent e, Player victim )
	{
		var source = Source( e );
		var target = victim is null ? null : victim.Network.Owner;
		if ( source is null && target is null ) return;
		var pvp = source is not null && target is not null && source != target;
		var kind = pvp ? "pvp" : e.DamageInfo.Tags.Has( "fall" ) ? "fall" : Npc( e.Instigator ) || Npc( e.DamageInfo.Attacker ) || Npc( e.Victim ) ? "npc" : "world";
		var weapon = e.DamageInfo.Weapon;
		var shot = source is not null && weapon is not null && weapon.IsValid() && weapon.Components.GetInAncestorsOrSelf<BaseCombatWeapon>() is not null;
		var path = shot ? SBGameExports.Path( weapon ) : "";
		var denied = shot && Disarmed( source, path );
		var factor = 1f;
		foreach ( var script in state.Modules.Scripts.Active )
		{
			var hooks = script.Contacts;
			if ( hooks is null || !script.Listens( "contact.attempt" ) ) continue;
			if ( shot && hooks.Attempt( source, "weapon.fire", path, "", target ) ) denied = true;
			var previous = hooks.Hit;
			hooks.Hit = e.DamageInfo;
			try
			{
				if ( source is not null && source != target )
				{
					if ( hooks.Attempt( source, "damage.out", kind, "", target ) ) denied = true;
					factor *= hooks.Scale;
				}
				if ( target is not null )
				{
					if ( hooks.Attempt( target, "damage.in", kind, "", source ) ) denied = true;
					factor *= hooks.Scale;
				}
			}
			finally { hooks.Hit = previous; }
		}
		if ( denied || !(factor > 0f) ) e.Cancelled = true;
		else if ( factor != 1f ) e.AcceptedDamage = MathF.Min( 1000000f, e.AcceptedDamage * MathF.Min( factor, 100f ) );
	}

	// The game sends explosion impulses to the owner even when god mode skips the damage event.
	public void Blast( ExplosionEvent e, bool begin )
	{
		foreach ( var pawn in _pawns.Values )
		{
			if ( !pawn.Current() || !pawn.BlockPush ) continue;
			if ( begin && (pawn.Blasts.Count >= 32 || pawn.Body.WorldPosition.Distance( e.Position ) > e.Radius + 96f) ) continue;
			if ( begin ) pawn.Blasts.Add( e );
			else if ( !pawn.Blasts.Remove( e ) ) continue;
			using ( Rpc.FilterInclude( pawn.Owner ) ) Adapter.ContactBlast( pawn.BodyId, begin );
		}
	}
}
