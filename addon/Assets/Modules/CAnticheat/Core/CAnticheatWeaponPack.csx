/// <summary>
/// A pack of weapons (<see cref="CAnticheatWeaponList"/>): Sandbox's own ("stock"), a game mount ("mount"), an
/// addon package ("addon"), a group made from the weapons' names when the game can't say where they come from
/// ("name"), or the rest ("other"). Plain data.
/// </summary>
public sealed class CAnticheatWeaponPack
{
	/// <summary>"sandbox", "mount.&lt;ident&gt;", "addon.&lt;ident&gt;", "name.&lt;word&gt;" or "other" (<see cref="CAnticheatWeapons.PackId"/>).</summary>
	public string Id { get; set; } = "";

	public string Title { get; set; } = "";

	/// <summary>"stock", "mount", "addon", "name" or "other".</summary>
	public string Kind { get; set; } = "";

	/// <summary>Where it sorts: Sandbox first, then mounts, addons, name groups, the rest.</summary>
	public int Rank()
	{
		if ( Kind == "stock" ) return 0;
		if ( Kind == "mount" ) return 1;
		if ( Kind == "addon" ) return 2;
		return Kind == "name" ? 3 : 4;
	}

	/// <summary>The kind of an id ("mount" for "mount.hl2").</summary>
	public static string KindOf( string id )
	{
		if ( id == "sandbox" ) return "stock";
		if ( (id ?? "").StartsWith( "mount." ) ) return "mount";
		if ( (id ?? "").StartsWith( "addon." ) ) return "addon";
		return (id ?? "").StartsWith( "name." ) ? "name" : "other";
	}

	/// <summary>A title when the game gives none: "Sandbox", "dnf_* weapons" for a name group, the ident for a mount or addon.</summary>
	public static string TitleOf( string id )
	{
		var kind = KindOf( id );
		if ( kind == "stock" ) return "Sandbox";
		if ( kind == "other" ) return "Other weapons";
		var word = id.Substring( id.IndexOf( '.' ) + 1 );
		return kind == "name" ? word + "_* weapons" : word;
	}
}
