/// <summary>The selected plan handle and the two ends of the orbit extrusion edit the same sketch.</summary>
public sealed class SuperuserAreaInspector : Sandbox.UI.Panel
{
	SuperuserAreaDesk _desk;
	Sandbox.UI.Label _count;
	SuperuserButton _seal;
	Sandbox.UI.Panel _points;
	Sandbox.UI.Label _point;
	SuperuserTextField _x;
	SuperuserTextField _y;
	SuperuserTextField _z;
	SuperuserButton _insert;
	SuperuserSlider _height;
	SuperuserSlider _depth;
	Sandbox.UI.Label _ceiling;
	Sandbox.UI.Label _floor;
	bool _drag;

	public SuperuserAreaInspector( SuperuserAreaDesk desk )
	{
		_desk = desk;
		AddClass( "desk-inspector" );
		var scroll = AddChild( new SuperuserAreasScroll() );
		scroll.AddClass( "desk-inspector-scroll" );
		var outline = scroll.AddChild<Sandbox.UI.Panel>( "desk-line" );
		_count = Label( outline, "", "desk-heading" );
		System.Action seal = desk.Seal;
		_seal = outline.AddChild( new SuperuserButton( "", "secondary", seal ) );
		Label( scroll, "Height above highest point", "desk-field-title" );
		System.Action<float> height = value => { Resize( (int)MathF.Round( value ), _desk.Current.Shape.Depth ); };
		_height = Slider( scroll, 16, 256, height );
		_ceiling = Label( scroll, "", "desk-measure" );
		Label( scroll, "Depth below lowest point", "desk-field-title" );
		System.Action<float> depth = value => { Resize( _desk.Current.Shape.Height, (int)MathF.Round( value ) ); };
		_depth = Slider( scroll, 0, 8, depth );
		_floor = Label( scroll, "", "desk-measure" );
		Label( scroll, "Drag a slider or click its number to type an exact value.", "desk-help" );
		_points = scroll.AddChild<Sandbox.UI.Panel>( "desk-points" );
		var point = _points.AddChild<Sandbox.UI.Panel>( "desk-line" );
		_point = Label( point, "", "desk-heading" );
		System.Action prev = () => { Step( -1 ); };
		System.Action next = () => { Step( 1 ); };
		point.AddChild( new SuperuserIconButton( "chevron-left", SuperuserLocale.Text( "Previous point" ), "", prev ) );
		point.AddChild( new SuperuserIconButton( "chevron-right", SuperuserLocale.Text( "Next point" ), "", next ) );
		var coords = _points.AddChild<Sandbox.UI.Panel>( "desk-line" );
		_x = Axis( coords, "X" );
		_y = Axis( coords, "Y" );
		_z = Axis( coords, "Z" );
		scroll.Fields.Add( _x );
		scroll.Fields.Add( _y );
		scroll.Fields.Add( _z );
		var actions = _points.AddChild<Sandbox.UI.Panel>( "desk-line" );
		System.Action insert = desk.Insert;
		_insert = actions.AddChild( new SuperuserButton( "", "secondary", insert ) );
		System.Action remove = desk.RemovePoint;
		actions.AddChild( new SuperuserButton( SuperuserLocale.Text( "Remove" ), "destructive", remove ) );
		Label( scroll, "The server checks each new or redrawn point within 16,640 units of your player.", "desk-help" );
	}

	static Sandbox.UI.Label Label( Sandbox.UI.Panel parent, string title, string style )
	{
		var label = parent.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( title ) ) );
		label.AddClass( style );
		return label;
	}

	static SuperuserSlider Slider( Sandbox.UI.Panel parent, int min, int normal, System.Action<float> changed )
	{
		var slider = parent.AddChild( new SuperuserSlider() );
		slider.Min = min;
		slider.Max = SuperuserAreaVolume.MaxHeight;
		slider.Step = 1f;
		slider.Default = normal;
		slider.Decimals = 0;
		slider.Set( normal, false );
		slider.Changed = changed;
		return slider;
	}

	SuperuserTextField Axis( Sandbox.UI.Panel row, string name )
	{
		var axis = row.AddChild<Sandbox.UI.Panel>( "desk-axis" );
		Label( axis, name, "desk-measure" );
		var field = axis.AddChild( new SuperuserTextField() );
		field.AddClass( "superuser-field" );
		field.MaxLength = 12;
		System.Action commit = () => { Commit( field, name ); };
		field.AddEventListener( "onsubmit", commit );
		field.AddEventListener( "onblur", commit );
		return field;
	}

	void Commit( SuperuserTextField field, string axis )
	{
		var current = _desk.Current;
		if ( current is null || current.Selected < 0 || !_desk.CanEdit() ) return;
		var at = SuperuserAreaTransfer.Point( current.Shape, current.Selected );
		var before = axis == "X" ? at.x : axis == "Y" ? at.y : at.z;
		var text = (field.Text ?? "").Trim();
		if ( text == before.ToString() ) return;
		text = text.Replace( ",", "." );
		if ( !SuperuserArgumentParser.IsNumber( text ) )
		{
			field.Text = before.ToString();
			_desk.Warn( SuperuserLocale.Text( "Enter a numeric coordinate. The previous value was restored." ) );
			return;
		}
		var value = MathF.Round( (float)SuperuserArgumentParser.ReadNumber( text ) );
		field.Text = value.ToString();
		if ( axis == "X" ) at.x = value;
		else if ( axis == "Y" ) at.y = value;
		else at.z = value;
		_desk.MovePoint( current.Selected, at );
	}

	void Step( int direction )
	{
		var current = _desk.Current;
		if ( !_desk.CanEdit() || current.Shape.Count == 0 ) return;
		var n = current.Shape.Count;
		_desk.SelectPoint( (current.Selected + direction + n) % n );
	}

	void Resize( int height, int depth )
	{
		if ( !_desk.CanEdit() ) return;
		var previous = _desk.Current;
		var dragging = _height.IsDragging || _depth.IsDragging;
		_desk.Resize( height, depth, dragging && _drag );
		if ( _desk.Current != previous ) _drag = dragging;
	}

	public override void Tick()
	{
		base.Tick();
		if ( _drag && !_height.IsDragging && !_depth.IsDragging ) _drag = false;
	}

	public void Show( SuperuserAreaSketch current, bool insert )
	{
		var shape = current.Shape;
		var n = shape.Count;
		_count.Text = n + " / " + SuperuserAreaVolume.MaxPoints + " " + SuperuserLocale.Text( "points" );
		_seal.Text = SuperuserLocale.Text( current.Closed ? "Reopen" : "Close outline" );
		_seal.SetEnabled( n >= 3, SuperuserLocale.Text( "Place at least three points." ) );
		Limits( shape );
		_points.SetClass( "hidden", current.Selected < 0 );
		if ( current.Selected < 0 ) return;
		_point.Text = SuperuserLocale.Text( "Point" ) + " " + (current.Selected + 1);
		var at = SuperuserAreaTransfer.Point( shape, current.Selected );
		_x.Text = at.x.ToString();
		_y.Text = at.y.ToString();
		_z.Text = at.z.ToString();
		_insert.Text = SuperuserLocale.Text( insert ? "Cancel insert" : "Insert after" );
		_insert.SetEnabled( n < SuperuserAreaVolume.MaxPoints, SuperuserLocale.Text( "At most 64 points per area." ) );
	}

	public void Limits( SuperuserAreaVolume shape )
	{
		// Older boxes may have different limits to the builder. Don't silently clamp the preview.
		_height.Min = Math.Min( 16, shape.Height );
		_height.Max = Math.Max( SuperuserAreaVolume.MaxHeight, shape.Height );
		_depth.Max = Math.Max( SuperuserAreaVolume.MaxHeight, shape.Depth );
		_height.Set( shape.Height, false );
		_depth.Set( shape.Depth, false );
		_ceiling.Text = SuperuserLocale.Text( "Ceiling" ) + "   " + (shape.Count > 0 ? shape.Ceiling.ToString() : "—");
		_floor.Text = SuperuserLocale.Text( "Floor" ) + "   " + (shape.Count > 0 ? shape.Floor.ToString() : "—");
	}
}
