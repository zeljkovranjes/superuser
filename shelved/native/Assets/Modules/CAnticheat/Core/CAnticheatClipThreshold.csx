/// <summary>The same score, window and family caps as the judge. Compare immediately before and after adding
/// the flag so a quiet spell can re-arm recording without polling players or changing punishment stages.</summary>
public static class CAnticheatClipThreshold
{
	public static bool Add( CAnticheatScore score, string steamId, string family, double points, bool proof, double now, double window, double threshold )
	{
		var below = threshold > 0 && score.Value( steamId, now, window ) < threshold;
		score.Add( steamId, family, points, proof, now );
		return below && score.Value( steamId, now, window ) >= threshold;
	}
}
