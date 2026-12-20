/// <summary>The vector overlay is independent of terrain. Changing a point or height never re-renders the map.</summary>
public sealed class SBShapeInk
{
	SBShapeView _view;
	Sandbox.UI.Panel _layer;
	Bitmap _ink;
	Texture _texture;
	Vector2[] _base;
	Vector2[] _top;
	Vector2[] _wall = new Vector2[4];
	float[] _dash = new float[] { 5f, 4f };
	public Vector2[] Pins { get; private set; } = new Vector2[SBGeometry.MaxPoints];
	public Vector2 Upper { get; private set; }
	public Vector2 Lower { get; private set; }
	public bool Levels { get; private set; }
	public float Scale { get; private set; }

	public SBShapeInk( Sandbox.UI.Panel layer, SBShapeView view )
	{
		_layer = layer;
		_view = view;
	}

	public void Release()
	{
		if ( _layer.IsValid ) _layer.Style.BackgroundImage = null;
		if ( _texture is not null ) _texture.Dispose();
		if ( _ink is not null ) _ink.Dispose();
		_texture = null;
		_ink = null;
	}

	public void Begin( SBShapeRelief relief, int grid )
	{
		var w = (int)MathF.Ceiling( _view.Size.x );
		var h = (int)MathF.Ceiling( _view.Size.y );
		if ( _ink is null || w != _ink.Width || h != _ink.Height )
		{
			Release();
			_ink = new Bitmap( w, h, false );
		}
		_ink.Clear( Color.Transparent );
		Levels = false;
		relief.PreviewPoints( _ink );
		if ( grid > 0 ) Grid( grid );
	}

	public void Finish()
	{
		if ( _texture is null )
		{
			_texture = _ink.ToTexture( false );
			_layer.Style.BackgroundImage = _texture;
		}
		else _texture.Update( _ink );
	}

	// A world-aligned grid and ruler. Clip its world span before drawing, even when deep inside a big map.
	void Grid( int grid )
	{
		var size = _view.Size;
		var centre = _view.Centre;
		Scale = grid;
		while ( Scale < _view.Units * 38f ) Scale *= 2f;
		var start = new Vector2( 14f, size.y - 13f );
		var end = start + new Vector2( Scale / _view.Units, 0f );
		var tick = new Vector2( 0f, 4f );
		_ink.SetPen( Color.White.WithAlpha( 0.78f ), 1.5f );
		_ink.DrawLine( start, end );
		_ink.DrawLine( start, start - tick );
		_ink.DrawLine( end, end - tick );

		var box = _view.Bounds;
		var z = _view.Orbiting ? box.Mins.z : centre.z;
		var origin = centre + _view.Towards * ((z - centre.z) / _view.Towards.z);
		var range = (size.x + size.y / _view.Towards.z) * _view.Units * 0.5f;
		var stride = (float)grid;
		while ( range > stride * 20f ) stride *= 2f;
		var x0 = MathF.Max( origin.x - range, box.Mins.x );
		var y0 = MathF.Max( origin.y - range, box.Mins.y );
		var x1 = MathF.Min( origin.x + range, box.Maxs.x );
		var y1 = MathF.Min( origin.y + range, box.Maxs.y );
		if ( x0 >= x1 || y0 >= y1 ) return;
		_ink.SetPen( Color.White.WithAlpha( _view.Orbiting ? 0.085f : 0.12f ), 1f );
		var firstX = MathF.Ceiling( x0 / stride ) * stride;
		var firstY = MathF.Ceiling( y0 / stride ) * stride;
		for ( int i = 0; i <= 40; i++ )
		{
			var x = firstX + i * stride;
			var y = firstY + i * stride;
			if ( x > x1 && y > y1 ) break;
			if ( x <= x1 ) _ink.DrawLine( _view.Project( new Vector3( x, y0, z ) ), _view.Project( new Vector3( x, y1, z ) ) );
			if ( y <= y1 ) _ink.DrawLine( _view.Project( new Vector3( x0, y, z ) ), _view.Project( new Vector3( x1, y, z ) ) );
		}
	}

	public void Other( SBShapeDraft draft )
	{
		_ink.SetPen( draft.Tint.WithAlpha( 0.4f ), 1.5f );
		for ( int i = 0; i < draft.Count; i++ )
		{
			var a = draft.Points[i];
			var b = draft.Points[(i + 1) % draft.Count];
			_ink.DrawLine( _view.Project( a.WithZ( draft.Floor ) ), _view.Project( b.WithZ( draft.Floor ) ) );
			if ( !_view.Orbiting ) continue;
			_ink.DrawLine( _view.Project( a.WithZ( draft.Ceiling ) ), _view.Project( b.WithZ( draft.Ceiling ) ) );
			_ink.DrawLine( _view.Project( a.WithZ( draft.Floor ) ), _view.Project( a.WithZ( draft.Ceiling ) ) );
		}
	}

	public void Preview( SBShapeDraft draft, Vector3 p )
	{
		if ( draft.Count == 0 || draft.Closed ) return;
		var a = draft.Points[draft.Count - 1];
		_ink.SetDashedPen( Color.White, 2f, _dash );
		if ( draft.Kind == "box" )
		{
			var b = new Vector3( p.x, a.y, a.z );
			var c = new Vector3( a.x, p.y, a.z );
			_ink.DrawLine( _view.Project( a ), _view.Project( b ) );
			_ink.DrawLine( _view.Project( b ), _view.Project( p ) );
			_ink.DrawLine( _view.Project( p ), _view.Project( c ) );
			_ink.DrawLine( _view.Project( c ), _view.Project( a ) );
		}
		else
		{
			_ink.DrawLine( _view.Project( a ), _view.Project( p ) );
			if ( draft.Count > 1 ) _ink.DrawLine( _view.Project( p ), _view.Project( draft.Points[0] ) );
		}
	}

	public void Volume( SBShapeDraft draft, int selected )
	{
		var tint = draft.Tint;
		var closed = draft.Closed;
		var floor = draft.Floor;
		var ceiling = draft.Ceiling;
		int n = draft.Count;
		if ( _base is null || _base.Length != n )
		{
			_base = new Vector2[n];
			_top = new Vector2[n];
		}
		int rightmost = 0;
		for ( int i = 0; i < n; i++ )
		{
			var point = draft.Points[i];
			_base[i] = _view.Project( point.WithZ( floor ) );
			_top[i] = _view.Project( point.WithZ( ceiling ) );
			Pins[i] = _base[i];
			if ( _base[i].x > _base[rightmost].x ) rightmost = i;
		}
		if ( draft.Kind == "sphere" )
		{
			var center = _view.Project( draft.Center );
			var radius = (ceiling - floor) * 0.5f / _view.Units;
			_ink.SetFill( tint.WithAlpha( 0.2f ) );
			_ink.DrawCircle( center, radius );
			_ink.SetPen( tint, 2f );
			_ink.DrawCircle( center, radius );
			if ( _view.Orbiting ) Measure( rightmost, tint );
			return;
		}
		if ( n > 2 )
		{
			_ink.SetFill( tint.WithAlpha( _view.Orbiting ? 0.075f : 0.16f ) );
			_ink.DrawPolygon( _base );
		}
		if ( _view.Orbiting )
		{
			for ( int i = 0; i < n; i++ )
			{
				if ( n < 3 && i == n - 1 ) break;
				var j = (i + 1) % n;
				_wall[0] = _base[i];
				_wall[1] = _base[j];
				_wall[2] = _top[j];
				_wall[3] = _top[i];
				_ink.SetFill( tint.WithAlpha( _base[i].y > _base[j].y ? 0.13f : 0.075f ) );
				_ink.DrawPolygon( _wall );
			}
			if ( n > 2 )
			{
				_ink.SetFill( tint.WithAlpha( 0.16f ) );
				_ink.DrawPolygon( _top );
			}
			_ink.SetPen( tint.WithAlpha( 0.84f ), 1.5f );
			for ( int i = 0; i < n; i++ ) _ink.DrawLine( _base[i], _top[i] );
			Outline( _base, tint.WithAlpha( 0.78f ), 1.5f, closed );
		}
		Outline( _top, new Color( 0.045f, 0.05f, 0.06f, 0.58f ), 4f, closed );
		Outline( _top, tint, 2f, closed );
		if ( selected >= 0 && selected < n && n > 1 && (selected < n - 1 || closed) )
		{
			_ink.SetPen( Color.White, 2f );
			_ink.DrawLine( _top[selected], _top[(selected + 1) % n] );
		}
		if ( _view.Orbiting && n >= 3 ) Measure( rightmost, tint );
	}

	void Outline( Vector2[] points, Color edge, float width, bool closed )
	{
		if ( points.Length < 2 ) return;
		_ink.SetPen( edge, width );
		for ( int i = 1; i < points.Length; i++ ) _ink.DrawLine( points[i - 1], points[i] );
		if ( points.Length < 3 ) return;
		if ( !closed ) _ink.SetDashedPen( edge, width, _dash );
		_ink.DrawLine( points[points.Length - 1], points[0] );
	}

	// Separate the callouts even when the entire height projects to less than one pixel.
	void Measure( int index, Color tint )
	{
		var a = _top[index];
		var b = _base[index];
		var size = _view.Size;
		Levels = a.x >= 0f && a.x <= size.x && a.y <= size.y && b.y >= 0f;
		if ( !Levels ) return;
		var x = Math.Clamp( a.x + 60f, 40f, size.x - 40f );
		var mid = Math.Clamp( (a.y + b.y) * 0.5f, 34f, size.y - 34f );
		Upper = new Vector2( x, Math.Clamp( a.y, 16f, mid - 16f ) );
		Lower = new Vector2( x, Math.Clamp( b.y, mid + 16f, size.y - 16f ) );
		_ink.SetPen( tint.WithAlpha( 0.9f ), 1.25f );
		_ink.DrawLine( a, Upper );
		_ink.DrawLine( b, Lower );
	}
}
