/// <summary>A single viewer-private, disposable presentation. The common menu owns Escape, focus and cursor restoration.</summary>
public sealed class SBPreview : Sandbox.UI.Panel
{
	static readonly SBPreview[] ActiveViewer = new SBPreview[1];
	Scene _scene;
	SuperuserMenuRoot _root;
	SuperuserLayer _layer;
	string _permission, _module;
	SBPreviewRun _run;
	SBPreviewCanvas _canvas;
	SBPreviewInk _ink;
	Sandbox.UI.Panel _header, _notes, _bar, _tools;
	SBPreviewControl _card;
	Sandbox.UI.Panel _anchor;
	Sandbox.UI.Label _hint;
	SuperuserSlider _scrub;
	Sandbox.UI.Panel[] _zones = new Sandbox.UI.Panel[3];
	int[] _used = new int[3];
	List<Sandbox.UI.Label> _labels = new List<Sandbox.UI.Label>();
	List<SBPreviewDraw> _markers = new List<SBPreviewDraw>();
	List<SBPreviewTick> _ticks = new List<SBPreviewTick>();
	Dictionary<double, SBPreviewTick> _at = new Dictionary<double, SBPreviewTick>();
	string _action = "", _seek;
	double _value, _minimum, _span;
	float _last;
	bool _focusPending;

	static bool Allowed( SuperuserMenuData data, string id, string permission )
	{
		if ( !permission.StartsWith( id + "." ) || !data.Has( permission ) || !data.Has( SuperuserPermissions.AuditRead ) ) return false;
		foreach ( var module in data.Modules() ) if ( module.Id == id ) return module.Running;
		return false;
	}

	public static bool Open( Scene scene, SBProgram program, string permission, SBArchiveSnapshot data )
	{
		if ( scene != Game.ActiveScene || !scene.IsValid() || data is null || program is null || string.IsNullOrEmpty( permission ) ) return false;
		foreach ( var menu in scene.GetAllComponents<SuperuserMenu>() )
		{
			if ( !menu.IsValid() || !Allowed( menu.Data, program.Id, permission ) || !menu.OpenNow() || menu.Root.Shape is not null ) continue;
			Reset();
			var root = menu.Root;
			var layer = SuperuserLayer.Open( root, true );
			layer.ScrimCloses = false;
			layer.RememberFocus();
			var viewer = layer.AddChild( new SBPreview() );
			viewer._scene = scene;
			viewer._module = program.Id;
			viewer._permission = permission;
			viewer._root = root;
			viewer._layer = layer;
			viewer._run = new SBPreviewRun( program, data );
			System.Action closed = viewer.Stop;
			layer.Closed = closed;
			ActiveViewer[0] = viewer;
			try { viewer.BuildSurface(); }
			catch ( Exception error ) { viewer.Fail( error.Message ); return false; }
			return true;
		}
		return false;
	}

	public static void Reset()
	{
		var viewer = ActiveViewer[0];
		if ( viewer is null ) return;
		if ( viewer._layer.IsValid() && !viewer._layer.IsClosing ) viewer._layer.Close();
		else viewer.Stop();
	}

	public static bool Capture( SuperuserMenuRoot root )
	{
		var viewer = ActiveViewer[0];
		if ( viewer is null || viewer._root != root || !root.IsOpen || !viewer.IsValid() || viewer._layer.IsClosing ) return false;
		Input.AnalogLook = Angles.Zero;
		Input.AnalogMove = Vector3.Zero;
		Input.ReleaseActions();
		return true;
	}

	void BuildSurface()
	{
		StyleSheet.Load( "Code/UI/SBreen/SBPreview.scss" );
		AddClass( "sb-preview-surface" );
		AcceptsFocus = true;
		_canvas = AddChild<SBPreviewCanvas>( "preview-canvas" );
		_canvas.Initialize();
		_ink = AddChild<SBPreviewInk>( "preview-ink" );
		_header = AddChild<Sandbox.UI.Panel>( "preview-header hidden" );
		_card = _header.AddChild( new SBPreviewControl( this ) );
		_notes = _header.AddChild<Sandbox.UI.Panel>( "superuser-hud-card preview-notes" );
		_bar = AddChild<Sandbox.UI.Panel>( "superuser-hud-card preview-bar hidden" );
		_scrub = _bar.AddChild( new SuperuserSlider() );
		System.Action<float> seek = Seek;
		_scrub.Changed = seek;
		_tools = _bar.AddChild<Sandbox.UI.Panel>( "preview-tools" );
		_zones[0] = _tools.AddChild<Sandbox.UI.Panel>( "preview-zone left" );
		_zones[1] = _tools.AddChild<Sandbox.UI.Panel>( "preview-zone center" );
		_zones[2] = _tools.AddChild<Sandbox.UI.Panel>( "preview-zone right" );
		_hint = AddChild( new Sandbox.UI.Label( "", "preview-hint hidden" ) );
		_hint.Tokenize = false;
		_hint.IsRich = false;
		_last = RealTime.Now;
		_focusPending = true;
	}

	void Stop()
	{
		if ( ActiveViewer[0] == this ) ActiveViewer[0] = null;
		if ( _run is null ) return;
		_run.Close();
		_run = null;
		_markers.Clear();
		_at.Clear();
		_ticks.Clear();
		// Don't show even a fading frame of private data after a revocation.
		if ( IsValid && !IsDeleting )
		{
			DeleteChildren( true );
		}
	}

	public override void OnDeleted()
	{
		Stop();
		base.OnDeleted();
	}

	void Fail( string reason )
	{
		_layer.Close();
		SuperuserToasts.Show( _root, "Preview stopped: " + SBChatText.Clean( reason, 160 ), "error", "", null );
	}

	public void Action( string key, double value )
	{
		if ( string.IsNullOrEmpty( key ) || key == "open" || key.Length > 96 || _run is null ) return;
		_action = key;
		_value = value;
		if ( !_scrub.IsDragging ) FocusCanvas();
	}

	public void FocusCanvas()
	{
		if ( _run is not null ) _canvas.Focus();
	}

	void Seek( float share )
	{
		if ( _scrub.IsDragging ) Action( _seek, _minimum + _span * share );
	}

	public void Exit()
	{
		_layer.Close();
	}

	// The menu suppresses native tooltips. Place one literal, non-interactive label outside
	// the scroll clip, and follow the hovered control's metadata even if its action changes.
	public void HintFor( Sandbox.UI.Panel panel )
	{
		System.Action hover = () => { _anchor = panel; };
		panel.AddEventListener( "onmouseover", hover );
	}

	void Hint()
	{
		if ( _anchor is null ) return;
		if ( !_anchor.IsValid() || !_anchor.IsVisible || !_anchor.HasHovered || _scrub.IsDragging || string.IsNullOrEmpty( _anchor.Tooltip ) )
		{
			_anchor = null;
			_hint.AddClass( "hidden" );
			return;
		}
		_hint.RemoveClass( "hidden" );
		_hint.Text = _anchor.Tooltip;
		var frame = Box.Rect;
		var source = _anchor.Box.Rect;
		var half = MathF.Min( frame.Width, _hint.Box.Rect.Width ) * 0.5f;
		var x = Math.Clamp( source.Left + source.Width * 0.5f, frame.Left + half, frame.Right - half );
		var above = source.Top > frame.Top + frame.Height * 0.5f;
		_hint.SetClass( "above", above );
		_hint.Style.Left = Sandbox.UI.Length.Pixels( (x - frame.Left) * ScaleFromScreen );
		_hint.Style.Top = Sandbox.UI.Length.Pixels( ((above ? source.Top : source.Bottom) - frame.Top) * ScaleFromScreen );
	}

	protected override void OnEscape( Sandbox.UI.PanelEvent e )
	{
		e.StopPropagation();
		SuperuserEscape.Take();
		Exit();
	}

	// The UI receives physical presses even when the game has no keyboard focus.
	// Do not also poll Input.Keyboard or key-repeat events for the same press.
	public override void OnButtonEvent( Sandbox.UI.ButtonEvent e )
	{
		if ( _run is not null && e.Pressed && !e.HasAlt && !e.HasCtrl && _run.Press( e.Button.ToLowerInvariant() ) )
		{
			e.StopPropagation = true;
			return;
		}
		base.OnButtonEvent( e );
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		if ( _run is null || e.Button.ToLowerInvariant() != "tab" ) { base.OnButtonTyped( e ); return; }
		e.StopPropagation = true;
		var order = new List<Sandbox.UI.Panel> { _canvas };
		if ( _card.IsVisible && _card.AcceptsFocus ) order.Add( _card );
		foreach ( var zone in _zones )
			foreach ( var child in zone.Children )
				if ( child.IsVisible && child.AcceptsFocus ) order.Add( child );
		int index = 0;
		for ( int i = 1; i < order.Count; i++ ) if ( order[i].HasFocus ) index = i;
		order[(index + order.Count + (e.HasShift ? -1 : 1)) % order.Count].Focus();
	}

	public override void Tick()
	{
		base.Tick();
		if ( _run is null || _layer.IsClosing ) return;
		if ( ActiveViewer[0] != this || !_root.IsValid() || !_root.IsOpen || _scene != Game.ActiveScene || !_scene.IsValid() || !Allowed( _root.Data, _module, _permission ) )
		{
			_layer.Close();
			return;
		}
		try
		{
			if ( _focusPending && _canvas.IsVisible && _canvas.Box.Rect.Width > 0 )
			{
				_focusPending = false;
				if ( !HasFocus ) _canvas.Focus();
			}
			if ( _scrub.HasFocus && !_scrub.IsDragging ) _canvas.Focus();
			_canvas.Sample( _run );
			var now = RealTime.Now;
			if ( !_run.Frame( MathF.Max( 0f, now - _last ), _action, _value ) ) { _layer.Close(); return; }
			_last = now;
			_action = "";
			_value = 0;
			_canvas.Present( _run.Draws, _ink, _run.Data );
			Controls();
			Hint();
		}
		catch ( Exception error ) { Fail( error.Message ); }
	}

	void Controls()
	{
		int controls = 0, labels = 0, marks = 0, zone = 1;
		for ( int i = 0; i < _zones.Length; i++ ) _used[i] = 0;
		bool card = false, exit = false, changed = false;
		var hadTrack = _seek != "";
		_seek = "";
		foreach ( var draw in _run.Draws )
		{
			switch ( draw.Name )
			{
				case "preview.card":
					if ( !card ) _card.Bind( draw );
					card = true;
					break;
				case "preview.group":
					zone = draw.Text( 0 ) == "left" ? 0 : draw.Text( 0 ) == "right" ? 2 : 1;
					break;
				case "preview.label":
					if ( labels >= 16 ) break;
					if ( labels == _labels.Count ) _labels.Add( SBPreviewControl.Literal( _notes, "preview-label" ) );
					var label = _labels[labels++];
					label.RemoveClass( "hidden" );
					label.Text = draw.Label( 0 );
					label.Style.FontColor = SBPreviewInk.Ink( draw.Text( 1 ) );
					break;
				case "preview.scrub":
					var minimum = draw.Number( 2 );
					var span = draw.Number( 3 ) - minimum;
					if ( span <= 0 ) break;
					changed = changed || !hadTrack || minimum != _minimum || span != _span;
					_seek = draw.Text( 0 );
					_minimum = minimum;
					_span = span;
					var share = (float)Math.Clamp( (draw.Number( 1 ) - minimum) / span, 0, 1 );
					if ( !_scrub.IsDragging && _scrub.Value != share ) _scrub.Set( share, false );
					break;
				case "preview.mark":
					if ( marks == _markers.Count ) { _markers.Add( draw ); changed = true; }
					else if ( !draw.Same( _markers[marks] ) ) { _markers[marks] = draw; changed = true; }
					marks++;
					break;
				case "preview.button": case "preview.switch": case "preview.icon":
				case "preview.segments": case "preview.readout": case "preview.exit":
					if ( controls >= 24 || draw.Name == "preview.exit" && exit ) break;
					if ( draw.Name == "preview.exit" ) exit = true;
					var parent = _zones[zone];
					var index = _used[zone]++;
					var slot = index == parent.ChildrenCount ? parent.AddChild( new SBPreviewControl( this ) ) : parent.GetChild( index, false ) as SBPreviewControl;
					slot.RemoveClass( "hidden" );
					slot.Bind( draw );
					controls++;
					break;
			}
		}
		if ( marks < _markers.Count ) { _markers.RemoveRange( marks, _markers.Count - marks ); changed = true; }
		if ( changed && _seek != "" ) Markers();
		for ( int i = 0; i < _zones.Length; i++ )
		{
			var group = _zones[i];
			for ( int j = _used[i]; j < group.ChildrenCount; j++ ) group.GetChild( j, false ).AddClass( "hidden" );
			group.SetClass( "hidden", _used[i] == 0 );
		}
		for ( int i = labels; i < _labels.Count; i++ ) _labels[i].AddClass( "hidden" );
		if ( hadTrack && _seek == "" || !card && _card.HasFocus || controls == 0 && !_tools.HasClass( "hidden" ) ) _canvas.Focus();
		_card.SetClass( "hidden", !card );
		_notes.SetClass( "hidden", labels == 0 );
		_header.SetClass( "hidden", !card && labels == 0 );
		_bar.SetClass( "hidden", controls == 0 && _seek == "" );
		_scrub.SetClass( "hidden", _seek == "" );
		_tools.SetClass( "hidden", controls == 0 );
	}

	// Only a range or marker edit invalidates ticks. Time and the played fill never do.
	void Markers()
	{
		_at.Clear();
		int visible = 0, count = 0;
		foreach ( var draw in _markers )
		{
			var time = draw.Number( 0 );
			var share = (time - _minimum) / _span;
			if ( share < 0 || share > 1 ) continue;
			if ( !_at.ContainsKey( time ) )
			{
				if ( visible == _ticks.Count )
				{
					var mark = _scrub.Bar.Parent.AddChild( new SBPreviewTick() );
					HintFor( mark );
					_ticks.Add( mark );
				}
				var tick = _ticks[visible++];
				tick.Place( (float)share );
				_at[time] = tick;
			}
			if ( _at[time].Include( draw ) && ++count == 128 ) break;
		}
		for ( int i = 0; i < visible; i++ ) _ticks[i].Finish();
		for ( int i = visible; i < _ticks.Count; i++ ) _ticks[i].AddClass( "hidden" );
	}
}
