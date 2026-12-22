/// <summary>Drag in screen space. Only the final, snapped delta crosses into the VM.</summary>
public sealed class SBGuiGrip
{
	readonly SBGuiWidget _item;
	readonly SBGuiView _view;
	Sandbox.UI.Panel _corner, _vertical, _horizontal;
	Vector2 _origin, _delta;
	Rect _initial;
	bool _sizing, _framed;
	float _scale, _shrink, _shown;
	public bool Moving;

	public SBGuiGrip( SBGuiWidget item, SBGuiView view ) { _item = item; _view = view; }

	public void Configure()
	{
		if ( !_item.Node.Resize )
		{
			if ( _corner is not null ) { _corner.Delete( true ); _corner = null; }
			return;
		}
		if ( _corner.IsValid() && !_corner.IsDeleting ) return;
		_corner = _item.AddChild<Sandbox.UI.Panel>();
		_corner.Style.Position = PositionMode.Absolute;
		_corner.Style.Right = Length.Pixels( 0 );
		_corner.Style.Bottom = Length.Pixels( 0 );
		_shown = 0;
		Fit();
		_corner.Style.Set( "background-color", "#69afff" );
		_corner.Style.PointerEvents = PointerEvents.None;
	}

	// The corner keeps its size on screen, however small the simulator draws the chat.
	public void Fit()
	{
		if ( _corner is null ) return;
		var shrink = MathF.Max( 0.01f, SBWorkbenchControl.Scale( _item ) );
		if ( shrink == _shown ) return;
		_shown = shrink;
		_corner.Style.Width = _corner.Style.Height = Length.Pixels( 9 / shrink );
	}

	public void Start()
	{
		_origin = _item.FindRootPanel().MousePosition;
		_initial = _item.Box.Rect;
		// A chat simulator is drawn smaller than it is laid out. Boxes and snapping use the layout, the mouse the screen.
		_shrink = MathF.Max( 0.01f, SBWorkbenchControl.Scale( _item ) );
		_scale = _item.ScaleFromScreen;
		var room = _initial.Size - _item.MousePosition;
		var corner = 11 / (_scale * _shrink);
		_sizing = _item.Node.Resize && room.x <= corner && room.y <= corner;
		_delta = Vector2.Zero;
		Moving = true;
	}

	static void Axis( float left, float width, float target, bool sizing, ref float closest, ref float snap )
	{
		for ( var i = sizing ? 2 : 0; i < 3; i++ )
		{
			var d = target - left - width * i / 2;
			if ( MathF.Abs( d ) >= MathF.Abs( closest ) ) continue;
			closest = d;
			snap = target;
		}
	}

	Sandbox.UI.Panel Guide( Sandbox.UI.Panel line, bool vertical, float position )
	{
		if ( !float.IsFinite( position ) )
		{
			if ( line is not null ) line.Style.Display = DisplayMode.None;
			return line;
		}
		if ( line is null )
		{
			// Lines are placed from the box that holds this part, so that box has to be the one they measure from.
			var frame = _item.Parent;
			if ( frame.ComputedStyle.Position == PositionMode.Static ) { frame.Style.Position = PositionMode.Relative; _framed = true; }
			line = frame.AddChild<Sandbox.UI.Panel>();
			line.Style.Position = PositionMode.Absolute;
			line.Style.PointerEvents = PointerEvents.None;
			line.Style.ZIndex = 200;
			line.Style.Set( "background-color", "#63c7ffcc" );
			line.Style.Width = vertical ? Length.Pixels( 1 ) : Length.Percent( 100 );
			line.Style.Height = vertical ? Length.Percent( 100 ) : Length.Pixels( 1 );
		}
		line.Style.Display = DisplayMode.Flex;
		if ( vertical ) line.Style.Left = Length.Pixels( (position - line.Parent.Box.Rect.Left) * _scale );
		else line.Style.Top = Length.Pixels( (position - line.Parent.Box.Rect.Top) * _scale );
		return line;
	}

	public void Move()
	{
		var raw = (_item.FindRootPanel().MousePosition - _origin) / _shrink;
		var x = _initial.Left + (_sizing ? 0 : raw.x);
		var y = _initial.Top + (_sizing ? 0 : raw.y);
		var w = _initial.Width + (_sizing ? raw.x : 0);
		var h = _initial.Height + (_sizing ? raw.y : 0);
		var dx = 5f;
		var dy = 5f;
		var sx = float.NaN;
		var sy = float.NaN;
		foreach ( var panel in _item.Parent.Children )
		{
			if ( panel == _item || panel is not SBGuiWidget widget || widget.Node.Grip == "" || panel.Box is null ) continue;
			var rect = panel.Box.Rect;
			for ( var i = 0; i < 3; i++ )
			{
				Axis( x, w, rect.Left + rect.Width * i / 2, _sizing, ref dx, ref sx );
				Axis( y, h, rect.Top + rect.Height * i / 2, _sizing, ref dy, ref sy );
			}
		}
		var frame = _item.Parent.Box.Rect;
		for ( var i = 0; i < 3; i++ )
		{
			Axis( x, w, frame.Left + frame.Width * i / 2, _sizing, ref dx, ref sx );
			Axis( y, h, frame.Top + frame.Height * i / 2, _sizing, ref dy, ref sy );
		}
		_vertical = Guide( _vertical, true, sx );
		_horizontal = Guide( _horizontal, false, sy );
		_delta = (raw + new Vector2( float.IsFinite( sx ) ? dx : 0, float.IsFinite( sy ) ? dy : 0 )) * _scale;
		if ( _sizing )
		{
			_item.Style.Width = Length.Pixels( MathF.Max( 1, _initial.Width * _scale + _delta.x ) );
			_item.Style.Height = Length.Pixels( MathF.Max( 1, _initial.Height * _scale + _delta.y ) );
		}
		else
		{
			_item.Style.MarginLeft = Length.Pixels( _delta.x );
			_item.Style.MarginTop = Length.Pixels( _delta.y );
		}
	}

	public void Finish( bool commit )
	{
		if ( !Moving ) return;
		Moving = false;
		if ( _vertical is not null ) { _vertical.Delete( true ); _vertical = null; }
		if ( _horizontal is not null ) { _horizontal.Delete( true ); _horizontal = null; }
		if ( _framed ) { _item.Parent.Style.Position = null; _framed = false; }
		if ( _sizing ) { _item.Style.Width = null; _item.Style.Height = null; }
		else { _item.Style.MarginLeft = null; _item.Style.MarginTop = null; }
		_item.RestorePaint();
		if ( !commit || !_view.Interactive ) return;
		var mount = _view.Mount;
		mount.App.Enqueue( mount, "gui.drag", SBDataValue.Text( mount.Run.Surface.Id ), SBDataValue.Text( _item.Node.Grip + (_sizing ? ":size" : "") ),
			SBDataValue.Number( Math.Round( _delta.x ) ), SBDataValue.Number( Math.Round( _delta.y ) ) );
	}
}
