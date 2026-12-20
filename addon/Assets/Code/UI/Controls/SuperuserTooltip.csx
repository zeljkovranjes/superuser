/// <summary>Native tooltips are siblings of the component panel, not children of the menu.</summary>
public static class SuperuserTooltip
{
	// Only on Superuser's own ScreenPanels. Keep the text metadata used by controls such as chart readouts.
	public static void Suppress( Sandbox.UI.Panel panel )
	{
		var screen = panel.FindRootPanel();
		if ( screen is null || screen.HasClass( "superuser-screen" ) ) return;
		screen.AddClass( "superuser-screen" );
		screen.StyleSheet.Parse( ".superuser-screen > .tooltip { display: none; }" );
	}
}
