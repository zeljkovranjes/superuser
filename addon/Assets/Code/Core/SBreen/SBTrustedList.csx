/// <summary>One server-wide allowlist of exact public HTTPS hosts. No parent-domain or wildcard grants.</summary>
public static class SBTrustedList
{
	public const string Key = "moderation.trusted_web_domains";
	public const int MaximumDomains = 16;
	// ASCII only. A full list must still fit in a single set token when undoing a reset.
	public const int MaximumBytes = 512;

	public static SuperuserSettingDefinition Definition()
	{
		var setting = new SuperuserSettingDefinition( "moderation", Key, "list", "", 0, 0, "", "Web access", SuperuserSettingDefinition.SharedSection,
			"Trusted Web Domains", $"Pages on these sites open for players by themselves. The site sees their IP address, and so does any other site the page loads something from. Modules with http.read can also request server data automatically. Enter exact HTTPS domains without paths, ports or wildcards. Up to {MaximumDomains} domains and {MaximumBytes} characters. Empty blocks all requests.", false, "", "rule_list" ).ForOwners();
		setting.Placeholder = "rules.example.com";
		return setting;
	}

	// Use the active owner snapshot, not a group name, immunity level or permission grant.
	public static bool CanManage( SuperuserRankResolver resolver, string actor )
		=> resolver is not null && SuperuserSteamId.IsValid( actor ) && resolver.MayEditRanks( actor ).IsAllowed;

	public static bool Trusted( string url, string domains )
	{
		if ( string.IsNullOrEmpty( domains ) ) return false;
		return TrustedHost( SBWebPolicy.Host( url ), domains );
	}

	public static bool TrustedHost( string host, string domains )
	{
		if ( string.IsNullOrEmpty( host ) || string.IsNullOrEmpty( domains ) ) return false;
		var names = Names( domains );
		return names is not null && names.Contains( host );
	}

	/// <summary>Lowercase CSV in insertion order, or null if any entry or the whole list is invalid.</summary>
	public static string Normalize( string domains )
	{
		if ( domains == "" ) return "";
		var names = Names( domains );
		return names is null ? null : string.Join( ",", names );
	}

	static List<string> Names( string domains )
	{
		if ( domains is null || domains.Length > MaximumBytes ) return null;
		foreach ( var c in domains ) if ( c < ' ' || c > '~' ) return null;
		var names = new List<string>();
		foreach ( var part in domains.Split( ',' ) )
		{
			var name = part.Trim();
			// The shared list editor removes an item by leaving its field empty.
			if ( name == "" ) continue;
			var host = SBWebPolicy.Host( "https://" + name );
			// Host strips :443 and the URL suffix. Neither belongs in a domain entry.
			if ( host.Length != name.Length ) return null;
			if ( names.Contains( host ) ) continue;
			if ( names.Count >= MaximumDomains ) return null;
			names.Add( host );
		}
		return names;
	}
}
