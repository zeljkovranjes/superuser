/// <summary>One recycled texture for all traces. Only actionable spike pins are panels.</summary>
public sealed class SUPerfChart : Sandbox.UI.Panel
{
	Bitmap _ink;
	Texture _texture;
	public System.Action<JsonObject> Inspect;
	public bool Mini;
	public double Selected = -1;
	public SUPerfChart() { AddClass( "perf-chart" ); }

	public override void OnDeleted()
	{
		Style.BackgroundImage = null;
		_texture?.Dispose();
		_ink?.Dispose();
		base.OnDeleted();
	}

	public void Plot( JsonObject snapshot )
	{
		var points = snapshot["timeline"] as JsonArray;
		if ( points is null || points.Count == 0 ) return;
		if ( _ink is null )
		{
			_ink = new Bitmap( Mini ? 360 : 1000, Mini ? 52 : 260, false );
			_ink.SetAntialias( true );
		}
		_ink.Clear( Color.Transparent );
		DeleteChildren( true );
		var width = (float)_ink.Width;
		var height = (float)_ink.Height;
		var budget = (float)SUPerfSection.Number( snapshot["summary"][0], "budgetMs" );
		var high = MathF.Max( 1, budget );
		foreach ( var point in points ) high = MathF.Max( high, point[4].GetValue<float>() );
		var scale = (height - 10f) / (high * 1.18f);
		if ( !Mini )
		{
			_ink.SetPen( Color.White.WithAlpha( 0.07f ), 1f );
			for ( int j = 1; j < 5; j++ ) _ink.DrawLine( new Vector2( 0, j * height / 5f ), new Vector2( width, j * height / 5f ) );
			for ( int j = 1; j < 10; j++ ) _ink.DrawLine( new Vector2( j * width / 10f, 0 ), new Vector2( j * width / 10f, height ) );
		}
		if ( budget > 0 )
			{
				var y = height - 5f - budget * scale;
				_ink.SetPen( new Color( 0.92f, 0.37f, 0.32f ), 2f );
				for ( float x = 0; x < width; x += 15f ) _ink.DrawLine( new Vector2( x, y ), new Vector2( x + 8f, y ) );
			}
		Trace( points, 4, scale, new Color( 0.82f, 0.88f, 0.96f, 0.65f ) );
		if ( !Mini )
		{
			Trace( points, 2, scale, new Color( 0.45f, 0.62f, 1f ) );
			Trace( points, 3, scale, new Color( 0.95f, 0.68f, 0.27f ) );
		}
		Trace( points, 1, scale, new Color( 0.47f, 0.85f, 0.8f ) );
		if ( !Mini ) Gauges( snapshot["custom"] as JsonArray );
		if ( !Mini )
		{
			var first = points[0][0].GetValue<double>();
			var last = points[points.Count - 1][0].GetValue<double>();
			var previous = 2f;
			var group = new List<JsonObject>();
			var gap = 22f / MathF.Max( 250, Box.Rect.Width * ScaleFromScreen );
			var axis = AddChild( new Sandbox.UI.Label( MathF.Ceiling( high ) + " ms", "perf-axis" ) );
			axis.Tooltip = SuperuserLocale.Text( "Peak · Frame · Physics · sBreen · Tick budget" );
			AddChild( new Sandbox.UI.Label( "−" + Math.Round( last - first ) + " s", "perf-axis perf-start" ) );
			AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Now" ), "perf-axis perf-end" ) );
			foreach ( var spike in snapshot["spikes"] as JsonArray )
			{
				var t = SUPerfSection.Number( spike, "at" );
				var x = (float)Math.Clamp( (t - first) / Math.Max( last - first, 0.001 ), 0.015, 0.985 );
				if ( previous - x < gap ) { group.Add( spike as JsonObject ); continue; }
				if ( group.Count > 0 ) Pin( group, previous );
				group = new List<JsonObject> { spike as JsonObject };
				previous = x;
				_ink.SetPen( new Color( 1f, 0.42f, 0.35f, 0.6f ), 1.5f );
				_ink.DrawLine( new Vector2( x * width, 14 ), new Vector2( x * width, height ) );
				_ink.SetFill( new Color( 1f, 0.42f, 0.35f ) );
				_ink.DrawCircle( new Vector2( x * width, 12 ), 7f );
			}
			if ( group.Count > 0 ) Pin( group, previous );
		}
		if ( _texture is null ) { _texture = _ink.ToTexture( false ); Style.BackgroundImage = _texture; }
		else _texture.Update( _ink );
	}

	// Custom gauges need independent ranges: metres or counts must never change the millisecond axis.
	void Gauges( JsonArray gauges )
	{
		var index = 0;
		foreach ( var item in gauges )
		{
			var values = item["values"] as JsonArray;
			if ( values.Count == 0 ) continue;
			var high = 0.001f;
			foreach ( var value in values ) high = MathF.Max( high, MathF.Abs( value.GetValue<float>() ) );
			_ink.SetPen( new Color( 0.99f, 0.72f - index * 0.06f, 0.36f + index * 0.08f, 0.9f ), 2f );
			var last = Vector2.Zero;
			for ( int i = 0; i < values.Count; i++ )
			{
				var x = _ink.Width * (float)i / Math.Max( 1, values.Count - 1 );
				var point = new Vector2( x, _ink.Height - 40f - values[i].GetValue<float>() / high * 32f );
				if ( i > 0 ) _ink.DrawLine( last, point );
				last = point;
			}
			index++;
		}
	}

	void Pin( List<JsonObject> group, float x )
	{
		var index = 0;
		var selected = false;
		for ( int i = 0; i < group.Count; i++ )
		{
			if ( SUPerfSection.Number( group[i], "at" ) == Selected ) { selected = true; index = (i + 1) % group.Count; break; }
			if ( SUPerfSection.Number( group[i], "ms" ) > SUPerfSection.Number( group[index], "ms" ) ) index = i;
		}
		System.Action open = () => { Inspect( group[index] ); index = (index + 1) % group.Count; };
		var pin = AddChild( new SuperuserButton( group.Count > 1 ? group.Count.ToString() : "", "perf-pin", open ) );
		pin.SetClass( "perf-selected", selected );
		pin.Tooltip = group[index]["ms"].ToString() + " ms · " + SuperuserLocale.Text( "Inspect frame" );
		pin.Style.Left = Sandbox.UI.Length.Percent( x * 100 );
	}

	void Trace( JsonArray points, int column, float scale, Color color )
	{
		_ink.SetPen( color, 2.8f );
		var previous = Vector2.Zero;
		for ( int i = 0; i < points.Count; i++ )
		{
			var point = new Vector2( _ink.Width * (float)i / Math.Max( 1, points.Count - 1 ), _ink.Height - 5f - points[i][column].GetValue<float>() * scale );
			if ( i > 0 ) _ink.DrawLine( previous, point );
			previous = point;
		}
	}
}
