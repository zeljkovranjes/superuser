/// <summary>
/// The area builder's help, local to the editing player: current step, depth and height, enter message,
/// key bindings and one numbered pin on each corner. Keeps
/// Sandbox's HUD scale. Styled in code, because editor-hosted clients don't receive loose stylesheets.
/// </summary>
public sealed class SuperuserAreasHud : Sandbox.UI.Panel
{
	// Parse once per edit, never per point. The prop-zone builder's rules, under area- names.
	const string Sheet = ".area-card { position: absolute; width: 348px; top: 9vh; left: 2vw; padding: 16px; gap: 12px; flex-direction: column; background-color: #121316; color: #ececee; font-family: Gothic A1; font-size: 16px; font-weight: 600; border-radius: 14px; }"
		+ ".area-row { align-items: center; gap: 8px; }"
		+ ".area-icon { font-family: Superuser Icons; font-size: 17px; font-weight: 400; }"
		+ ".area-kind { font-size: 15px; flex-grow: 1; }"
		+ ".area-private { align-items: center; gap: 5px; font-size: 14px; color: #bfc1c8; }"
		+ ".area-title { font-size: 23px; font-weight: 700; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }"
		+ ".area-stats { background-color: #22242a; padding: 12px; border-radius: 8px; justify-content: space-between; }"
		+ ".area-stat { flex-direction: column; gap: 3px; }"
		+ ".area-label { color: #b1b4bd; font-size: 14px; }"
		+ ".area-value { font-family: Roboto Mono; font-size: 16px; }"
		+ ".area-chip { width: 13px; height: 13px; border: 1px solid rgba(255,255,255,0.28); }"
		+ ".area-controls { flex-direction: column; gap: 7px; }"
		+ ".area-action { flex-basis: 0; flex-grow: 1; align-items: center; gap: 8px; }"
		+ ".area-key { font-family: Roboto Mono; font-size: 14px; min-width: 42px; max-width: 70px; text-align: center; padding: 4px 8px; background-color: #303239; border-radius: 5px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }"
		+ ".area-hint { color: #c7cad2; font-size: 15px; }"
		+ ".area-aim { position: absolute; top: 50%; left: 50%; margin: -5px; width: 10px; height: 10px; border: 2px solid #121316; border-radius: 50%; background-color: white; }"
		+ ".area-pin { position: absolute; width: 24px; height: 24px; border-radius: 50%; background-color: #121316; border: 2px solid white; align-items: center; justify-content: center; }"
		+ ".area-pin.hover { transform: scale( 1.35 ); border-width: 3px; }"
		+ ".area-number { font-family: Roboto Mono; font-size: 14px; font-weight: 700; color: white; }";

	Sandbox.UI.Label _title;
	Sandbox.UI.Label _points;
	Sandbox.UI.Label _height;
	Sandbox.UI.Label _depth;
	int _shownHeight;
	bool _top;
	Sandbox.UI.Label _message;
	Sandbox.UI.Label _kind;
	Sandbox.UI.Label _hint;
	Sandbox.UI.Label _first;
	Sandbox.UI.Panel _aim;
	bool _valid;
	Sandbox.UI.Panel _chip;
	Sandbox.UI.Label _place;
	Sandbox.UI.Label _save;
	Sandbox.UI.Label _undo;
	Sandbox.UI.Panel _markers;
	List<Sandbox.UI.Panel> _pins = new List<Sandbox.UI.Panel>();
	string _instruction;
	bool _closing;
	// Point 1's pin while the crosshair is on it (a click there finishes the shape), and its own colours otherwise
	bool _hovering;
	Color _pinColour = Color.White;
	Color _pinText = Color.Black;
	// When the builder last drove it (every frame while a shape is drawn). Left alone longer than OrphanSeconds, its
	// builder is gone (the scripts reloaded mid-draft, 2026-12-17: the help stayed on screen for good), so it goes too
	const float OrphanSeconds = 1.5f;
	float _drivenAt = -1f;

	public override void Tick()
	{
		base.Tick();
		if ( _drivenAt < 0f ) _drivenAt = RealTime.Now;
		if ( RealTime.Now - _drivenAt > OrphanSeconds ) Delete( true );
	}

	public SuperuserAreasHud()
	{
		Style.Position = Sandbox.UI.PositionMode.Absolute;
		Style.Width = Sandbox.UI.Length.Percent( 100f );
		Style.Height = Sandbox.UI.Length.Percent( 100f );
		Style.PointerEvents = Sandbox.UI.PointerEvents.None;
		StyleSheet.Parse( Sheet, false );
		_aim = AddChild<Sandbox.UI.Panel>( "area-aim" );
		_markers = AddChild<Sandbox.UI.Panel>();
		var card = AddChild<Sandbox.UI.Panel>( "area-card" );
		var header = card.AddChild<Sandbox.UI.Panel>( "area-row" );
		header.AddChild( new Sandbox.UI.Label( SuperuserIcons.Glyph( "frame" ), "area-icon" ) );
		_kind = header.AddChild( new Sandbox.UI.Label( "", "area-kind" ) );
		_kind.Style.FontColor = SuperuserUiSystem.Current().Aurora.Accent;
		var privacy = header.AddChild<Sandbox.UI.Panel>( "area-private" );
		privacy.AddChild( new Sandbox.UI.Label( SuperuserIcons.Glyph( "eye-off" ), "area-icon" ) );
		privacy.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Only you" ) ) );
		_title = card.AddChild( new Sandbox.UI.Label( "", "area-title" ) );
		var stats = card.AddChild<Sandbox.UI.Panel>( "area-stats" );
		_points = Metric( stats, "Points" );
		_height = Metric( stats, "Height" );
		_depth = Metric( stats, "Depth" );
		Metric( stats, "Color" );
		_message = card.AddChild( new Sandbox.UI.Label( "", "area-hint" ) );
		var controls = card.AddChild<Sandbox.UI.Panel>( "area-controls" );
		var row = controls.AddChild<Sandbox.UI.Panel>( "area-row" );
		_place = Binding( row, "attack1", "Add point" );
		_undo = Binding( row, "attack2", "Undo" );
		row = controls.AddChild<Sandbox.UI.Panel>( "area-row" );
		Binding( row, "use", "Color" );
		_save = Binding( row, "reload", "Save" );
		_hint = card.AddChild( new Sandbox.UI.Label( "", "area-hint" ) );
	}

	Sandbox.UI.Label Metric( Sandbox.UI.Panel parent, string title )
	{
		var cell = parent.AddChild<Sandbox.UI.Panel>( "area-stat" );
		cell.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( title ), "area-label" ) );
		var row = cell.AddChild<Sandbox.UI.Panel>( "area-row" );
		if ( title == "Color" ) _chip = row.AddChild<Sandbox.UI.Panel>( "area-chip" );
		return row.AddChild( new Sandbox.UI.Label( "", "area-value" ) );
	}

	static Sandbox.UI.Label Binding( Sandbox.UI.Panel parent, string action, string caption )
	{
		var key = Input.GetButtonOrigin( action, false );
		if ( key == "MOUSE1" ) key = "LMB";
		if ( key == "MOUSE2" ) key = "RMB";
		var row = parent.AddChild<Sandbox.UI.Panel>( "area-action" );
		row.AddChild( new Sandbox.UI.Label( key, "area-key" ) );
		return row.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( caption ) ) );
	}

	/// <summary>The draft changed: its numbers, colour, message and a pin per corner.</summary>
	public void Present( SuperuserAreaVolume draft, Color colour, bool top )
	{
		var count = draft.Count;
		_title.Text = draft.Name;
		_points.Text = count + " / " + SuperuserAreaVolume.MaxPoints;
		_top = top;
		_shownHeight = -1;
		_depth.Text = draft.Depth + " u";
		_chip.Style.BackgroundColor = colour;
		var propFree = SuperuserAreasImport.IsPropFree( draft );
		_kind.Text = SuperuserLocale.Text( top ? "2. Set height" : propFree ? "1. Draw prop zone" : "1. Draw outline" );
		_place.Text = SuperuserLocale.Text( top ? "Set & save" : "Add point" );
		_undo.Text = SuperuserLocale.Text( top ? "Back to floor" : "Undo" );
		_save.Text = SuperuserLocale.Text( top ? "Keep height" : "Save" );
		_message.Text = draft.Message == "" ? "No message yet: /area message " + draft.Name + " <text>" : "Message: " + draft.Message;
		_message.Style.Display = propFree && draft.Message == "" ? Sandbox.UI.DisplayMode.None : Sandbox.UI.DisplayMode.Flex;
		_undo.Style.Opacity = count == 0 ? 0.4f : 1f;
		_valid = draft.Problem() is null;
		_save.Style.Opacity = _valid ? 1f : 0.4f;
		_instruction = SuperuserLocale.Text( top ? "Aim at the top and click to save" : count < 3 ? "Place at least 3 points" : _valid ? "Click point 1 to set height" : "Fix the outline or undo" );
		_closing = false;
		_hint.Text = _instruction + "   /   " + SuperuserLocale.Text( "Esc to cancel" );
		Pins( count, draft.Colour, colour );
	}

	void Pins( int count, string hex, Color colour )
	{
		for ( int i = 0; i < count; i++ )
		{
			if ( i == _pins.Count )
			{
				var pin = _markers.AddChild<Sandbox.UI.Panel>( "area-pin" );
				var label = pin.AddChild( new Sandbox.UI.Label( (i + 1).ToString(), "area-number" ) );
				if ( i == 0 ) _first = label;
				_pins.Add( pin );
			}
			_pins[i].Style.Set( "border-color", i == 0 ? "white" : hex );
			if ( i == 0 )
			{
				_pinColour = colour;
				_pinText = colour.r * 0.299f + colour.g * 0.587f + colour.b * 0.114f > 0.55f ? Color.Black : Color.White;
			}
		}
		for ( int i = count; i < _pins.Count; i++ ) _pins[i].Style.Display = Sandbox.UI.DisplayMode.None;
		Hover();
	}

	// Point 1 turns white and grows while the crosshair is on it, so it is plain that a click finishes the shape
	void Hover()
	{
		if ( _pins.Count == 0 || _first is null ) return;
		var pin = _pins[0];
		pin.SetClass( "hover", _hovering );
		pin.Style.BackgroundColor = _hovering ? Color.White : _pinColour;
		pin.Style.Set( "border-color", _hovering ? "#121316" : "white" );
		_first.Style.FontColor = _hovering ? Color.Black : _pinText;
	}

	/// <summary>Each frame while editing: the live height, aim dot, closing hint and pins over the corners.</summary>
	public void Aim( CameraComponent camera, List<Vector3> points, bool close, bool hit, int height )
	{
		_drivenAt = RealTime.Now;
		if ( _shownHeight != height )
		{
			_shownHeight = height;
			_height.Text = height + " u";
		}
		_aim.Style.Display = hit && !close && (_top || points.Count < SuperuserAreaVolume.MaxPoints) ? Sandbox.UI.DisplayMode.Flex : Sandbox.UI.DisplayMode.None;
		if ( _hovering != close )
		{
			_hovering = close;
			Hover();
		}

		close = close && _valid;
		if ( _closing != close )
		{
			_closing = close;
			_hint.Text = (close ? SuperuserLocale.Text( "Click to set height" ) : _instruction) + "   /   " + SuperuserLocale.Text( "Esc to cancel" );
		}
		var forward = camera.WorldRotation.Forward;
		var origin = camera.WorldPosition;
		var scale = ScaleFromScreen;
		for ( int i = 0; i < points.Count && i < _pins.Count; i++ )
		{
			var ahead = Vector3.Dot( forward, points[i] - origin ) > 0f;
			var pin = _pins[i];
			pin.Style.Display = ahead ? Sandbox.UI.DisplayMode.Flex : Sandbox.UI.DisplayMode.None;
			if ( !ahead ) continue;
			var pos = camera.PointToScreenPixels( points[i] ) * scale;
			pin.Style.Left = Sandbox.UI.Length.Pixels( pos.x - 12f );
			pin.Style.Top = Sandbox.UI.Length.Pixels( pos.y - 12f );
		}
	}
}
