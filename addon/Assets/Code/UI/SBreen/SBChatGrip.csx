/// <summary>The native press owner keeps receiving moves outside the grip. Measure from the screen,
/// not from the moving panel, and persist only the final clamped position.</summary>
public sealed class SBChatGrip : Sandbox.UI.Panel
{
	SBChatView _view;
	bool _resize;
	Vector2 _origin;
	Rect _initial;
	bool _pressed;

	public SBChatGrip( SBChatView view, bool resize )
	{
		_view = view;
		_resize = resize;
		AddClass( resize ? "sb-chat-resize" : "sb-chat-move" );
		if ( resize ) AddChild<Sandbox.UI.Panel>( "corner" );
		else AddChild<Sandbox.UI.Panel>( "handle" );
	}

	public static void Restore( SBChatView view, bool reset )
	{
		if ( reset )
		{
			SuperuserUiMemory.SetFlag( "chat/custom", false );
			SuperuserUiMemory.Flush( true );
		}
		var layout = view.Layout;
		var bounds = view.Parent.Box.Rect;
		var scale = view.ScaleFromScreen;
		if ( bounds.Width <= 0f || bounds.Height <= 0f || scale <= 0f ) return;
		var custom = layout.Movable && SuperuserUiMemory.GetFlag( "chat/custom", false );
		var width = custom ? SuperuserUiMemory.GetNumber( "chat/width", (int)layout.Width ) : layout.Width;
		var height = custom ? SuperuserUiMemory.GetNumber( "chat/height", (int)layout.Height ) : layout.Height;
		var x = custom ? SuperuserUiMemory.GetNumber( "chat/x", (int)layout.Margin ) : layout.Margin;
		var bottom = layout.PlatformAnchor ? bounds.Height * scale * 0.20f : layout.Margin;
		var y = layout.Top ? layout.Margin : bounds.Height * scale - bottom - MathF.Min( height, bounds.Height * scale * SBChatLayout.ScreenPercent / 100f );
		var design = layout.Surface;
		if ( !custom && design.Enabled && design.Get( "position" ) != "Platform" )
		{
			var position = design.Get( "position" );
			var dx = MathF.Max( 0, bounds.Width * scale - width );
			var dy = MathF.Max( 0, bounds.Height * scale - height );
			x = position == "Custom" ? design.Number( "x", 0, 0, 1920 ) * bounds.Width * scale / 1920f
				: position.Contains( "left" ) ? layout.Margin : position.Contains( "right" ) ? dx - layout.Margin : dx / 2;
			y = position == "Custom" ? design.Number( "y", 0, 0, 1080 ) * bounds.Height * scale / 1080f
				: position.StartsWith( "Top" ) ? layout.Margin : position.StartsWith( "Bottom" ) ? dy - layout.Margin : dy / 2;
		}
		if ( custom ) y = SuperuserUiMemory.GetNumber( "chat/y", (int)y );
		Place( view, x, y, width, height, false, false );
	}

	static void Place( SBChatView view, float x, float y, float width, float height, bool resize, bool save )
	{
		var w = view.Parent.Box.Rect.Width * view.ScaleFromScreen;
		var h = view.Parent.Box.Rect.Height * view.ScaleFromScreen;
		var maxW = MathF.Min( SBChatLayout.MaxPanelWidth, view.Layout.PlatformAnchor ? w : w * SBChatLayout.ScreenPercent / 100f );
		var maxH = MathF.Min( SBChatLayout.MaxPanelHeight, h * SBChatLayout.ScreenPercent / 100f );
		if ( resize ) { maxW = MathF.Min( maxW, w - x ); maxH = MathF.Min( maxH, h - y ); }
		width = MathF.Min( maxW, MathF.Max( width, 264f ) );
		height = MathF.Min( maxH, MathF.Max( height, 144f ) );
		x = Math.Clamp( x, 0f, w - width );
		y = Math.Clamp( y, 0f, h - height );
		// Sample the old scroll range before the new width reflows messages and GIFs.
		if ( view.Typing && (resize || !view.Dragging) ) view.MediaResized();
		view.Style.Width = Sandbox.UI.Length.Pixels( width );
		view.SetClass( "narrow", width < 328f );
		view.Style.Left = Sandbox.UI.Length.Pixels( x );
		if ( view.Layout.PlatformAnchor && (!view.Layout.Surface.Enabled || view.Layout.Surface.Get( "position" ) == "Platform") )
		{
			// Save the full rectangle, but use only its bottom edge and height limit for layout.
			view.Style.Top = null;
			view.Style.Bottom = Sandbox.UI.Length.Pixels( h - y - height );
			view.Style.Height = null;
			view.Style.MaxHeight = Sandbox.UI.Length.Pixels( height );
		}
		else
		{
			view.Style.Bottom = null;
			view.Style.Top = Sandbox.UI.Length.Pixels( y );
			view.Style.Height = Sandbox.UI.Length.Pixels( height );
		}
		if ( !save ) return;
		SuperuserUiMemory.SetFlag( "chat/custom", true );
		SuperuserUiMemory.SetNumber( "chat/x", (int)x );
		SuperuserUiMemory.SetNumber( "chat/y", (int)y );
		SuperuserUiMemory.SetNumber( "chat/width", (int)width );
		SuperuserUiMemory.SetNumber( "chat/height", (int)height );
		SuperuserUiMemory.Flush( true );
	}

	protected override void OnRightClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnRightClick( e );
		if ( _resize || !_view.Typing ) return;
		e.StopPropagation();
		var menu = SuperuserContextMenu.OpenAt( _view, Mouse.Position );
		System.Action reset = () => { Restore( _view, true ); _view.FocusInput(); };
		menu.Add( "reset", SuperuserLocale.Text( "Reset chat layout" ), "", true, "", reset );
		_view.LookAction( menu );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( !_view.Typing || e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		SetMouseCapture( true );
		_pressed = true;
		_view.Dragging = true;
		_origin = FindRootPanel().MousePosition;
		_initial = _view.Box.Rect;
		if ( _view.HasClass( "docked" ) )
		{
			var max = _view.Layout.Height;
			if ( SuperuserUiMemory.GetFlag( "chat/custom", false ) ) max = SuperuserUiMemory.GetNumber( "chat/height", (int)max );
			var limit = MathF.Min( max * ScaleToScreen, _view.Parent.Box.Rect.Height * SBChatLayout.ScreenPercent / 100f );
			_initial = new Rect( _initial.Left, _initial.Bottom - limit, _initial.Width, limit );
		}
	}

	void ApplyDrag( bool save )
	{
		var delta = FindRootPanel().MousePosition - _origin;
		var bounds = _view.Parent.Box.Rect;
		var x = _initial.Left - bounds.Left + (_resize ? 0f : delta.x);
		var y = _initial.Top - bounds.Top + (_resize ? 0f : delta.y);
		var width = _initial.Width + (_resize ? delta.x : 0f);
		var height = _initial.Height + (_resize ? delta.y : 0f);
		var scale = ScaleFromScreen;
		Place( _view, x * scale, y * scale, width * scale, height * scale, _resize, save && delta.Length > 1f );
	}

	protected override void OnMouseMove( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseMove( e );
		if ( _pressed && _view.Dragging ) ApplyDrag( false );
	}

	public void CancelDrag()
	{
		if ( !_pressed ) return;
		SetMouseCapture( false );
		_pressed = false;
		_view.Dragging = false;
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( !_pressed || e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		SetMouseCapture( false );
		_pressed = false;
		if ( !_view.Dragging ) return;
		_view.Dragging = false;
		ApplyDrag( true );
		_view.FocusInput();
	}
}
