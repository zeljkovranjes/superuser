/// <summary>A single tab stop. The pointer previews a rating; release commits it, even after a drag.</summary>
public sealed class SuperuserPeekRating : Sandbox.UI.Panel
{
	Sandbox.UI.Label[] _icons;
	Sandbox.UI.Label _tip;
	Sandbox.UI.Label _popped;
	string[] _labels;
	string _idle;
	string _lit;
	bool _allowClear;
	bool _held;
	bool _settled;
	int _hover;
	int _shown;
	float _width;
	float _tipWidth;

	public int Value { get; private set; }
	public System.Action<int> Changed { get; set; }

	public void Build( int value, int count, string shape, string labels, bool allowClear, bool showTip, bool readOnly, bool disabled )
	{
		AddClass( "superuser-peek-rating" );
		AcceptsFocus = !readOnly && !disabled;
		SetClass( "disabled", disabled );
		SetClass( "read-only", readOnly );
		SetClass( "with-tip", showTip && AcceptsFocus );
		_allowClear = allowClear;
		count = Math.Max( 1, count );
		Value = Math.Clamp( value, 0, count );
		Style.Width = Sandbox.UI.Length.Pixels( count * 32f );
		_idle = shape == "heart" ? "heart" : "star";
		_lit = _idle + "-filled";
		_icons = new Sandbox.UI.Label[count];
		for ( var i = 0; i < count; i++ )
		{
			var slot = AddChild<Sandbox.UI.Panel>( "peek-slot" );
			var lift = slot.AddChild<Sandbox.UI.Panel>( "peek-lift" );
			_icons[i] = SuperuserIcons.Add( lift, _idle );
		}
		if ( showTip && AcceptsFocus )
		{
			var names = (labels ?? "").Split( ',' );
			_labels = new string[count];
			for ( var i = 0; i < count; i++ )
			{
				var name = i < names.Length ? names[i].Trim() : "";
				_labels[i] = name == "" ? (i + 1).ToString() : name;
			}
			_tip = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "peek-tip" ) ) );
		}
		Paint();
	}

	void Paint()
	{
		var peek = _settled ? 0 : _hover;
		var shown = peek == 0 ? Value : peek;
		var lift = peek > 0 && !SuperuserMotion.Calm( this );
		for ( var i = 0; i < _icons.Length; i++ )
		{
			var icon = _icons[i];
			if ( (i < shown) != (i < _shown) )
			{
				SuperuserIcons.Set( icon, i < shown ? _lit : _idle );
				icon.SetClass( "lit", i < shown );
			}
			var face = icon.Parent;
			face.Parent.SetClass( "current", i == Math.Max( Value, 1 ) - 1 );
			var distance = lift ? peek - i - 1 : -1;
			face.SetClass( "peak", distance == 0 );
			face.SetClass( "near", distance == 1 );
			face.SetClass( "middle", distance == 2 );
			face.SetClass( "far", distance == 3 );
			face.SetClass( "tail", distance >= 4 );
		}
		_shown = shown;
		if ( _tip is null ) return;
		_tip.SetClass( "glide", peek > 0 && _tip.HasClass( "visible" ) );
		_tip.SetClass( "visible", peek > 0 );
		if ( peek == 0 ) return;
		_tip.Text = _labels[peek - 1];
		PlaceTip();
	}

	// Keep the bubble inside the field even when the first or last label is long.
	void PlaceTip()
	{
		_tipWidth = _tip.Box.Rect.Width * ScaleFromScreen;
		var half = MathF.Min( _width, _tipWidth ) * 0.5f;
		var center = (_hover - 0.5f) * _width / _icons.Length;
		_tip.Style.Left = Sandbox.UI.Length.Pixels( center.Clamp( half, _width - half ) );
	}

	void Hover( int next )
	{
		if ( _hover == next ) return;
		_hover = next;
		_settled = false;
		RemoveClass( "instant" );
		Paint();
	}

	int AtPointer()
	{
		var rect = Box.Rect;
		var at = MousePosition;
		if ( rect.Width <= 0f || _held && (at.y * ScaleFromScreen < -24f || (at.y - rect.Height) * ScaleFromScreen > 24f) ) return 0;
		return 1 + Math.Clamp( (int)(at.x * _icons.Length / rect.Width), 0, _icons.Length - 1 );
	}

	void Commit( int next, bool pointer )
	{
		var before = Value;
		Value = next;
		_settled = true;
		SetClass( "instant", !pointer );
		Paint();
		var pop = pointer && next > 0 && !SuperuserMotion.Calm( this ) ? _icons[next - 1] : null;
		if ( _popped is not null && _popped != pop )
		{
			_popped.RemoveClass( "pop-a" );
			_popped.RemoveClass( "pop-b" );
		}
		_popped = pop;
		if ( pop is not null )
		{
			var first = !pop.HasClass( "pop-a" );
			pop.SetClass( "pop-a", first );
			pop.SetClass( "pop-b", !first );
		}
		var changed = Changed;
		if ( before != next && changed is not null ) changed( next );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _icons is null ) return;
		var width = Box.Rect.Width * ScaleFromScreen;
		var resized = width != _width;
		if ( resized )
		{
			_width = width;
			var size = MathF.Min( 24f, width / _icons.Length * 0.75f );
			foreach ( var icon in _icons ) icon.Style.FontSize = Sandbox.UI.Length.Pixels( size );
		}
		if ( _held )
		{
			if ( !HasFocus || !AcceptsFocus ) Cancel();
			else Hover( AtPointer() );
		}
		if ( _tip is not null && !_settled && _hover > 0 && (resized || _tipWidth != _tip.Box.Rect.Width * ScaleFromScreen) ) PlaceTip();
	}

	protected override void OnMouseMove( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseMove( e );
		if ( AcceptsFocus ) Hover( AtPointer() );
	}

	protected override void OnMouseOut( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseOut( e );
		if ( !_held ) Hover( 0 );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( !AcceptsFocus || e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		Focus();
		_held = true;
		Hover( AtPointer() );
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( !_held || e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		var next = AtPointer();
		_held = false;
		if ( !AcceptsFocus || !HasFocus || next == 0 ) { Hover( 0 ); return; }
		_hover = HasHovered ? next : 0;
		Commit( _allowClear && next == Value ? 0 : next, true );
	}

	void Cancel()
	{
		_held = false;
		Hover( 0 );
	}

	protected override void OnBlur( Sandbox.UI.PanelEvent e )
	{
		base.OnBlur( e );
		Cancel();
	}

	protected override void OnEscape( Sandbox.UI.PanelEvent e )
	{
		if ( !_held ) return;
		Cancel();
		e.StopPropagation();
		SuperuserEscape.Take();
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		if ( !AcceptsFocus || _held ) { base.OnButtonTyped( e ); return; }
		var key = e.Button.ToLowerInvariant();
		var next = Value;
		if ( key == "right" || key == "up" ) next = Math.Min( Value + 1, _icons.Length );
		else if ( key == "left" || key == "down" ) next = Math.Max( _allowClear ? 0 : 1, Value - 1 );
		else if ( key == "home" ) next = 1;
		else if ( key == "end" ) next = _icons.Length;
		else if ( _allowClear && (key == "backspace" || key == "delete") ) next = 0;
		else if ( key == "space" || key == "enter" || key == "pad_enter" ) next = _allowClear && Value > 0 ? 0 : Math.Max( 1, Value );
		else { base.OnButtonTyped( e ); return; }
		e.StopPropagation = true;
		_hover = 0;
		Commit( next, false );
	}
}
