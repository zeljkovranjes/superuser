/// <summary>One swipeable notification per UI layer. The command bar only takes pointer input while open.</summary>
public sealed class SuperuserToasts : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _fuse;
	float _duration, _remaining, _last;
	float _origin, _distance, _sample, _speed, _moved;
	bool _held, _leaving;
	float _exit;

	public static void Show( Sandbox.UI.Panel anyPanel, string text, string kind, string actionLabel, System.Action action )
	{
		ShowReplacing( anyPanel, "", text, kind, actionLabel, action );
	}

	public static void ShowReplacing( Sandbox.UI.Panel anyPanel, string slot, string text, string kind, string actionLabel, System.Action action )
	{
		if ( anyPanel is null || !anyPanel.IsValid() ) return;
		var root = SuperuserLayer.Host( anyPanel );
		if ( root is null || !root.IsValid() ) return;
		foreach ( var child in root.Children )
		{
			if ( child is not SuperuserToasts prior ) continue;
			prior.Delete( true );
			break;
		}
		var toast = root.AddChild( new SuperuserToasts() );
		toast.Build( text ?? "", kind ?? "info", actionLabel ?? "", action );
	}

	void Build( string text, string kind, string actionLabel, System.Action action )
	{
		AddClass( "superuser-toast" );
		AddClass( kind );
		var warning = kind == "warn" || kind == "error";
		SuperuserIcons.Add( this, kind == "ok" ? "check" : warning ? "warning" : "superuser-mark" ).AddClass( "toast-icon" );
		var message = AddChild( new Sandbox.UI.Label( text, "toast-text" ) );
		message.Tokenize = false;
		message.IsRich = false;
		if ( action is not null && actionLabel != "" && actionLabel != "Undo" && actionLabel != SuperuserLocale.Text( "Undo" ) )
		{
			System.Action run = () =>
			{
				if ( _leaving ) return;
				Leave();
				action();
			};
			AddChild( new SuperuserButton( actionLabel, "ghost toast-action", run ) );
		}
		if ( warning )
		{
			System.Action close = Leave;
			AddChild( new SuperuserIconButton( "close", SuperuserLocale.Text( "Close" ), "", close ) ).AddClass( "toast-close" );
		}
		_fuse = AddChild<Sandbox.UI.Panel>( "toast-time" );
		_remaining = _duration = warning ? 6f : 4f;
		_last = RealTime.Now;
	}

	void Leave()
	{
		if ( _leaving ) return;
		_held = false;
		_leaving = true;
		_exit = RealTime.Now + (SuperuserMotion.Calm( this ) ? 0.08f : 0.24f);
		AddClass( "leaving" );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( _leaving || e.MouseButton != MouseButtons.Left || e.Target != this ) return;
		e.StopPropagation();
		_held = true;
		_origin = FindRootPanel().MousePosition.y;
		_speed = 0f;
		_moved = _sample = RealTime.Now;
		RemoveClass( "returning" );
	}

	void MoveTo( float dy, float now )
	{
		if ( dy == _distance ) return;
		if ( now > _sample ) _speed = (dy - _distance) / (now - _sample);
		_sample = _moved = now;
		_distance = dy;
		Style.MarginBottom = Sandbox.UI.Length.Pixels( -dy );
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( !_held || e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		Drag();
		Release();
	}

	void Drag()
	{
		var dy = (FindRootPanel().MousePosition.y - _origin) * ScaleFromScreen;
		MoveTo( dy < 0f ? MathF.Max( -10f, dy * 0.15f ) : dy, RealTime.Now );
	}

	void Release()
	{
		_held = false;
		if ( _distance >= 40f || _distance > 6f && RealTime.Now - _moved < 0.09f && _speed > 450f ) { Leave(); return; }
		AddClass( "returning" );
		MoveTo( 0f, RealTime.Now );
	}

	public override void Tick()
	{
		base.Tick();
		var now = RealTime.Now;
		if ( _leaving ) { if ( now >= _exit ) Delete( true ); return; }
		var dt = now - _last;
		_last = now;
		if ( _held ) { Drag(); return; }
		if ( HasHovered || HasFocus ) return;
		_remaining -= dt;
		if ( _remaining <= 0f ) { Leave(); return; }
		_fuse.Style.Width = Sandbox.UI.Length.Percent( 100f * _remaining / _duration );
	}
}
