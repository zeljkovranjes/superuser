/// <summary>What a preview can ask about the world it draws. Without one, nothing is in the way.</summary>
public class SBPreviewWorld
{
	/// <summary>How much of the way between two points is free, from 0 to 1.</summary>
	public virtual double Reach( SBGeometry from, SBGeometry to ) => 1;
}
