/// <summary>A single bitmap for the traces. Labels and clickable pins use screen-space panels.</summary>
public sealed class SUPerfChart : Sandbox.UI.Panel
{
	Bitmap _ink;
	Texture _texture;
	Sandbox.UI.Panel _surface;
	Sandbox.UI.Label _upper;
	Sandbox.UI.Label _middle;
	Sandbox.UI.Label _start;
	double _end;
	double _seconds;
	float _high;
	public System.Action<JsonObject> Inspect;
	public bool Mini;
	public double Selected = -1;
	public SUPerfChart() { AddClass( "perf-chart" ); }

	public override void OnDeleted()
	{
		_texture?.Dispose();
		_ink?.Dispose();
		base.OnDeleted();
	}

	public static Color Ink( int series )
	{
		switch ( series )
		{
			case 1: return new Color( 0.47f, 0.85f, 0.80f );
			case 2: return new Color( 0.38f, 0.65f, 1f );
			case 3: return new Color( 1f, 0.71f, 0.25f );
			case 4: return new Color( 0.89f, 0.91f, 0.97f );
			case 5: return new Color( 0.72f, 0.56f, 1f );
			case 6: return new Color( 0.97f, 0.37f, 0.33f );
			case 7: return new Color( 0.28f, 0.32f, 0.37f );
			case 8: return new Color( 1f, 0.45f, 0.76f );
			case 9: return new Color( 0.65f, 0.86f, 0.34f );
			case 10: return new Color( 0.61f, 0.69f, 0.79f );
			case 11: return new Color( 0.18f, 0.8f, 0.43f );
			case 12: return new Color( 0.32f, 0.87f, 1f );
			case 13: return new Color( 0.85f, 0.41f, 0.94f );
			case 14: return new Color( 0.97f, 0.95f, 0.46f );
			default: return new Color( 0.86f, 0.66f, 0.69f );
		}
	}

	public static void Chip( Sandbox.UI.Panel strip, int series, string name, string value )
	{
		var chip = strip.AddChild<Sandbox.UI.Panel>( "perf-chip" );
		if ( series > 0 ) chip.AddChild<Sandbox.UI.Panel>( "perf-dot" ).Style.BackgroundColor = Ink( series );
		chip.AddChild( new Sandbox.UI.Label( series < 8 ? SuperuserLocale.Text( name ) : name ) );
		chip.AddChild( new Sandbox.UI.Label( value, "perf-amount" ) );
	}

	void CreatePlot()
	{
		var plot = AddChild<Sandbox.UI.Panel>( "perf-plot" );
		if ( !Mini )
		{
			var axis = plot.AddChild<Sandbox.UI.Panel>( "perf-y" );
			_upper = axis.AddChild( new Sandbox.UI.Label( "" ) );
			_middle = axis.AddChild( new Sandbox.UI.Label( "" ) );
			axis.AddChild( new Sandbox.UI.Label( "0" ) );
		}
		_surface = plot.AddChild<Sandbox.UI.Panel>( "perf-surface" );
		if ( !Mini )
		{
			var time = AddChild<Sandbox.UI.Panel>( "perf-x" );
			_start = time.AddChild( new Sandbox.UI.Label( "" ) );
			time.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Now" ) ) );
		}
		_ink = new Bitmap( Mini ? 360 : 1000, Mini ? 60 : 320, false );
		_ink.SetAntialias( true );
	}

	float X( double time ) => 0.018f + 0.964f * (float)Math.Clamp( 1 - (_end - time) / _seconds, 0.0, 1.0 );
	float Y( float ms ) => 0.96f - 0.92f * ms / _high;
	public void Plot( JsonObject snapshot )
	{
		var points = snapshot["timeline"] as JsonArray;
		if ( points is null || points.Count == 0 ) return;
		if ( _ink is null ) CreatePlot();
		_surface.DeleteChildren( true );
		_ink.Clear( Color.Transparent );
		var width = (float)_ink.Width;
		var height = (float)_ink.Height;
		var summary = snapshot["summary"][0];
		var budget = (float)SUPerfSection.Number( summary, "budgetMs" );
		_end = points[points.Count - 1][0].GetValue<double>();
		_seconds = SUPerfSection.Number( summary, "windowSec" );
		_high = MathF.Max( 1, budget );
		foreach ( var point in points ) _high = MathF.Max( _high, point[4].GetValue<float>() );
		_high = MathF.Ceiling( _high * 1.08f / 10 ) * 10;
		if ( !Mini )
		{
			_upper.Text = _high + " ms";
			_middle.Text = (_high / 2).ToString();
			_start.Text = "−" + _seconds + " s";
			_ink.SetPen( Color.White.WithAlpha( 0.09f ), 1f );
			for ( int j = 0; j <= 4; j++ )
			{
				var y = height * Y( j * _high / 4 );
				_ink.DrawLine( new Vector2( 0, y ), new Vector2( width, y ) );
			}
		}
		if ( budget > 0 )
		{
			var y = height * Y( budget );
			_ink.SetPen( Ink( 6 ), 2f );
			for ( float x = 0; x < width; x += 15f ) _ink.DrawLine( new Vector2( x, y ), new Vector2( x + 8f, y ) );
		}
		Trace( points, 4 );
		if ( !Mini )
		{
			Trace( points, 2 );
			Trace( points, 3 );
			Trace( points, 5 );
			Gauges( snapshot );
			Pins( points, snapshot["spikes"] as JsonArray );
		}
		Trace( points, 1 );
		if ( _texture is null ) { _texture = _ink.ToTexture( false ); _surface.Style.BackgroundImage = _texture; }
		else _texture.Update( _ink );
	}

	void Trace( JsonArray points, int column )
	{
		_ink.SetPen( Ink( column ), 2.5f );
		var previous = Vector2.Zero;
		for ( int i = 0; i < points.Count; i++ )
		{
			var row = points[i];
			var value = column == 5 ? MathF.Max( 0, row[1].GetValue<float>() - row[2].GetValue<float>() - MathF.Max( 0, row[3].GetValue<float>() ) ) : row[column].GetValue<float>();
			var point = new Vector2( _ink.Width * X( row[0].GetValue<double>() ), _ink.Height * Y( value ) );
			if ( i > 0 ) _ink.DrawLine( previous, point );
			previous = point;
		}
	}

	void Gauges( JsonObject snapshot )
	{
		var index = 8;
		foreach ( var item in snapshot["custom"] as JsonArray )
		{
			var values = snapshot["gauge:" + item["name"]] as JsonArray;
			if ( item["value"] is null || values is null ) continue;
			var high = 0.001f;
			foreach ( var value in values ) high = MathF.Max( high, MathF.Abs( value[1].GetValue<float>() ) );
			_ink.SetPen( Ink( index++ ), 2f );
			var last = Vector2.Zero;
			for ( int i = 0; i < values.Count; i++ )
			{
				var x = _ink.Width * X( values[i][0].GetValue<double>() );
				var point = new Vector2( x, _ink.Height * (0.75f - values[i][1].GetValue<float>() / high * 0.15f) );
				if ( i > 0 ) _ink.DrawLine( last, point );
				last = point;
			}
		}
	}

	void Pins( JsonArray points, JsonArray spikes )
	{
		var group = new List<JsonObject>();
		var gap = 16f / MathF.Max( 240, _surface.Box.Rect.Width * ScaleFromScreen );
		var column = points.Count - 1;
		var previous = 2f;
		var peak = -1f;
		var x = 0f;
		for ( int i = spikes.Count - 1; i >= 0; i-- )
		{
			var spike = spikes[i];
			// Timeline points are bucket ends. Both marker coordinates use the actual plotted peak.
			var at = SUPerfSection.Number( spike, "at" );
			while ( column > 0 && points[column - 1][0].GetValue<double>() >= at - 0.0005 ) column--;
			var next = X( points[column][0].GetValue<double>() );
			if ( previous - next >= gap && group.Count > 0 )
			{
				Pin( group, x, Y( peak ) );
				group = new List<JsonObject>();
				peak = -1;
			}
			group.Add( spike as JsonObject );
			previous = next;
			var value = points[column][4].GetValue<float>();
			if ( value > peak ) { peak = value; x = next; }
		}
		if ( group.Count > 0 ) Pin( group, x, Y( peak ) );
	}

	void Pin( List<JsonObject> group, float x, float y )
	{
		var index = 0;
		var selected = false;
		for ( int i = 0; i < group.Count; i++ )
		{
			if ( SUPerfSection.Number( group[i], "at" ) == Selected ) { selected = true; index = (i + 1) % group.Count; break; }
			if ( SUPerfSection.Number( group[i], "ms" ) > SUPerfSection.Number( group[index], "ms" ) ) index = i;
		}
		System.Action open = () => { Inspect( group[index] ); index = (index + 1) % group.Count; };
		var pin = _surface.AddChild( new SuperuserButton( group.Count > 1 ? group.Count.ToString() : "", "ghost", open ) );
		pin.AddClass( "perf-pin" );
		pin.SetClass( "perf-selected", selected );
		pin.Tooltip = SUPerfSection.Value( group[index], "ms" ) + " ms · " + SuperuserLocale.Text( "Inspect frame" );
		pin.Style.Left = Sandbox.UI.Length.Percent( x * 100 );
		pin.Style.Top = Sandbox.UI.Length.Percent( y * 100 );
	}
}
