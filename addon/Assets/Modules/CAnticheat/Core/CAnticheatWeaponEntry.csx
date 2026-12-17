/// <summary>
/// One weapon CAnticheat knows on this server (<see cref="CAnticheatWeaponList"/>): found among the game's weapons
/// this run, or seen in a player's hands (kept across restarts). Plain data.
/// </summary>
public sealed class CAnticheatWeaponEntry
{
	/// <summary>Its key in CAnticheat's weapon lists (<see cref="CAnticheatWeapons.KeyOf"/>).</summary>
	public string Key { get; set; } = "";

	/// <summary>Its name for people.</summary>
	public string Title { get; set; } = "";

	/// <summary>Its prefab's path ("weapons/mp5/mp5.prefab", "mount://…"), "" when unknown.</summary>
	public string Path { get; set; } = "";

	/// <summary>The resource whose thumbnail pictures it ("" for none).</summary>
	public string Icon { get; set; } = "";

	/// <summary>Its pack's id (<see cref="CAnticheatWeaponPack.Id"/>).</summary>
	public string Pack { get; set; } = "";

	/// <summary>Whether the game listed it this run.</summary>
	public bool Found { get; set; }

	/// <summary>When a player last held it (UTC Unix seconds), 0 never.</summary>
	public long Seen { get; set; }

	/// <summary>When a player last fired it (UTC Unix seconds), 0 never.</summary>
	public long Fired { get; set; }

	/// <summary>Whether a search (lower case) matches its key, title or path.</summary>
	public bool Matches( string search )
	{
		if ( search == "" ) return true;
		return Key.Contains( search ) || Title.ToLowerInvariant().Contains( search ) || Path.ToLowerInvariant().Contains( search );
	}
}
