/// <summary>Only hue is configurable inside the admin panel. Match the readable seeded accent curve;
/// ignore the alpha, saturation and brightness of module-provided input.</summary>
public static class SBTint
{
	public static Color Ink( string hex )
	{
		var parsed = SuperuserColours.Parse( hex );
		return SuperuserAuroraPalette.Readable( parsed.HasValue ? parsed.Value.ToHsv().Hue : 172f );
	}
	public static string Hex( string hex ) => SuperuserColours.Hex( Ink( hex ) );
}
