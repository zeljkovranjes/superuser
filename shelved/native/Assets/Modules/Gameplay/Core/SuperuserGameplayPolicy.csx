/// <summary>Resolve a restriction and its bypass in the same order as rank settings. A specific override wins
/// over a broader bypass on that rank or a lower one. Owners start exempt without writing any saved overrides.</summary>
public static class SuperuserGameplayPolicy
{
	public const string Rules = "gameplay.bypass_rules";
	public const string Limits = "gameplay.bypass_limits";

	static bool Bypasses( SuperuserSettingRegistry registry, List<string> ranks, string key, string bypass )
	{
		if ( ranks is null || ranks.Count == 0 ) return false;
		foreach ( var rank in ranks )
		{
			if ( registry.Override( key, rank ) is not null ) return false;
			var value = registry.Override( bypass, rank );
			if ( value is not null ) return value == "true";
			if ( rank == SuperuserGroup.OwnerId ) return true;
		}
		return registry.Value( bypass ) == "true";
	}

	/// <summary>True if a gameplay action is allowed, including the actor's applicable exemption.</summary>
	public static bool Allows( SuperuserSettingRegistry registry, List<string> ranks, string key )
	{
		return registry.ValueFor( key, ranks ) == "true" || Bypasses( registry, ranks, key, Rules );
	}

	/// <summary>Effective allow or deny list. An empty list adds no restriction.</summary>
	public static string Items( SuperuserSettingRegistry registry, List<string> ranks, string key )
	{
		var value = registry.ValueFor( key, ranks );
		return value == "" || Bypasses( registry, ranks, key, Rules ) ? "" : value;
	}

	/// <summary>Effective cap, or -1 for unlimited. Zero is a real override.</summary>
	public static double Limit( SuperuserSettingRegistry registry, List<string> ranks, string key )
	{
		return Bypasses( registry, ranks, key, Limits ) ? -1 : registry.NumberFor( key, ranks );
	}
}
