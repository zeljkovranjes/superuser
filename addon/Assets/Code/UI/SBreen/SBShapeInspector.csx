/// <summary>The same controls serve the docked inspector and the in-world quick panel.</summary>
public sealed class SBShapeInspector : Sandbox.UI.Panel
{
	SBShapeTools _tools;
	SBShapeRange _range;
	SuperuserTextField _name, _floor, _ceiling;
	SuperuserColourSwatch _swatch;
	Sandbox.UI.Label _dimensions;
	SuperuserSegmented _mode, _grid;
	SuperuserButton _finish;
	int _seen = -1;
	string _lastMin, _lastMax;

	public SBShapeInspector( SBShapeTools tools, bool compact )
	{
		_tools = tools;
		AddClass( "shape-inspector" );
		SetClass( "compact", compact );
		Heading( SuperuserLocale.Text( "Name" ) );
		_name = SuperuserSearchInput.Plain( this, SuperuserLocale.Text( "Name" ), "", 64 );
		_name.Text = tools.Name;
		var colors = AddChild<Sandbox.UI.Panel>( "ui-action-row" );
		colors.AddChild( new Sandbox.UI.Label( "Color", "shape-caption" ) );
		_swatch = colors.AddChild( new SuperuserColourSwatch() );
		_swatch.Show( SuperuserColours.Hex( tools.Draft.Tint ) );
		System.Action<string> choose = hex =>
		{
			_swatch.Show( hex );
			tools.Draft.Tint = Color.Parse( hex ) ?? tools.Draft.Tint;
			tools.Changed();
		};
		System.Action picker = () => { SuperuserColourPanel.OpenBelow( _swatch, _swatch.Hex, choose, choose ); };
		_swatch.Clicked = picker;
		_swatch.EditHex( choose, choose );
		if ( compact )
		{
			Heading( "Footprint" );
			_mode = Modes( this, tools, true );
			Heading( "Grid snap" );
			_grid = Snaps( this, tools );
		}
		Heading( "Elevation" );
		var row = AddChild<Sandbox.UI.Panel>( "ui-action-row elevations" );
		_range = row.AddChild( new SBShapeRange( tools ) );
		var values = row.AddChild<Sandbox.UI.Panel>( "shape-values" );
		_ceiling = Field( values, "Z-Max" );
		_floor = Field( values, "Z-Min" );
		System.Action floor = () => { tools.Preset( false ); };
		System.Action sky = () => { tools.Preset( true ); };
		AddChild( new SuperuserButton( "Snap to Floor", "secondary", floor ) );
		AddChild( new SuperuserButton( "Full Sky Height", "secondary", sky ) );
		Heading( "Width × Length × Height" );
		_dimensions = AddChild( new Sandbox.UI.Label( "", "shape-dimensions" ) );
		System.Action finish = tools.Close;
		_finish = AddChild( new SuperuserButton( "Close polygon", "secondary", finish ) );
		Refresh();
	}

	void Heading( string label )
	{
		SuperuserSectionHeader.Add( this, label );
	}

	SuperuserTextField Field( Sandbox.UI.Panel parent, string label )
	{
		var row = parent.AddChild<Sandbox.UI.Panel>( "ui-action-row" );
		row.AddChild( new Sandbox.UI.Label( label, "shape-caption" ) );
		var field = SuperuserSearchInput.Plain( row, label, "World units", 12 );
		System.Func<string, bool> keys = key =>
		{
			if ( key != "enter" && key != "pad_enter" && key != "escape" ) return false;
			if ( key == "escape" )
			{
				SuperuserEscape.Take();
				field.Text = field == _floor ? _lastMin : _lastMax;
			}
			field.Blur();
			return true;
		};
		field.Keys = keys;
		System.Action commit = () => { Commit(); };
		field.AddEventListener( "onblur", commit );
		return field;
	}

	public bool Commit()
	{
		ReadName();
		if ( _lastMin == _floor.Text && _lastMax == _ceiling.Text ) return true;
		var a = _floor.Text.Trim();
		var b = _ceiling.Text.Trim();
		if ( !SuperuserArgumentParser.IsNumber( a ) || !SuperuserArgumentParser.IsNumber( b ) )
		{
			_tools.Warn( "Enter two numbers for the elevation." );
			return false;
		}
		if ( !_tools.SetLevels( (float)SuperuserArgumentParser.ReadNumber( a ), (float)SuperuserArgumentParser.ReadNumber( b ) ) ) return false;
		_lastMin = _floor.Text;
		_lastMax = _ceiling.Text;
		return true;
	}

	void ReadName()
	{
		if ( _name.Text == _tools.Name ) return;
		_tools.Name = _name.Text;
		_tools.Changed();
	}

	public void Refresh()
	{
		var d = _tools.Draft;
		_seen = _tools.Revision;
		if ( !_name.HasFocus && _name.Text != _tools.Name ) _name.Text = _tools.Name;
		_swatch.Show( SuperuserColours.Hex( d.Tint ) );
		if ( _mode is not null )
		{
			_mode.Set( d.Tool, false );
			_grid.Set( _tools.Grid.ToString(), false );
		}
		if ( _lastMin is null || _floor.Text == _lastMin ) { _lastMin = SBShapeDraft.Number( d.Floor ); _floor.Text = _lastMin; }
		if ( _lastMax is null || _ceiling.Text == _lastMax ) { _lastMax = SBShapeDraft.Number( d.Ceiling ); _ceiling.Text = _lastMax; }
		_range.UpdateLevels();
		var size = d.High - d.Low;
		_dimensions.Text = size.x.ToString( "0.#" ) + " × " + size.y.ToString( "0.#" ) + " × " + size.z.ToString( "0.#" ) + " u";
		_finish.SetClass( "hidden", !d.CanClose );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !IsVisible ) return;
		if ( _seen != _tools.Revision ) Refresh();
		ReadName();
	}

	public static SuperuserSegmented Modes( Sandbox.UI.Panel parent, SBShapeTools tools, bool compact )
	{
		var mode = parent.AddChild( new SuperuserSegmented() );
		mode.Add( "move", compact ? "Move" : "Select / Move", "", "Drag corners, edges or the footprint" );
		mode.Add( "box", compact ? "Box" : "Draw Box", "", "Pick two opposite corners" );
		mode.Add( "prism", compact ? "Polygon" : "Draw Polygon", "", "Click the first point or double-click to close" );
		mode.Set( tools.Draft.Tool, false );
		System.Action<string> changed = tools.Tool;
		mode.Changed = changed;
		return mode;
	}

	public static SuperuserSegmented Snaps( Sandbox.UI.Panel parent, SBShapeTools tools )
	{
		var grid = parent.AddChild( new SuperuserSegmented() );
		grid.Add( "0", SuperuserLocale.Text( "Off" ), "", "No snap" );
		grid.Add( "16", "16u", "", "Snap to 16 units" );
		grid.Add( "32", "32u", "", "Snap to 32 units" );
		grid.Add( "64", "64u", "", "Snap to 64 units" );
		grid.Set( tools.Grid.ToString(), false );
		System.Action<string> changed = value => { tools.SetGrid( (int)SuperuserArgumentParser.ReadInteger( value ) ); };
		grid.Changed = changed;
		return grid;
	}
}
