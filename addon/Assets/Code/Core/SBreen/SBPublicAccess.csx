/// <summary>Identity is the actual set of visible inputs, never a rank name or a lossy fingerprint.</summary>
public sealed class SBPublicAccess
{
	public SBPublicKeys Keys;
	public readonly HashSet<string> Gates = new HashSet<string>();
	public readonly HashSet<string> Hidden = new HashSet<string>();
	public readonly HashSet<string> Buddies = new HashSet<string>();
	public bool HasBuddies;

	public bool Allows( string gate ) => Gates.Contains( gate );

	public bool Same( SBPublicAccess other ) => other == this || other is not null && Keys == other.Keys && HasBuddies == other.HasBuddies
		&& Gates.SetEquals( other.Gates ) && Hidden.SetEquals( other.Hidden ) && Buddies.SetEquals( other.Buddies );

	public void FromViewer( SuperuserPropProtectionBuddies buddies, string viewer, Dictionary<string, string> visible )
	{
		if ( buddies is null ) return;
		HasBuddies = true;
		foreach ( var other in buddies.Of( viewer ) ) if ( visible.ContainsKey( other ) ) Buddies.Add( visible[other] );
	}
	public string Buddy( string ticket ) => HasBuddies ? (Buddies.Contains( ticket ) ? "true" : "false") : "";
}
