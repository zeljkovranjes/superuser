/// <summary>Identity is the actual set of visible inputs, never a rank name or a lossy fingerprint.</summary>
public sealed class SBPublicAccess
{
	public SBPublicKeys Keys;
	public readonly HashSet<string> Gates = new HashSet<string>();
	public readonly HashSet<string> Hidden = new HashSet<string>();

	public bool Allows( string gate ) => Gates.Contains( gate );

	public bool Same( SBPublicAccess other ) => other == this || other is not null && Keys == other.Keys
		&& Gates.SetEquals( other.Gates ) && Hidden.SetEquals( other.Hidden );
}
