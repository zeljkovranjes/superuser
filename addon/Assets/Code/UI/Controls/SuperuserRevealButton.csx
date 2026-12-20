/// <summary>
/// Momentary key preview. Only the field ever owns the key; no tooltip, secondary label or animation copies it.
/// </summary>
public sealed class SuperuserRevealButton : Sandbox.UI.Panel
{
	SuperuserSecretField _field;
	Sandbox.UI.Label _icon;
	string _held = "";
	float _until;
	public System.Func<bool> CanReveal { get; set; }

	public SuperuserRevealButton( SuperuserSecretField field )
	{
		_field = field;
		AddClass( "superuser-icon-button" );
		_icon = SuperuserIcons.Add( this, "eye" );
		AcceptsFocus = true;
		System.Action hide = Mask;
		AddEventListener( "onblur", hide );
	}

	void Begin( string button )
	{
		if ( _held != "" || CanReveal is null || !CanReveal() || _field.Secret == "" || _field.HasClass( "disabled" ) ) return;
		Focus();
		_held = button;
		_until = RealTime.Now + 5f;
		_field.Reveal( true );
		SuperuserIcons.Set( _icon, "eye-off" );
		AddClass( "active" );
	}

	void Mask()
	{
		if ( _held == "" ) return;
		_held = "";
		if ( _field.IsValid() ) _field.Reveal( false );
		SuperuserIcons.Set( _icon, "eye" );
		RemoveClass( "active" );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		Begin( "pointer" );
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( e.MouseButton == MouseButtons.Left ) Mask();
	}

	public override void OnButtonEvent( Sandbox.UI.ButtonEvent e )
	{
		var button = e.Button.ToLowerInvariant();
		if ( HasFocus && (button == "space" || button == "enter" || button == "pad_enter") )
		{
			e.StopPropagation = true;
			if ( e.Pressed ) Begin( button );
			else if ( _held == button ) Mask();
			return;
		}
		base.OnButtonEvent( e );
	}

	protected override void OnEscape( Sandbox.UI.PanelEvent e )
	{
		if ( _held == "" ) return;
		Mask();
		e.StopPropagation();
		SuperuserEscape.Take();
	}

	// Hidden panels may no longer tick. Mask immediately when the menu or a containing window disappears.
	protected override void OnVisibilityChanged()
	{
		base.OnVisibilityChanged();
		if ( !IsVisible ) Mask();
	}

	public override void Tick()
	{
		base.Tick();
		if ( _held == "" ) return;
		if ( !HasFocus || !IsVisible || !Mouse.Active || !_field.IsRevealed || RealTime.Now >= _until
			|| _field.HasClass( "disabled" ) || CanReveal is null || !CanReveal() ) Mask();
		else if ( _held == "pointer" && (!HasActive || !HasHovered) ) Mask();
		else _field.Advance();
	}
}
