/// <summary>The standard icon button handles clicks and keyboard activation. Its parent tracks the left drag.</summary>
public sealed class SBChatTrayHandle : Sandbox.UI.Panel
{
	SBChatTray _tray;

	public SBChatTrayHandle( SBChatTray tray )
	{
		_tray = tray;
		AddClass( "sb-tray-handle" );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton == MouseButtons.Left ) _tray.Press();
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( e.MouseButton == MouseButtons.Left ) _tray.Release();
	}

	public override void OnDeleted()
	{
		_tray.Close();
		base.OnDeleted();
	}
}
