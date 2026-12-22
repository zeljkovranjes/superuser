/// <summary>Chat styling is typed at the point of use. Never interpolate a document string as a rule or URL.</summary>
public static class SBChatPaint
{
	public static string Hex( string value ) => SuperuserPrefixColor.ParseHex( value ) >= 0 ? value : "";

	public static void Apply( Sandbox.UI.Panel panel, SBChatSurface surface, int part )
	{
		if ( !surface.Enabled ) return;
		var style = surface.Style( part );
		var condition = style.Condition;
		if ( part > SBChatSurface.Row || !surface.Columns && part < SBChatSurface.Row )
		{
			if ( part == SBChatSurface.Scroll )
			{
				if ( condition == "Never" || condition == "Closed" ) panel.Style.Set( "scrollbar-width", "0px" );
			}
			else
			{
				if ( condition == "Never" ) panel.Style.Set( "display", "none" );
				if ( condition == "Open" ) panel.AddClass( "chat-open-only" );
				if ( condition == "Closed" ) panel.AddClass( "chat-closed-only" );
				if ( condition == "Always" ) panel.AddClass( "chat-always" );
			}
		}
		var font = style.Font;
		if ( font == "Gothic A1" || font == "Roboto Mono" || font == "Superuser CJK" ) panel.Style.FontFamily = font;
		var size = style.Size;
		var weight = style.Weight;
		if ( size > 0 ) panel.Style.FontSize = Sandbox.UI.Length.Pixels( Math.Max( 8, size ) );
		if ( weight > 0 ) panel.Style.Set( "font-weight", Math.Max( 100, weight ).ToString() );
		var fill = style.Fill;
		var end = style.End;
		var ink = style.Ink;
		var edge = style.Edge;
		var padding = style.Padding;
		var space = style.Space;
		var opacity = style.Opacity;
		var radius = style.Radius;
		var border = style.Border;
		var shadow = style.Shadow;
		var glow = style.Glow;
		var blur = style.Blur;
		if ( part == SBChatSurface.Scroll )
		{
			if ( ink != "" ) panel.Style.Set( "scrollbar-thumb-color", ink );
			if ( fill != "" ) panel.Style.Set( "scrollbar-track-color", fill );
			if ( size > 0 && condition != "Never" && condition != "Closed" ) panel.Style.Set( "scrollbar-width", size + "px" );
			return;
		}
		if ( ink != "" ) SBChatRow.Tint( panel, ink, false );
		if ( fill != "" )
		{
			panel.Style.BackgroundColor = SuperuserColours.Parse( fill );
			if ( end != "" ) panel.Style.Set( "background-image", "linear-gradient(" + style.Angle + "deg, " + fill + ", " + end + ")" );
		}
		if ( padding >= 0 ) panel.Style.Set( "padding", padding + "px" );
		if ( space >= 0 ) panel.Style.Set( "gap", space + "px" );
		if ( opacity != 100 ) panel.Style.Opacity = opacity / 100f;
		if ( radius >= 0 ) panel.Style.Set( "border-radius", radius + "px" );
		if ( edge != "" ) panel.Style.BorderColor = SuperuserColours.Parse( edge );
		if ( border >= 0 ) panel.Style.BorderWidth = Sandbox.UI.Length.Pixels( border );
		if ( blur >= 0 ) panel.Style.Set( "backdrop-filter", "blur(" + blur + "px)" );
		if ( shadow >= 0 ) panel.Style.Set( panel is Sandbox.UI.Label ? "text-shadow" : "box-shadow",
			shadow == 0 ? "none" : "0px 1px " + shadow + "px " + (glow == "" ? "#000000" : glow) );
	}
}

public sealed class SBChatSenderStyle
{
	public string Ink, Fill, Glow, Badge, Rank;
	public SBChatSenderStyle( JsonObject source )
	{
		Ink = Read( source, "nameInk" );
		Fill = Read( source, "bubble" );
		Glow = Read( source, "glow" );
		Badge = source.ContainsKey( "badge" ) ? SBChatText.Clean( SuperuserJson.Text( source, "badge", 32, "chat" ), 32 ) : "";
		Rank = SBChatText.Clean( SuperuserJson.Text( source, "rankTitle", 64, "chat" ), 64 );
	}
	static string Read( JsonObject source, string key ) => source.ContainsKey( key ) ? SBChatPaint.Hex( SuperuserJson.Text( source, key, 7, "chat" ) ) : "";
}
