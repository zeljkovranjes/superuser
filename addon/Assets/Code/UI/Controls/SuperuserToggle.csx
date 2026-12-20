/// <summary>
/// Click, Space, Enter or the containing property row flips the switch. Dragging previews
/// either state, but commits only on release: crossing the midpoint must not send a series of settings changes.
/// </summary>
public sealed class SuperuserToggle : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _track;
	Sandbox.UI.Panel _knob;
	bool _held;
	bool _dragged;
	float _press;
	bool _preview;

	public System.Action<bool> Changed { get; set; }
	public bool Value { get; private set; }
	public bool Default { get; set; }
	public void Squish()
	{
		AddClass( "squish" );
	}

	public SuperuserToggle()
	{
		AddClass( "superuser-toggle" );
		_track = AddChild<Sandbox.UI.Panel>( "track" );
		_knob = _track.AddChild<Sandbox.UI.Panel>( "knob" );
		AcceptsFocus = true;
		System.Action cancel = Cancel;
		AddEventListener( "onblur", cancel );
	}

	/// <summary>Shows a state; <paramref name="notify"/> also tells <see cref="Changed"/>.</summary>
	public void Set( bool on, bool notify )
	{
		Value = on;
		if ( !_held ) SetClass( "on", on );
		var changed = Changed;
		if ( notify && changed is not null ) changed( on );
	}

	public void Flip()
	{
		if ( !HasClass( "disabled" ) ) Set( !Value, true );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left || HasClass( "disabled" ) ) return;
		e.StopPropagation();
		Focus();
		_held = true;
		_dragged = false;
		_preview = Value;
		_press = _track.MousePosition.x;
	}

	void Preview()
	{
		var offset = _track.MousePosition.x - _press;
		if ( !_dragged && MathF.Abs( offset ) * ScaleFromScreen < 4f ) return;
		var width = _track.Box.Rect.Width;
		var height = _track.Box.Rect.Height;
		var travel = width - height;
		if ( travel <= 0f ) return;
		if ( !_dragged )
		{
			_dragged = true;
			AddClass( "dragging" );
		}
		var left = ((Value ? travel : 0f) + offset).Clamp( 0f, travel );
		_preview = left > travel * 0.5f;
		SetClass( "on", _preview );
		_knob.Style.Left = Sandbox.UI.Length.Pixels( left * ScaleFromScreen );
	}

	protected override void OnMouseMove( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseMove( e );
		if ( _held ) Preview();
	}

	void Release( bool commit )
	{
		_held = false;
		if ( !_dragged ) return;
		RemoveClass( "dragging" );
		_knob.Style.Left = null;
		if ( commit && !HasClass( "disabled" ) && _preview != Value ) Set( _preview, true );
		else SetClass( "on", Value );
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( !_held || e.MouseButton != MouseButtons.Left ) return;
		Preview();
		Release( true );
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		e.StopPropagation();
		if ( !_dragged ) Flip();
	}

	void Cancel()
	{
		if ( !_held ) return;
		Release( false );
		_dragged = true;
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
		var button = e.Button.ToLowerInvariant();
		if ( button == "space" || button == "enter" || button == "pad_enter" )
		{
			e.StopPropagation = true;
			if ( !_held ) Flip();
			return;
		}
		base.OnButtonTyped( e );
	}
}
