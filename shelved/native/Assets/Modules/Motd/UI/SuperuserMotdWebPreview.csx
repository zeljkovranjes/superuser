/// <summary>
/// Steam owns hit testing and URL resolution. A WebPanel exposes its current URL, not a cancellable navigation
/// callback. Restore the message on the first same-frame link navigation and ask about that destination only.
/// </summary>
public sealed class SuperuserMotdWebPreview : Sandbox.UI.WebPanel
{
	string _address;
	string _pressedOn;
	SuperuserStatusMark _wait;
	float _hintAt;
	SuperuserMotdNavigation _navigation = new SuperuserMotdNavigation();

	public SuperuserMotdWebPreview( string address )
	{
		_address = address;
		Style.FlexGrow = 1;
		Style.MinHeight = Sandbox.UI.Length.Pixels( 0f );
		Style.PointerEvents = Sandbox.UI.PointerEvents.All;
		AcceptsFocus = false;
		_wait = AddChild( new SuperuserStatusMark( SuperuserLocale.Text( "Loading page..." ) ) );
		_wait.AddClass( "motd-page-wait" );
		_wait.Loading( true );
		_hintAt = RealTime.Now + 8f;
		Url = address;
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		if ( e.MouseButton != MouseButtons.Left ) return;
		_pressedOn = Url;
		base.OnMouseDown( e );
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		if ( e.MouseButton != MouseButtons.Left ) return;
		if ( HasHovered && _pressedOn == Url ) _navigation.Click( _pressedOn, RealTime.Now );
		_pressedOn = null;
		base.OnMouseUp( e );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _wait is not null )
		{
			// WebPanel installs its background texture on the first rendered browser frame.
			if ( Style.BackgroundImage is not null && !string.IsNullOrEmpty( Url ) )
			{
				_wait.Delete( true );
				_wait = null;
			}
			else if ( _hintAt > 0f && RealTime.Now >= _hintAt )
			{
				_hintAt = 0f;
				_wait.Loading( false );
				_wait.Text = SuperuserLocale.Text( "Page not showing? Choose Open page to view it in your browser." );
			}
		}
		if ( !_navigation.Waiting ) return;
		var destination = Url;
		if ( !_navigation.Take( destination, RealTime.Now ) ) return;
		Url = _address;
		Game.Overlay.OpenUrl( destination );
	}

	// Explicit fallback for websites which only open new tabs. Never use a page-provided redirect here.
	public void OpenBrowser()
	{
		Game.Overlay.OpenUrl( _address );
	}
}
