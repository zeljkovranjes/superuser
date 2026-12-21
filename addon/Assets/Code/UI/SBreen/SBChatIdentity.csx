/// <summary>History survives script reloads. Dispatch clicks through the current panel, not a captured delegate.</summary>
public sealed class SBChatIdentity : Sandbox.UI.Panel
{
	SBChatView _view;
	string _sender;
	string _name;

	public SBChatIdentity( SBChatView view, string sender, string name )
	{
		_view = view;
		_sender = sender;
		_name = name;
		AddClass( "sb-chat-identity" );
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		Open( e );
	}

	protected override void OnRightClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnRightClick( e );
		Open( e );
	}

	void Open( Sandbox.UI.MousePanelEvent e )
	{
		if ( _view.Previewing || !_view.Typing ) return;
		e.StopPropagation();
		_view.PlayerMenu( _sender, _name );
	}
}
