/// <summary>Escape revokes the whole app's interactive lease, including effects from other mounts.</summary>
public sealed class SBGuiInteraction
{
	public bool Dismissed { get; private set; }
	public bool Engaged { get; private set; }
	public void Gesture() { Engaged = true; Dismissed = false; }
	public void Escape() { Engaged = false; Dismissed = true; }
	public bool CanShow( SBGuiSurface surface ) => !Dismissed || surface.Layer != "panel" && !surface.Cursor;
	public bool Pointer( SBGuiSurface surface, bool engaged ) => !Dismissed && (engaged || surface.Cursor && (surface.Layer == "panel" || Engaged));
	public static bool Visible( float width, float height, float opacity, bool covered, float text, float background )
		=> width >= 24f && height >= 16f && opacity * Math.Max( text, background ) >= 0.3f && !covered;
	public static bool Direct( string name, string action ) => name == "gui.click" || name == "gui.change" || name == "gui.submit"
		|| name == "gui.key" && action != "cancel" && action != "scoreboard-up";
}
