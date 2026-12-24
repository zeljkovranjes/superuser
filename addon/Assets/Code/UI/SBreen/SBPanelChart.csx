/// <summary>One bounded set of marks per chart. Sample the recipient's synced fields, never a host data store.</summary>
public sealed class SBPanelChart : Sandbox.UI.Panel
{
	const int Sectors = 72;
	SBPage _page;
	SBViewWire _node;
	string _kind;
	string[] _points;
	string[] _labels;
	string[] _fields;
	string[] _scopes;
	string[] _readings;
	double[] _numbers;
	float _next;
	float _width;
	double _total;
	double _low;
	double _high;
	bool _ready;
	bool _live;
	Sandbox.UI.Panel _plot;
	Sandbox.UI.Panel _body;
	Sandbox.UI.Panel _axis;
	SuperuserStatusMark _empty;
	Sandbox.UI.Label _summary;
	List<Sandbox.UI.Panel> _marks = new List<Sandbox.UI.Panel>();
	List<Sandbox.UI.Panel> _lines = new List<Sandbox.UI.Panel>();
	List<Sandbox.UI.Label> _legend;
	string[] _palette;
	string[] _inks;

	public void Build( SBPage page, SBViewWire node, bool preview )
	{
		AddClass( "sb-stack sb-chart" );
		_page = page;
		_node = node;
		_kind = node.Spec.Args["kind"];
		_points = node.Spec.Args["values"].Split( ',' );
		if ( node.Spec.Args.ContainsKey( "labels" ) ) _labels = node.Spec.Args["labels"].Split( ',' );
		_numbers = new double[_points.Length];
		_readings = new string[_points.Length];
		for ( int i = 0; i < _points.Length; i++ )
		{
			if ( SBPanelRules.Numeric( _points[i] ) ) continue;
			_fields ??= new string[_points.Length];
			_scopes ??= new string[_points.Length];
			var path = _points[i].Split( '.' );
			_scopes[i] = path[0];
			_fields[i] = path[1];
		}
		_live = !preview && _fields is not null;
		var head = SuperuserSectionHeader.Add( this, node.Label );
		_summary = SuperuserText.Clip( head.AddChild( new Sandbox.UI.Label( "", "sb-field-label" ) ) );
		_empty = SuperuserEmptyState.Add( this, SuperuserLocale.Text( "No data" ) );
		_body = AddChild<Sandbox.UI.Panel>( "sb-stack" );
		if ( _kind == "donut" ) Ring();
		else Cartesian();
		Sample();
	}

	string PointLabel( int i ) => _labels is null ? (i + 1).ToString() : _labels[i];

	void Cartesian()
	{
		var tone = SBPanelControls.Tone( _node );
		_plot = _body.AddChild<Sandbox.UI.Panel>( "sb-plot" );
		_axis = _plot.AddChild<Sandbox.UI.Panel>( "sb-baseline" );
		var line = _kind == "line";
		for ( int i = 0; i < _points.Length; i++ )
		{
			if ( line && i > 0 ) _lines.Add( _plot.AddChild<Sandbox.UI.Panel>( "sb-line " + tone ) );
			var mark = _plot.AddChild<Sandbox.UI.Panel>( (line ? "sb-point " : "sb-bar ") + tone );
			mark.TooltipClass = "superuser-tooltip";
			_marks.Add( mark );
		}
		var axis = _body.AddChild<Sandbox.UI.Panel>( "sb-axis" );
		SuperuserText.Clip( axis.AddChild( new Sandbox.UI.Label( PointLabel( 0 ) ) ) );
		if ( _points.Length > 1 ) SuperuserText.Clip( axis.AddChild( new Sandbox.UI.Label( PointLabel( _points.Length - 1 ) ) ) );
	}

	void Ring()
	{
		_palette = new[] { "sb-ink-accent", "sb-ink-ok", "sb-ink-warn", "sb-ink-info", "sb-ink-error", "sb-ink-muted" };
		var tone = SBPanelControls.Tone( _node );
		for ( int i = 1; i < _palette.Length; i++ )
			if ( _palette[i] == tone ) { _palette[i] = _palette[0]; _palette[0] = tone; break; }
		var row = _body.AddChild<Sandbox.UI.Panel>( "sb-row" );
		var ring = row.AddChild<Sandbox.UI.Panel>( "sb-ring" );
		_inks = new string[Sectors];
		for ( int i = 0; i < Sectors; i++ )
		{
			var angle = i * 5;
			var radians = angle * MathF.PI / 180f;
			var stroke = ring.AddChild<Sandbox.UI.Panel>( "sb-sector" );
			stroke.Style.Left = Sandbox.UI.Length.Pixels( 49.5f + 43f * MathF.Sin( radians ) );
			stroke.Style.Top = Sandbox.UI.Length.Pixels( 43f - 43f * MathF.Cos( radians ) );
			stroke.Style.Set( "transform", "rotate(" + angle + "deg)" );
			_marks.Add( stroke );
		}
		var legend = row.AddChild<Sandbox.UI.Panel>( "sb-stack sb-legend" );
		_legend = new List<Sandbox.UI.Label>();
		for ( int i = 0; i < _points.Length; i++ )
		{
			var key = legend.AddChild<Sandbox.UI.Panel>( "sb-row" );
			key.AddChild<Sandbox.UI.Panel>( "sb-key " + _palette[i] );
			_legend.Add( SuperuserText.Clip( key.AddChild( new Sandbox.UI.Label( "", "sb-field-label" ) ) ) );
		}
	}

	void Sample()
	{
		_next = RealTime.Now + 0.25f;
		var changed = false;
		for ( int i = 0; i < _points.Length; i++ )
		{
			var raw = _fields is null || _fields[i] is null ? _points[i] : _page.PanelReading( _node.Module, _scopes[i], _fields[i] );
			if ( raw == _readings[i] ) continue;
			_readings[i] = raw;
			changed = true;
		}
		if ( !changed ) return;
		_ready = Measure();
		_empty.SetClass( "hidden", _ready );
		_body.SetClass( "hidden", !_ready );
		if ( !_ready ) { _summary.Text = ""; return; }
		if ( _kind == "donut" ) { PaintRing(); return; }
		_summary.Text = SuperuserArgumentParser.Format( _low ) + " – " + SuperuserArgumentParser.Format( _high );
		for ( int i = 0; i < _points.Length; i++ ) _marks[i].Tooltip = PointLabel( i ) + ": " + _readings[i];
		_width = -1f;
	}

	bool Measure()
	{
		_total = 0.0;
		_low = 0.0;
		_high = 0.0;
		for ( int i = 0; i < _points.Length; i++ )
		{
			if ( !SBPanelRules.Numeric( _readings[i] ) ) return false;
			var value = SuperuserArgumentParser.ReadNumber( _readings[i] );
			if ( _kind == "donut" && value < 0.0 ) return false;
			_numbers[i] = value;
			_low = Math.Min( _low, value );
			_high = Math.Max( _high, value );
			_total += value;
		}
		return _kind != "donut" || _total > 0.0;
	}

	void PaintRing()
	{
		_summary.Text = SuperuserArgumentParser.Format( _total );
		for ( int i = 0; i < _points.Length; i++ ) _legend[i].Text = PointLabel( i ) + " · " + _readings[i];
		var slice = 0;
		var edge = _numbers[0];
		for ( int i = 0; i < Sectors; i++ )
		{
			var middle = _total * (i + 0.5) / Sectors;
			while ( slice + 1 < _numbers.Length && middle >= edge ) edge += _numbers[++slice];
			var tone = _palette[slice];
			if ( _inks[i] == tone ) continue;
			if ( _inks[i] is not null ) _marks[i].RemoveClass( _inks[i] );
			_marks[i].AddClass( tone );
			_inks[i] = tone;
		}
	}

	void Plot( float width )
	{
		_width = width;
		var step = width / _points.Length;
		var line = _kind == "line";
		var range = _high > _low ? _high - _low : 1.0;
		var baseline = (float)(_high / range * 96.0);
		_axis.Style.Top = Sandbox.UI.Length.Pixels( baseline );
		var previous = 0f;
		for ( int i = 0; i < _points.Length; i++ )
		{
			var y = (float)((_high - _numbers[i]) / range * 96.0);
			var x = step * (i + 0.5f);
			var mark = _marks[i];
			if ( line )
			{
				mark.Style.Left = Sandbox.UI.Length.Pixels( x - 3f );
				mark.Style.Top = Sandbox.UI.Length.Pixels( y - 3f );
				if ( i > 0 ) Connect( _lines[i - 1], x, y, step, y - previous );
				previous = y;
			}
			else
			{
				mark.Style.Left = Sandbox.UI.Length.Pixels( x - step * 0.38f );
				mark.Style.Width = Sandbox.UI.Length.Pixels( step * 0.76f );
				mark.Style.Top = Sandbox.UI.Length.Pixels( MathF.Min( y, baseline ) );
				mark.Style.Height = Sandbox.UI.Length.Pixels( MathF.Abs( y - baseline ) );
			}
		}
	}

	static void Connect( Sandbox.UI.Panel segment, float x, float y, float dx, float dy )
	{
		var length = MathF.Sqrt( dx * dx + dy * dy );
		segment.Style.Width = Sandbox.UI.Length.Pixels( length );
		segment.Style.Left = Sandbox.UI.Length.Pixels( x - (dx + length) * 0.5f );
		segment.Style.Top = Sandbox.UI.Length.Pixels( y - dy * 0.5f - 1f );
		var degrees = SuperuserArgumentParser.Format( MathF.Atan2( dy, dx ) * 180f / MathF.PI );
		segment.Style.Set( "transform", "rotate(" + degrees + "deg)" );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _live && RealTime.Now >= _next ) Sample();
		if ( !_ready || _plot is null ) return;
		var width = _plot.Box.Rect.Width * ScaleFromScreen;
		if ( width > 0f && width != _width ) Plot( width );
	}
}
