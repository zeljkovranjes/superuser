/// <summary>Client-only working geometry. A closed box keeps its four corners in winding order; the wire uses just the diagonal.</summary>
public sealed class SBShapeDraft
{
	public const int None = -1;
	public const int Move = -2;
	public const int Lower = -3;
	public const int Upper = -4;
	public const int Edge = SBGeometry.MaxPoints;
	public const int Face = Edge * 2;
	public string Kind = "box";
	public List<Vector3> Points = new List<Vector3>();
	public int Count => Points.Count;
	public bool Closed;
	public float Floor;
	public float Ceiling = 128f;
	public bool Manual;
	public Vector3 Low;
	public Vector3 High;
	public Color Tint;
	public Vector3 Center => (Low + High) * 0.5f;
	public bool CanClose => !Closed && Kind == "prism" && Count >= 3;
	public string Tool => Closed ? "move" : Kind;

	public static SBShapeDraft Read( JsonObject row )
	{
		var tint = Color.Parse( row["color"].GetValue<string>() ) ?? Color.White;
		var text = row["shape"].GetValue<string>();
		if ( text != "" ) return Decode( text, tint );
		var d = new SBShapeDraft();
		d.Tint = tint;
		d.Measure();
		return d;
	}

	public static SBShapeDraft Decode( string shape, Color tint )
	{
		var g = SBGeometry.Decode( shape );
		if ( g is null || g.Kind == "points" ) return null;
		var d = new SBShapeDraft();
		d.Tint = tint;
		d.Kind = g.Kind;
		d.Closed = true;
		d.Manual = true;
		d.Floor = (float)g.Floor;
		d.Ceiling = (float)g.Ceiling;
		var first = new Vector3( (float)g.X( 0 ), (float)g.Y( 0 ), (float)g.Z( 0 ) );
		if ( g.Kind == "box" ) d.Rectangle( first, new Vector3( (float)g.X( 1 ), (float)g.Y( 1 ), first.z ) );
		else if ( g.Kind == "sphere" ) d.Circle( first );
		else for ( int i = 0; i < g.Count; i++ ) d.Points.Add( new Vector3( (float)g.X( i ), (float)g.Y( i ), (float)g.Z( i ) ) );
		d.Measure();
		return d;
	}

	// One frame, local to this viewer. The caller owns the duration and permission boundary.
	public void Outline( Scene scene )
	{
		var draw = scene.DebugOverlay;
		if ( Kind == "sphere" )
		{
			draw.Sphere( new Sphere( Center, (Ceiling - Floor) * 0.5f ), Tint, overlay: true );
			return;
		}
		for ( int i = 0; i < Count; i++ )
		{
			var a = Points[i];
			var b = Points[(i + 1) % Count];
			draw.Line( a.WithZ( Floor ), b.WithZ( Floor ), Tint, overlay: true );
			draw.Line( a.WithZ( Ceiling ), b.WithZ( Ceiling ), Tint, overlay: true );
			draw.Line( a.WithZ( Floor ), a.WithZ( Ceiling ), Tint.WithAlpha( 0.85f ), overlay: true );
		}
	}

	public void Measure()
	{
		Low = Count == 0 ? Vector3.Zero : Points[0];
		High = Low;
		for ( int i = 1; i < Count; i++ )
		{
			Low = Vector3.Min( Low, Points[i] );
			High = Vector3.Max( High, Points[i] );
		}
		// Auto-fit the entire sampled terrain, not just the first corner. Numeric edits,
		// presets, wheel changes and reopened records all own their exact elevations.
		if ( !Manual )
		{
			Floor = Low.z;
			Ceiling = MathF.Min( High.z + 128f, 99999.99f );
		}
		Low = Low.WithZ( Floor );
		High = High.WithZ( Ceiling );
	}

	public static string Number( float n ) => SuperuserArgumentParser.Format( Math.Round( (double)n, 2 ) );
	public static string Point( Vector3 p ) => SBGeometry.Point( p.x, p.y, p.z );

	public string Encode()
	{
		if ( !Closed ) return "";
		if ( Kind == "box" ) return SBGeometry.Box( Point( Low ), Point( High ) );
		if ( Kind == "sphere" ) return SBGeometry.Sphere( Point( Center ), (Ceiling - Floor) * 0.5f );
		var points = new string[Count];
		for ( int i = 0; i < Count; i++ )
		{
			points[i] = Point( Points[i].WithZ( Floor ) );
			if ( points[i] == "" ) return "";
		}
		return SBGeometry.Prism( string.Join( ";", points ), Floor, Ceiling );
	}

	public void Copy( SBShapeDraft source )
	{
		Kind = source.Kind;
		Closed = source.Closed;
		Floor = source.Floor;
		Ceiling = source.Ceiling;
		Manual = source.Manual;
		Points.Clear();
		Points.AddRange( source.Points );
		Low = source.Low;
		High = source.High;
	}

	void Rectangle( Vector3 a, Vector3 b )
	{
		Points.Clear();
		Points.Add( a );
		Points.Add( new Vector3( b.x, a.y, a.z ) );
		Points.Add( b );
		Points.Add( new Vector3( a.x, b.y, a.z ) );
	}

	void Circle( Vector3 center )
	{
		Points.Clear();
		var r = (Ceiling - Floor) * 0.5f;
		for ( int i = 0; i < SBGeometry.MaxPoints; i++ )
		{
			var a = i * (MathF.PI * 2f / SBGeometry.MaxPoints);
			Points.Add( new Vector3( center.x + MathF.Cos( a ) * r, center.y + MathF.Sin( a ) * r, Floor + r ) );
		}
	}

	public void Place( Vector3 p )
	{
		if ( Manual ) p = p.WithZ( Floor );
		if ( Kind == "box" && Count == 1 )
		{
			Rectangle( Points[0], p );
			Closed = true;
		}
		else Points.Add( p );
		Measure();
	}

	public void Levels( float low, float high )
	{
		var delta = low - Floor;
		Floor = low;
		Ceiling = high;
		Manual = true;
		if ( Kind == "sphere" ) Circle( Center );
		else if ( delta != 0f )
			for ( int i = 0; i < Count; i++ ) Points[i] = Points[i].WithZ( Floor );
		Measure();
	}

	public static float Snap( float value, int grid ) => grid == 0 ? value : MathF.Round( value / grid ) * grid;
	public static Vector3 SnapXY( Vector3 p, int grid ) => new Vector3( Snap( p.x, grid ), Snap( p.y, grid ), p.z );

	// Apply displacement to the gesture's initial geometry, not to the previous frame's (no accumulated snap error).
	public void Drag( SBShapeDraft start, int handle, Vector3 delta, int grid )
	{
		Copy( start );
		if ( handle == Lower || handle == Upper )
		{
			if ( handle == Lower ) Levels( MathF.Min( Ceiling - 1f, Snap( Floor + delta.z, grid ) ), Ceiling );
			else Levels( Floor, MathF.Max( Floor + 1f, Snap( Ceiling + delta.z, grid ) ) );
			return;
		}
		var shift = SnapXY( delta.WithZ( 0f ), grid );
		if ( handle == Move || Kind == "sphere" )
		{
			for ( int i = 0; i < Count; i++ ) Points[i] = Points[i] + shift;
		}
		else
		{
			var index = handle % Edge;
			var next = (index + 1) % Count;
			var a = Points[index];
			var b = Points[next];
			var moved = SnapXY( a + delta.WithZ( 0f ), grid );
			if ( Kind == "box" && Closed )
			{
				var x = handle < Edge || a.x == b.x;
				var y = handle < Edge || a.y == b.y;
				for ( int i = 0; i < Count; i++ )
				{
					var p = Points[i];
					Points[i] = new Vector3( x && p.x == a.x ? moved.x : p.x, y && p.y == a.y ? moved.y : p.y, p.z );
				}
			}
			else
			{
				Points[index] = moved;
				if ( handle >= Edge ) Points[next] = b + (moved - a);
			}
		}
		Measure();
	}

	public bool Inside( Vector3 p )
	{
		var inside = false;
		for ( int i = 0; i < Count; i++ )
		{
			var a = Points[i];
			var b = Points[(i + 1) % Count];
			if ( (a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x ) inside = !inside;
		}
		return inside;
	}
}
