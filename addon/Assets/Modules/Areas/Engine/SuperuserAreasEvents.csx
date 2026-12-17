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
			if ( part == body ) return player;
			part = part.Parent;
		}
		return null;
	}

	/// <summary>Whether a safe zone stops this damage: the victim is a player and the victim or the attacker stands in an area whose safe rule protects them.</summary>
	public static bool Refuses( GameObject victim, GameObject attacker )
	{
		var areas = Areas();
		var adapter = Adapter();
		if ( areas is null || !areas.Full || adapter is null ) return false;
		var hurt = BodyOwner( adapter, victim );
		if ( hurt is null ) return false;
		var by = attacker is null ? null : adapter.PlayerOf( attacker );
		var pvp = by is not null && by != hurt;
		var ranks = Superuser.RanksOf( hurt );
		var team = areas.TeamOf( hurt );
		if ( Safe( areas, adapter.Body( hurt ).WorldPosition, ranks, team, pvp ) ) return true;
		var attackerBody = by is null ? null : adapter.Body( by );
		return pvp && attackerBody is not null && Safe( areas, attackerBody.WorldPosition, ranks, team, true );
	}

	static bool Safe( SuperuserAreas areas, Vector3 at, List<string> ranks, string team, bool pvp )
	{
		var volume = areas.Set.Winner( SuperuserAreaRules.Safe, at.x, at.y, at.z );
		if ( volume is null ) return false;
		var rule = volume.Rules.Active( SuperuserAreaRules.Safe );
		return rule.Applies( ranks, team ) && (pvp || rule.Mode == "all");
	}

	/// <summary>Whether the physgun rule stops <paramref name="grabber"/> grabbing <paramref name="target"/>: they or it are in an area whose physgun rule applies to them. No side effects.</summary>
	public static bool RefusesGrab( Connection grabber, GameObject target )
	{
		var areas = Areas();
		var adapter = Adapter();
		if ( areas is null || !areas.Full || adapter is null || grabber is null ) return false;
		var body = adapter.Body( grabber );
		if ( body is not null && areas.Ruling( SuperuserAreaRules.Grabbing, grabber, body.WorldPosition ) is not null ) return true;
		return target is not null && target.IsValid() && areas.Ruling( SuperuserAreaRules.Grabbing, grabber, target.WorldPosition ) is not null;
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
	public static string SpawnRefusal( Connection player, int kind, Vector3 at, string name, string path )
	{
		var areas = Areas();
		if ( areas is null || player is null ) return null;
		var volume = areas.Ruling( kind, player, at );
		if ( volume is null ) return null;
		var rule = volume.Rules.Active( kind );
		if ( !rule.Spawn || (kind == SuperuserAreaRules.Weapons && !rule.Restricts( name, path )) ) return null;
		var text = kind == SuperuserAreaRules.Vehicles ? "You can't spawn vehicles in " + volume.Name + "." : "You can't have the " + name + " in " + volume.Name + ".";
		SuperuserAreasPresence.Tell( player, areas.Presence.For( player ), "spawn" + kind, text );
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
		var body = by is null ? null : adapter.Body( by );
		if ( body is null ) return false;
		if ( Uses( areas, by, body.WorldPosition, name, path ) ) return true;
		return victim is not null && victim.IsValid() && Uses( areas, by, victim.WorldPosition, name, path );
	}

	static bool Uses( SuperuserAreas areas, Connection by, Vector3 at, string name, string path )
	{
		var volume = areas.Ruling( SuperuserAreaRules.Weapons, by, at );
		if ( volume is null ) return false;
		var rule = volume.Rules.Active( SuperuserAreaRules.Weapons );
		return rule.Use && rule.Restricts( name, path );
	}

	/// <summary>The player's body position, or null when they have no body.</summary>
	public static GameObject Body( Connection player )
	{
		var adapter = Adapter();
		return adapter is null || player is null ? null : adapter.Body( player );
	}
}
