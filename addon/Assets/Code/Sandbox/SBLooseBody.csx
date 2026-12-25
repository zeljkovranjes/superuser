/// <summary>What was last told about one loose body.</summary>
public sealed class SBLooseBody
{
	public GameObject Item;
	public string Key = "";
	public Transform Pose;
	public Transform Next;
	public double Since;
	public double Sent;
	public int Rank;
	public int Round;

	// A sleeping body still trembles by a fraction of a unit.
	public bool Moved( Transform pose ) => (pose.Position - Pose.Position).LengthSquared > 0.0025f || (pose.Scale - Pose.Scale).LengthSquared > 0.000001f
		|| pose.Rotation.Distance( Pose.Rotation ) > 0.1f;
}
