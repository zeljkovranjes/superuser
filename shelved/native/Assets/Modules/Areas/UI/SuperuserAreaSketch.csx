/// <summary>One local undo step. Geometry is shared until a point or the vertical limits change.</summary>
public sealed class SuperuserAreaSketch
{
	public SuperuserAreaVolume Shape { get; private set; }
	public int Selected { get; set; }
	public bool Closed { get; private set; }

	public SuperuserAreaSketch( SuperuserAreaVolume shape, int selected, bool closed )
	{
		Shape = shape;
		Selected = selected;
		Closed = closed;
	}

	public SuperuserAreaSketch Limits( int height, int depth )
	{
		var shape = Shape.Editable();
		shape.Options( height + " " + depth );
		return new SuperuserAreaSketch( shape, Selected, Closed );
	}

	// Keep unchanged legacy coordinates exact. Every corner following an edit must pass through
	// AreaAction(point) again, so the preview uses the builder's whole units there too.
	public SuperuserAreaSketch PointEdit( int index, Vector3 point, int change )
	{
		var shape = SuperuserAreaVolume.Draft( Shape.Name );
		shape.Colour = Shape.Colour;
		shape.Height = Shape.Height;
		shape.Depth = Shape.Depth;
		var count = Shape.Count + change;
		for ( int i = 0; i < count; i++ )
		{
			var next = i == index && change >= 0 ? point : SuperuserAreaTransfer.Point( Shape, i < index ? i : i - change );
			if ( i >= index ) next = new Vector3( MathF.Round( next.x ), MathF.Round( next.y ), MathF.Round( next.z ) );
			shape.Add( next.x, next.y, next.z );
		}
		return new SuperuserAreaSketch( shape, Math.Min( index, count - 1 ), Closed && count >= 3 );
	}
}
