/// <summary>
/// Prepares a Superuser root for shared controls, layers and toasts.
/// </summary>
public static class SuperuserUiRoot
{
	const string StyleSheetPath = "/Code/UI/Controls/SuperuserControls.scss";

	// Editor-hosted joins can receive script HUDs without the stylesheet. Mirror .ui-card here.
	public static void HudCard( Sandbox.UI.Panel card )
	{
		card.Style.Set( "background-color", "#191a1e" );
		card.Style.Set( "border", "1px solid rgba(255,255,255,0.06)" );
		card.Style.Set( "border-radius", "8px" );
		card.Style.Set( "padding", "12px" );
		card.Style.Set( "pointer-events", "none" );
	}

	public static void Prepare( Sandbox.UI.Panel root )
	{
		root.StyleSheet.Load( StyleSheetPath );
		root.AddClass( "superuser-ui" );
		root.SetClass( "locale-cjk", SuperuserLocale.NeedsCjkFont() );
		// The disposable loading-screen menu can be built before the scene's UI system.
		var system = SuperuserUiSystem.Current();
		if ( system is not null ) system.Aurora.Attach( root );
	}
}
