/// <summary>Shared Breen popup layout. Add content to Body; requesting Footer or adding an action creates the strip.</summary>
public class ModalShell : Sandbox.UI.Panel
{
	public Sandbox.UI.Panel Body { get; private set; }
	public Sandbox.UI.Panel Tools { get; private set; }
	public SuperuserIconButton CloseButton { get; private set; }
	public Sandbox.UI.Panel ActionBar { get; private set; }

	public Sandbox.UI.Panel Footer
	{
		get
		{
			if ( ActionBar is null ) ActionBar = AddChild<Sandbox.UI.Panel>( "modal-footer" );
			return ActionBar;
		}
	}

	/// <summary>Sizes sm, md and lg. The dialog owns dismissal so embedded shells can share the same layout.</summary>
	public void BuildShell( string size, string title, string subtitle, System.Action close )
	{
		AddClass( "superuser-modal" );
		AddClass( "size-" + size );
		var header = AddChild<Sandbox.UI.Panel>( "modal-header" );
		var titles = header.AddChild<Sandbox.UI.Panel>( "modal-titles" );
		SuperuserText.Clip( titles.AddChild( new Sandbox.UI.Label( title ) ) ).AddClass( "modal-title" );
		if ( !string.IsNullOrEmpty( subtitle ) ) SuperuserText.Clip( titles.AddChild( new Sandbox.UI.Label( subtitle ) ) ).AddClass( "modal-subtitle" );
		Tools = header.AddChild<Sandbox.UI.Panel>( "modal-tools" );
		CloseButton = header.AddChild( new SuperuserIconButton( "close", SuperuserLocale.Text( "Close" ), "Esc", close ) );
		CloseButton.AddClass( "modal-close" );
		Body = AddChild<Sandbox.UI.Panel>( "modal-body superuser-scroll" );
	}

	public SuperuserButton AddAction( string label, string kind, System.Action action )
	{
		return Footer.AddChild( new SuperuserButton( label, kind, action ) );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		e.StopPropagation();
	}
}
