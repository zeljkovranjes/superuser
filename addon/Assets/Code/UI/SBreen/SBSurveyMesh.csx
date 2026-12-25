/// <summary>Turns a surveyed outline into plain floors and walls for the preview's private scene.</summary>
public static class SBSurveyMesh
{
	static void Face( List<Vertex> points, List<int> order, Vector3 a, Vector3 b, Vector3 c, Vector3 d )
	{
		var normal = Vector3.Cross( b - a, d - a ).Normal;
		var tangent = new Vector4( (b - a).Normal, 1f );
		var first = points.Count;
		var upright = Math.Abs( normal.z ) < 0.5f;
		foreach ( var point in new Vector3[] { a, b, c, d } )
		{
			var across = !upright ? new Vector2( point.x, point.y ) : new Vector2( Math.Abs( normal.x ) > 0.5f ? point.y : point.x, -point.z );
			points.Add( new Vertex( point, normal, tangent, new Vector4( across.x / 128f, across.y / 128f, 0f, 0f ) ) );
		}
		foreach ( var i in new int[] { 0, 1, 2, 0, 2, 3 } ) order.Add( first + i );
	}

	static Model Build( List<Vertex> points, List<int> order )
	{
		if ( order.Count == 0 ) return null;
		var mesh = new Mesh( Material.Load( "materials/dev/dev_measuregeneric01b.vmat" ) );
		mesh.CreateVertexBuffer( points.Count, Vertex.Layout, points );
		mesh.CreateIndexBuffer( order.Count, order );
		mesh.Bounds = BBox.FromPoints( points.Select( x => x.Position ) );
		return Model.Builder.AddMesh( mesh ).Create();
	}

	public static List<Model> Create( SBSurvey survey )
	{
		var floors = new List<Vertex>();
		var floorOrder = new List<int>();
		var walls = new List<Vertex>();
		var wallOrder = new List<int>();
		float step = SBSurvey.Step;
		for ( int y = 0; y < survey.Size; y++ )
			for ( int x = 0; x < survey.Size; x++ )
			{
				var node = y * survey.Size + x;
				if ( survey.Floors[node] is null ) continue;
				var corner = new Vector3( (float)survey.X + x * step, (float)survey.Y + y * step, (float)survey.Z );
				for ( int i = 0; i < survey.Floors[node].Count; i++ )
				{
					var height = survey.Floors[node][i];
					Vector3 At( int dx, int dy ) => corner + new Vector3( dx * step, dy * step, survey.Floor( x + dx, y + dy, height ) ?? height );
					if ( x < survey.Size - 1 && y < survey.Size - 1 ) Face( floors, floorOrder, At( 0, 0 ), At( 1, 0 ), At( 1, 1 ), At( 0, 1 ) );
					var sides = survey.Walls[node][i];
					for ( int side = 0; side < 4; side++ )
					{
						if ( sides[side * 2] < 0 ) continue;
						var way = side == 0 ? new Vector3( 1f, 0f, 0f ) : side == 1 ? new Vector3( -1f, 0f, 0f ) : side == 2 ? new Vector3( 0f, 1f, 0f ) : new Vector3( 0f, -1f, 0f );
						// Facing the floor it was seen from.
						var along = new Vector3( way.y, -way.x, 0f ) * (step * 0.5f);
						var foot = corner + new Vector3( 0f, 0f, height ) + way * (step * (sides[side * 2] + 0.5f) * 0.1f);
						var up = new Vector3( 0f, 0f, SBSurvey.Tops[sides[side * 2 + 1]] );
						Face( walls, wallOrder, foot + along, foot - along, foot - along + up, foot + along + up );
					}
				}
			}
		return new List<Model> { Build( floors, floorOrder ), Build( walls, wallOrder ) };
	}
}
