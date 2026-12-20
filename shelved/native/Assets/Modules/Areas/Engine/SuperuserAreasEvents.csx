/// <summary>
/// Area rules decided when something happens, on the host: damage (safe zones), the physgun, and what a game's
/// support asks about spawning, tools and weapons. Each answer comes from where the players or the object are and from
/// whom the rule applies to. A refused player is told why at most every few seconds.
/// </summary>
public static class SuperuserAreasEvents
{
	static SuperuserAreas Areas()
	{
		var net = SuperuserAreasNet.Find( Game.ActiveScene );
		return net is null || net.Areas.Set.Watched == 0 ? null : net.Areas;
	}

	static SuperuserGameAdapter Adapter()
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		return host is null ? null : host.Adapter;
	}

	/// <summary>The player whose own body <paramref name="target"/> is part of, or null.</summary>
	public static Connection BodyOwner( SuperuserGameAdapter adapter, GameObject target )
	{
		if ( adapter is null || target is null || !target.IsValid() ) return null;
		var player = adapter.PlayerOf( target );
		var body = player is null ? null : adapter.Body( player );
		if ( body is null ) return null;
		var part = target;
		for ( var depth = 0; part is not null && depth < 32; depth++ )
		{
			if ( part.Id == body.Id ) return player;
			part = part.Parent;
		}
		return null;
	}

	/// <summary>Protection follows the person in the area. Only the acting player can exercise bypass.</summary>
	public static bool Refuses( GameObject victim, GameObject attacker )
	{
		return Safe( victim, attacker, false, true );
	}

	public static bool Safe( GameObject victim, GameObject attacker, bool forced, bool tell )
	{
		var areas = Areas();
		if ( areas is null || !areas.Full || !areas.Set.GuardsPlayers ) return false;
		var adapter = Adapter();
		var hurt = BodyOwner( adapter, victim );
		if ( hurt is null ) return false;
		var by = attacker is null || !attacker.IsValid() ? null : adapter.PlayerOf( attacker );
		var byRanks = by is null ? null : Superuser.DirectRanksOf( by );
		if ( areas.Bypasses( by, byRanks ) ) return false;
		var pvp = by is not null && by.Id != hurt.Id;
		var refused = Protected( areas, hurt, adapter.Body( hurt ).WorldPosition, byRanks, areas.TeamOf( by ), pvp, forced );
		if ( !refused && pvp && !forced )
		{
			var body = adapter.Body( by );
			refused = body is not null && areas.Ruling( SuperuserAreaRules.Safe, by, body.WorldPosition ) is not null;
		}
		if ( refused && tell && by is not null )
			SuperuserAreasPresence.Tell( by, areas.Presence.For( by ), "combat", "You can't damage players in or from a safe zone." );
		return refused;
	}

	static bool Protected( SuperuserAreas areas, Connection hurt, Vector3 at, List<string> byRanks, string byTeam, bool pvp, bool forced )
	{
		var volume = areas.Set.Winner( SuperuserAreaRules.Safe, at.x, at.y, at.z );
		if ( volume is null ) return false;
		var rule = volume.Rules.Active( SuperuserAreaRules.Safe );
		if ( rule.Who == "except" && !rule.Applies( byRanks, byTeam ) ) return false;
		return rule.Protects( Superuser.DirectRanksOf( hurt ), areas.TeamOf( hurt ), pvp, forced );
	}

	public static bool RefusesHold( Connection holder, GameObject target )
	{
		var areas = Areas();
		if ( areas is null || holder is null || target is null || !target.IsValid() ) return false;
		if ( areas.Set.GuardsProps && areas.Presence.GripBlocked( holder, target.Root.Id ) ) return true;
		if ( !areas.Full || !areas.Set.GuardsPlayers ) return false;
		var adapter = Adapter();
		var hurt = BodyOwner( adapter, target );
		if ( hurt is null ) return false;
		var ranks = Superuser.DirectRanksOf( holder );
		return !areas.Bypasses( holder, ranks ) && Protected( areas, hurt, adapter.Body( hurt ).WorldPosition, ranks, areas.TeamOf( holder ), true, true );
	}

	/// <summary>Also used to build the host's published grab pairs. Keep this free of notifications and other side effects.</summary>
	public static bool RefusesGrab( Connection grabber, GameObject target )
	{
		var areas = Areas();
		if ( areas is null || !areas.Full || grabber is null ) return false;
		var adapter = Adapter();
		if ( adapter is null ) return false;
		var body = adapter.Body( grabber );
		if ( body is not null && areas.Ruling( SuperuserAreaRules.Grabbing, grabber, body.WorldPosition ) is not null ) return true;
		if ( target is null || !target.IsValid() ) return false;
		if ( areas.Ruling( SuperuserAreaRules.Grabbing, grabber, target.WorldPosition ) is not null ) return true;
		return RefusesHold( grabber, target );
	}

	/// <summary>
	/// Why <paramref name="player"/> may not use something of rule <paramref name="kind"/> (tools, weapons, vehicles, props)
	/// named <paramref name="name"/> (path <paramref name="path"/>) at <paramref name="at"/>; null when they may. Told why.
	/// </summary>
	public static string Refusal( Connection player, int kind, Vector3 at, string name, string path )
	{
		var areas = Areas();
		if ( areas is null || player is null ) return null;
		var volume = areas.Ruling( kind, player, at );
		if ( volume is null ) return null;
		var rule = volume.Rules.Active( kind );
		if ( !rule.Restricts( name, path ) ) return null;
		string text;
		if ( kind == SuperuserAreaRules.Props ) text = SuperuserAreasImport.IsPropFree( volume ) ? "This area is prop-free." : "You can't spawn that prop in " + volume.Name + ".";
		else if ( kind == SuperuserAreaRules.Tools ) text = "You can't use the " + name + " tool in " + volume.Name + ".";
		else if ( kind == SuperuserAreaRules.Weapons ) text = "You can't use the " + name + " in " + volume.Name + ".";
		else text = "You can't do that in " + volume.Name + ".";
		SuperuserAreasPresence.Tell( player, areas.Presence.For( player ), "rule" + kind, text );
		return text;
	}

	/// <summary>Whether the weapons rule (spawning and picking up) or the vehicles rule (spawning) stops this at <paramref name="at"/>.</summary>
	public static string SpawnRefusal( Connection player, int kind, Vector3 at, string name, string path, bool inventoryGrant )
	{
		var areas = Areas();
		if ( areas is null || player is null ) return null;
		var volume = areas.Ruling( kind, player, at );
		if ( volume is null ) return null;
		var rule = volume.Rules.Active( kind );
		if ( !rule.RefusesSpawn( name, path, inventoryGrant ) ) return null;
		var text = kind == SuperuserAreaRules.Vehicles ? "You can't spawn vehicles in " + volume.Name + "." : "You can't spawn or pick up the " + name + " in " + volume.Name + ".";
		SuperuserAreasPresence.Tell( player, areas.Presence.For( player ), kind == SuperuserAreaRules.Weapons ? "combat" : "spawn", text );
		return text;
	}

	/// <summary>
	/// Whether a weapon's hit doesn't count: the attacker or the victim is in an area whose weapons rule (use) applies to
	/// the attacker and covers this weapon.
	/// </summary>
	public static bool RefusesHit( GameObject attacker, GameObject victim, string name, string path )
	{
		var areas = Areas();
		var adapter = Adapter();
		if ( areas is null || !areas.Full || adapter is null || attacker is null ) return false;
		var by = adapter.PlayerOf( attacker );
		if ( by is null ) return false;
		var body = adapter.Body( by );
		var from = body is not null && Uses( areas, by, body.WorldPosition, name, path );
		if ( !from && (victim is null || !victim.IsValid() || !Uses( areas, by, victim.WorldPosition, name, path )) ) return false;
		var text = from ? "You can't use this weapon in this area." : "You can't damage that target in this area.";
		SuperuserAreasPresence.Tell( by, areas.Presence.For( by ), "combat", text );
		return true;
	}

	static bool Uses( SuperuserAreas areas, Connection by, Vector3 at, string name, string path )
	{
		var volume = areas.Ruling( SuperuserAreaRules.Weapons, by, at );
		if ( volume is null ) return false;
		var rule = volume.Rules.Active( SuperuserAreaRules.Weapons );
		return rule.RefusesUse( name, path );
	}

	/// <summary>The player's body position, or null when they have no body.</summary>
	public static GameObject Body( Connection player )
	{
		var adapter = Adapter();
		return adapter is null || player is null ? null : adapter.Body( player );
	}
}
