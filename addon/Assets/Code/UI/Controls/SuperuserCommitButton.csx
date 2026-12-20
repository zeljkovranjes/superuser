/// <summary>
/// React Bits HoldButton, SlideCommit and FuseButton for sBreen. The fixed outer panel owns input;
/// only its contents move. Sent means the command was dispatched, not that it succeeded.
/// </summary>
public sealed class SuperuserCommitButton : Sandbox.UI.Panel
{
	System.Action _invoke;
	bool _slide;
	bool _fuse;
	float _duration;
	string _phase = "";
	string _source = "";
	float _started;
	float _share;
	float _grab;
	float _pausedAt;
	bool _left;
	int _second;
	int _angle;
	Sandbox.UI.Panel _fill;
	Sandbox.UI.Panel _ink;
	Sandbox.UI.Panel _hint;
	Sandbox.UI.Panel _grip;
	Sandbox.UI.Label _arrow;
	Sandbox.UI.Panel _right;
	Sandbox.UI.Panel _leftHalf;
	Sandbox.UI.Label _seconds;

	public SuperuserCommitButton()
	{
		AddClass( "superuser-commit" );
		System.Action cancel = Cancel;
		AddEventListener( "onblur", cancel );
	}

	public void Build( string kind, string label, string icon, string doneLabel, string undoLabel, int durationMs, bool disabled, System.Action invoke )
	{
		Cancel();
		DeleteChildren( true );
		_slide = kind == "ui.slideCommit";
		_fuse = kind == "ui.fuseButton";
		_duration = durationMs > 0 ? durationMs / 1000f : _slide ? 1.5f : _fuse ? 4f : 2f;
		_invoke = invoke;
		AcceptsFocus = !disabled && invoke is not null;
		SetClass( "disabled", !AcceptsFocus );
		SetClass( "slide-commit", _slide );
		SetClass( "fuse-button", _fuse );
		SetClass( "hold-button", !_slide && !_fuse );
		var surface = AddChild<Sandbox.UI.Panel>( "commit-surface" );
		if ( _slide )
		{
			_hint = Face( surface, "slide-hint", "", label );
			var end = _hint.AddChild<Sandbox.UI.Panel>( "slide-end" );
			SuperuserIcons.Add( end, "chevron-right" ).AddClass( "slide-trail" );
			SuperuserIcons.Add( end, "chevron-right" );
			_grip = surface.AddChild<Sandbox.UI.Panel>( "slide-rail" ).AddChild<Sandbox.UI.Panel>( "slide-grip" );
			var standard = SuperuserIcons.Glyph( icon ) == "";
			_arrow = SuperuserIcons.Add( _grip, standard ? "arrow-left" : icon );
			_arrow.AddClass( "slide-arrow" );
			_arrow.SetClass( "point-right", standard );
			Face( _grip, "commit-sent", "check", doneLabel );
			return;
		}

		if ( _fuse )
		{
			Face( surface, "commit-idle", SuperuserIcons.Glyph( icon ) == "" ? "inbox" : icon, label );
			var undo = surface.AddChild<Sandbox.UI.Panel>( "commit-face commit-undo" );
			var timer = undo.AddChild<Sandbox.UI.Panel>( "fuse-timer" );
			_right = timer.AddChild<Sandbox.UI.Panel>( "fuse-right" ).AddChild<Sandbox.UI.Panel>( "fuse-hand" );
			_leftHalf = timer.AddChild<Sandbox.UI.Panel>( "fuse-left" ).AddChild<Sandbox.UI.Panel>( "fuse-hand" );
			var centre = timer.AddChild<Sandbox.UI.Panel>( "fuse-centre" );
			_seconds = centre.AddChild( new Sandbox.UI.Label( "", "fuse-seconds" ) );
			SuperuserText.Clip( undo.AddChild( new Sandbox.UI.Label( undoLabel, "commit-text" ) ) );
		}
		else
		{
			Face( surface, "commit-idle", icon, label );
			_fill = surface.AddChild<Sandbox.UI.Panel>( "hold-fill" );
			var wave = _fill.AddChild<Sandbox.UI.Panel>( "hold-wave" );
			for ( int i = 0; i < 3; i++ ) wave.AddChild<Sandbox.UI.Panel>( "hold-crest" );
			_ink = Face( _fill.AddChild<Sandbox.UI.Panel>( "hold-clip" ), "hold-ink", icon, label );
		}
		Face( surface, "commit-sent", "check", doneLabel );
	}

	Sandbox.UI.Panel Face( Sandbox.UI.Panel parent, string style, string icon, string label )
	{
		var face = parent.AddChild<Sandbox.UI.Panel>( "commit-face" );
		face.AddClass( style );
		if ( SuperuserIcons.Glyph( icon ) != "" ) SuperuserIcons.Add( face, icon );
		SuperuserText.Clip( face.AddChild( new Sandbox.UI.Label( label, "commit-text" ) ) );
		return face;
	}

	bool Ready()
	{
		if ( !AcceptsFocus || !HasFocus || !Mouse.Active || FindRootPanel() is null ) return false;
		Sandbox.UI.Panel at = this;
		while ( at is not null )
		{
			if ( !at.IsVisible || at.IsDeleting || at.HasClass( "disabled" ) || at.HasClass( "hidden" ) ) return false;
			at = at.Parent;
		}
		return true;
	}

	void Phase( string next )
	{
		if ( _phase == next ) return;
		if ( _phase != "" ) RemoveClass( _phase );
		_phase = next;
		if ( next != "" ) AddClass( next );
	}

	void Cancel()
	{
		if ( _phase == "" ) return;
		_source = "";
		Phase( "" );
		if ( _slide ) Slide( 0f );
		else if ( !_fuse ) Fill( 0f );
	}

	void Send()
	{
		if ( !Ready() ) { Cancel(); return; }
		// Dispatch last: an action can remove this entire page or immediately move focus.
		_source = "";
		_started = RealTime.Now;
		Phase( "sent" );
		if ( _slide )
		{
			_grip.Style.Left = Sandbox.UI.Length.Pixels( 0f );
			_hint.Style.Opacity = 0f;
			_arrow.Style.Opacity = 0f;
		}
		else if ( !_fuse ) Fill( 1f );
		System.Action dispatch = _invoke;
		dispatch();
	}

	void Begin( string source )
	{
		if ( !Ready() || _source != "" || _phase == "sent" ) return;
		if ( _phase == "armed" ) { Cancel(); return; }
		_source = source;
		_started = RealTime.Now;
		if ( _slide )
		{
			_grab = MousePosition.x - _share * Travel();
			Phase( "sliding" );
		}
		else if ( _fuse ) Phase( "pressing" );
		else
		{
			Phase( "holding" );
			Fill( 0f );
		}
	}

	void Release( string source )
	{
		if ( _source != source ) return;
		if ( !Ready() || source == "pointer" && !_slide && !HasHovered ) { Cancel(); return; }
		_source = "";
		if ( _slide )
		{
			Drag();
			if ( _share >= 1f ) Send();
			else Cancel();
		}
		else if ( _fuse )
		{
			_started = RealTime.Now;
			_pausedAt = -1f;
			_left = !HasHovered;
			_angle = -1;
			_second = -1;
			Phase( "armed" );
			Dial( 0f );
		}
		else if ( RealTime.Now - _started >= _duration ) Send();
		else Cancel();
	}

	void Fill( float progress )
	{
		var calm = SuperuserMotion.Calm( this );
		_ink.Style.Width = Sandbox.UI.Length.Pixels( Box.Rect.Width * ScaleFromScreen );
		_fill.Style.Width = Sandbox.UI.Length.Percent( calm ? 100f : progress * 100f );
		_fill.Style.Opacity = calm ? progress : 1f;
	}

	// Four pixels on either side of a square grip: its total travel is width minus height at any UI scale.
	float Travel() => Box.Rect.Width - Box.Rect.Height;

	void Drag()
	{
		var travel = Travel();
		var next = travel > 0f ? ((MousePosition.x - _grab) / travel).Clamp( 0f, 1f ) : 0f;
		if ( next != _share ) Slide( next );
	}

	void Slide( float share )
	{
		_share = share;
		_grip.Style.Left = Sandbox.UI.Length.Pixels( share * Travel() * ScaleFromScreen );
		_hint.Style.Opacity = (1f - share / 0.55f).Clamp( 0f, 1f );
		_arrow.Style.Opacity = ((0.95f - share) / 0.4f).Clamp( 0f, 1f );
	}

	// Wipe two masked semicircles clockwise, keeping the seconds upright and centred.
	void Dial( float elapsed )
	{
		var seconds = Math.Max( 1, (int)MathF.Ceiling( _duration - elapsed ) );
		if ( seconds != _second )
		{
			_second = seconds;
			_seconds.Text = seconds.ToString();
			_seconds.SetClass( "tick-even", seconds % 2 == 0 );
		}
		var angle = (int)(elapsed / _duration * 120f) * 3;
		if ( angle == _angle ) return;
		if ( _angle < 0 || _angle < 180 ) Turn( _right, Math.Min( angle, 180 ) );
		if ( _angle < 0 || angle > 180 ) Turn( _leftHalf, Math.Max( 0, angle - 180 ) );
		_angle = angle;
	}

	void Turn( Sandbox.UI.Panel hand, int degrees )
	{
		hand.Style.Set( "transform", "rotate(" + degrees + "deg)" );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _phase == "" ) return;
		if ( !Ready() || _source == "pointer" && (!HasActive || !_slide && !HasHovered) ) { Cancel(); return; }
		var now = RealTime.Now;
		if ( _phase == "sent" )
		{
			if ( now - _started >= (_slide ? _duration : 1.2f) ) Cancel();
			return;
		}
		if ( _slide )
		{
			if ( _source == "pointer" ) Drag();
			return;
		}
		if ( _phase == "pressing" ) return;
		if ( _fuse )
		{
			// Don't pause on the original click. Leaving and coming back gives time to undo.
			if ( !HasHovered ) _left = true;
			if ( _left && HasHovered )
			{
				if ( _pausedAt < 0f ) _pausedAt = now;
				return;
			}
			if ( _pausedAt >= 0f ) { _started += now - _pausedAt; _pausedAt = -1f; }
		}
		var elapsed = now - _started;
		if ( elapsed >= _duration ) Send();
		else if ( _fuse ) Dial( elapsed );
		else Fill( elapsed / _duration );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		if ( !AcceptsFocus || HasClass( "disabled" ) ) return;
		Focus();
		Begin( "pointer" );
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		Release( "pointer" );
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		e.StopPropagation();
	}

	public override void OnButtonEvent( Sandbox.UI.ButtonEvent e )
	{
		var key = e.Button.ToLowerInvariant();
		if ( HasFocus && !_slide && (key == "space" || key == "enter" || key == "pad_enter") )
		{
			e.StopPropagation = true;
			if ( e.Pressed ) Begin( key );
			else Release( key );
			return;
		}
		if ( HasFocus && _slide && (key == "left" || key == "down" || key == "right" || key == "up" || key == "home" || key == "end") )
		{
			e.StopPropagation = true;
			if ( !e.Pressed || !Ready() || _phase == "sent" ) return;
			if ( key == "home" ) { Cancel(); return; }
			if ( _source != "" ) return;
			var step = (int)MathF.Round( _share * 10f ) + (key == "right" || key == "up" ? 1 : -1);
			if ( key == "end" || step >= 10 ) Send();
			else if ( step <= 0 ) Cancel();
			else
			{
				Phase( "sliding" );
				Slide( step / 10f );
			}
			return;
		}
		base.OnButtonEvent( e );
	}

	protected override void OnEscape( Sandbox.UI.PanelEvent e )
	{
		if ( _phase == "" || _phase == "sent" ) return;
		e.StopPropagation();
		SuperuserEscape.Take();
		Cancel();
	}

	protected override void OnVisibilityChanged()
	{
		base.OnVisibilityChanged();
		if ( !IsVisible ) Cancel();
	}

	public override void OnParentChanged()
	{
		base.OnParentChanged();
		Cancel();
	}
}
