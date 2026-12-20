/// <summary>
/// Prepares a Superuser root for shared controls, layers and toasts.
/// </summary>
public static class SuperuserUiRoot
{
	const string StyleSheetPath = "/Code/UI/Controls/SuperuserControls.scss";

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
