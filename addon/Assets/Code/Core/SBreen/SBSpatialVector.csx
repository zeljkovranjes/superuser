/// <summary>Transient arithmetic only. Canonical space points are the only vectors accepted or returned by bindings.</summary>
public sealed class SBSpatialVector
{
	public readonly double X;
	public readonly double Y;
	public readonly double Z;

	public SBSpatialVector( double x, double y, double z )
	{
		X = x;
		Y = y;
		Z = z;
	}

	public static SBSpatialVector At( SBGeometry geometry, int i ) => new SBSpatialVector( geometry.X( i ), geometry.Y( i ), geometry.Z( i ) );

	public static SBSpatialVector Read( SBValue value )
	{
		var point = SBGeometry.Single( value.Text );
		if ( point is null ) throw new Exception( "Expected a space point. Check space.isPoint before using a trace result." );
		return At( point, 0 );
	}

	public SBSpatialVector Add( SBSpatialVector b ) => new SBSpatialVector( X + b.X, Y + b.Y, Z + b.Z );
	public SBSpatialVector Sub( SBSpatialVector b ) => new SBSpatialVector( X - b.X, Y - b.Y, Z - b.Z );
	public SBSpatialVector Scale( double k ) => new SBSpatialVector( X * k, Y * k, Z * k );
	public SBSpatialVector Along( SBSpatialVector b, double k ) => new SBSpatialVector( X + b.X * k, Y + b.Y * k, Z + b.Z * k );
	public SBSpatialVector Cross( SBSpatialVector b ) => new SBSpatialVector( Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X );
	public double Dot( SBSpatialVector b ) => X * b.X + Y * b.Y + Z * b.Z;
	public double Squared => Dot( this );
	public double Length => Math.Sqrt( Squared );
	public double Horizontal => Math.Sqrt( X * X + Y * Y );
	public SBSpatialVector Flat() => new SBSpatialVector( X, Y, 0 );

	// For exact side/parallel tests, use integer hundredths before taking products of canonical coordinates.
	public SBSpatialVector Units() => new SBSpatialVector( Math.Round( X * 100 ), Math.Round( Y * 100 ), Math.Round( Z * 100 ) );

	public SBSpatialVector Unit()
	{
		var length = Length;
		if ( length == 0 ) throw new Exception( "Expected a nonzero direction." );
		return Scale( 1.0 / length );
	}

	public SBSpatialVector Interpolate( SBSpatialVector b, double t )
	{
		if ( t == 0 ) return this;
		if ( t == 1 ) return b;
		return new SBSpatialVector( X + (b.X - X) * t, Y + (b.Y - Y) * t, Z + (b.Z - Z) * t );
	}

	public string Point() => SBGeometry.Point( X, Y, Z );
	public SBValue Value() => SBDataValue.Text( Point() );
}
