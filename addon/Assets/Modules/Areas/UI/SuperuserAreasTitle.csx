/// <summary>
/// An area's welcome title on this machine: its title, and the subtitle under it, centred in the upper third of the
/// screen, fading in and out over a few seconds. Styled in code (players don't receive the menu's stylesheets). A new
/// title replaces the one showing.
/// </summary>
public sealed class SuperuserAreasTitle : Sandbox.UI.Panel
{
	const float ShowSeconds = 3.5f;
	const float GoneSeconds = 4.5f;
	const string Sheet = ".area-welcome { position: absolute; left: 0px; right: 0px; top: 24%; flex-direction: column; align-items: center; gap: 6px; opacity: 0; transition: opacity 0.5s ease-out; pointer-events: none; }"
		+ ".area-welcome.shown { opacity: 1; }"
		+ ".area-welcome-title { font-family: Gothic A1; font-size: 44px; font-weight: 800; color: #ffffff; text-shadow: 0px 2px 8px rgba(0,0,0,0.85); white-space: nowrap; }"
		+ ".area-welcome-subtitle { font-family: Gothic A1; font-size: 20px; font-weight: 600; color: #e4e6eb; text-shadow: 0px 1px 6px rgba(0,0,0,0.85); max-width: 70%; text-align: center; }";

	Sandbox.UI.Label _title;
	Sandbox.UI.Label _subtitle;
	RealTimeSince _since;
	bool _shown;

	SuperuserAreasTitle( string title, string subtitle )
	{
		StyleSheet.Parse( Sheet, false );
		AddClass( "area-welcome" );
		_title = AddChild( new Sandbox.UI.Label( title, "area-welcome-title" ) );
		_subtitle = AddChild( new Sandbox.UI.Label( subtitle, "area-welcome-subtitle" ) );
		_subtitle.Style.Display = subtitle == "" ? Sandbox.UI.DisplayMode.None : Sandbox.UI.DisplayMode.Flex;
		_since = 0f;
	}

	/// <summary>Shows a title (the host sent it to this player).</summary>
	public static void Show( Scene scene, string title, string subtitle )
	{
		var screen = SuperuserAreasScreen.Find( scene );
		if ( screen is not null ) screen.Welcome( title, subtitle );
	}

	/// <summary>Puts a title on the areas' layer, replacing the one showing.</summary>
	public static void Add( Sandbox.UI.Panel root, string title, string subtitle )
	{
		foreach ( var child in root.Children.ToList() )
			if ( child is SuperuserAreasTitle ) child.Delete( true );
		root.AddChild( new SuperuserAreasTitle( title, subtitle ) );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !_shown && _since > 0.05f )
		{
			_shown = true;
			AddClass( "shown" );
		}
		if ( _shown && _since > ShowSeconds && HasClass( "shown" ) ) RemoveClass( "shown" );
		if ( _since > GoneSeconds ) Delete( true );
	}
}
