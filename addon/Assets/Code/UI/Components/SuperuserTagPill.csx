/// <summary>A compact action button whose explicit tooltip takes precedence over clipped text.</summary>
public static class SuperuserTagPill
{
	public static SuperuserButton Add( Sandbox.UI.Panel parent, string text, string tone, System.Action action )
	{
		var button = parent.AddChild( new SuperuserButton( text, "tag-pill", action ) );
		button.GetChild( 0, false ).AddClass( "no-clip-tip" );
		if ( !string.IsNullOrEmpty( tone ) ) Set( button, text, tone );
		return button;
	}

	/// <summary>Rebind a pooled button without replacing its click handler. An empty tone restores neutral.</summary>
	public static void Set( SuperuserButton button, string text, string tone )
	{
		if ( button.Text != text ) button.Text = text;
		button.SetClass( "permissions", tone == "permissions" );
		button.SetClass( "config", tone == "config" );
		button.SetClass( "moderation", tone == "moderation" );
	}
}
