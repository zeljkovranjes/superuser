/// <summary>Drop targets are visible rows from this preview only. Reordering remains a script decision.</summary>
public sealed class SBWorkbenchLayer : Sandbox.UI.Panel
{
	SBWorkbenchField _field;
	SBGuiView _view;
	SBGuiNode _node;
	SBWorkbenchLayer _target;
	Vector2 _start;
	bool _held, _dragging;

	public SBWorkbenchLayer( SBWorkbenchField field, SBGuiView view, SBGuiNode node )
	{
		_field = field;
		_view = view;
		_node = node;
		AcceptsFocus = true;
		// Capture and drag use the panel itself, but it is painted like every other selectable studio row.
		AddClass( "superuser-action superuser-button ghost studio-entry wb-layer" );
		SuperuserIcons.Add( this, "sort" );
		var caption = SBWorkbenchControl.Literal( SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "wb-key" ) ) ) );
		caption.Text = node.Caption;
		Tooltip = node.Hint == "" ? node.Caption : node.Hint;
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left || !_field.Active() ) return;
		e.StopPropagation();
		Focus();
		_held = true;
		_start = FindRootPanel().MousePosition;
		SetMouseCapture( true );
	}

	bool ContainsPointer( Vector2 point )
	{
		if ( !Box.Rect.IsInside( point ) || !_field.Active() ) return false;
		for ( var at = Parent; at is not null && at != _view; at = at.Parent )
			if ( at.HasClass( "wb-properties" ) && !at.Box.Rect.IsInside( point ) ) return false;
		return true;
	}

	void Hover( SBWorkbenchLayer next )
	{
		if ( _target == next ) return;
		if ( _target is not null && _target.IsValid() ) _target.RemoveClass( "drop" );
		_target = next;
		if ( next is not null ) next.AddClass( "drop" );
	}

	protected override void OnMouseMove( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseMove( e );
		if ( !_held || !_field.Active() ) return;
		var point = FindRootPanel().MousePosition;
		if ( !_dragging && (point - _start).Length < 4f * ScaleToScreen ) return;
		_dragging = true;
		AddClass( "dragging" );
		foreach ( var panel in _view.Descendants )
		{
			if ( panel is not SBWorkbenchLayer row || row == this || !row.ContainsPointer( point ) ) continue;
			Hover( row );
			return;
		}
		Hover( null );
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( !_held || e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		var target = _target;
		var drag = _dragging;
		Cancel();
		if ( !_field.Active() ) return;
		var point = FindRootPanel().MousePosition;
		if ( drag && target is not null && target.IsValid() && target.ContainsPointer( point ) ) _view.Mount.Event( "gui.change", _node.Id, target._node.Id );
		else if ( !drag && ContainsPointer( point ) ) _view.Mount.Event( "gui.click", _node.Id, "" );
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		if ( _field.Active() && (e.Button == "enter" || e.Button == "space") )
		{
			e.StopPropagation = true;
			_view.Mount.Event( "gui.click", _node.Id, "" );
			return;
		}
		base.OnButtonTyped( e );
	}

	public void Cancel()
	{
		if ( !_held ) return;
		Hover( null );
		_held = false;
		_dragging = false;
		RemoveClass( "dragging" );
		SetMouseCapture( false );
	}

	public override void OnDeleted()
	{
		Cancel();
		base.OnDeleted();
	}
}
