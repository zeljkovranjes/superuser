/// <summary>
/// A hosted page may scroll, but cannot take clicks or keyboard focus. WebPanel exposes no link target or
/// cancellable navigation event. Only the configured address, never a redirect, is offered to the browser.
/// </summary>
public sealed class SuperuserMotdWebPreview : Sandbox.UI.Panel
{
	Sandbox.UI.WebPanel _page;
	string _address;

	public SuperuserMotdWebPreview( string address )
	{
		_address = address;
		Style.FlexGrow = 1;
		Style.MinHeight = Sandbox.UI.Length.Pixels( 0f );
		Style.PointerEvents = Sandbox.UI.PointerEvents.All;
		Style.Cursor = "pointer";
		Tooltip = "Open this page in your browser to follow its links.";
		_page = AddChild( new Sandbox.UI.WebPanel() );
		_page.AcceptsFocus = false;
		_page.Style.PointerEvents = Sandbox.UI.PointerEvents.None;
		_page.Style.Width = Sandbox.UI.Length.Percent( 100f );
		_page.Style.Height = Sandbox.UI.Length.Percent( 100f );
		_page.Url = address;
		System.Action open = OpenBrowser;
		AddEventListener( "onclick", open );
	}

	public override void OnMouseWheel( Vector2 value )
	{
		_page.OnMouseWheel( value );
	}

	public void OpenBrowser()
	{
		Game.Overlay.OpenUrl( _address );
	}
}
