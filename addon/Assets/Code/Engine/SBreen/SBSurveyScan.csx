/// <summary>Traces the fixed surroundings of a point, a few milliseconds per call. The result is kept, so asking again is free.</summary>
public sealed class SBSurveyScan
{
	const double Slice = 0.005;
	const float Above = 700f;
	const float Below = 900f;
	SBSurvey _survey;
	string _place;
	int _node;
	public List<string> Rows { get; private set; }

	public int Collect( Scene scene, SBGeometry center, double radius )
	{
		if ( center is null || radius < SBSurvey.Step || radius > 4096 ) return 0;
		var size = Math.Min( SBSurvey.MaximumSize, (int)(radius * 2 / SBSurvey.Step) + 1 );
		var place = center.X( 0 ) + "," + center.Y( 0 ) + "," + center.Z( 0 ) + "," + size;
		if ( place != _place )
		{
			_place = place;
			_node = 0;
			Rows = null;
			var half = (size - 1) * SBSurvey.Step * 0.5;
			_survey = new SBSurvey( Math.Round( center.X( 0 ) - half ), Math.Round( center.Y( 0 ) - half ), Math.Round( center.Z( 0 ) ), size );
		}
		if ( Rows is not null ) return Rows.Count;
		var clock = System.Diagnostics.Stopwatch.StartNew();
		var trace = scene.Trace.IgnoreDynamic().WithoutTags( "player", "playercontroller", "trigger", "playerclip", "ragdoll" );
		while ( _node < size * size && clock.Elapsed.TotalSeconds < Slice ) Node( trace, _node++ );
		if ( _node < size * size ) return -1;
		Rows = _survey.Write();
		_survey = null;
		return Rows.Count;
	}

	void Node( SceneTrace trace, int index )
	{
		var x = (float)_survey.X + index % _survey.Size * SBSurvey.Step;
		var y = (float)_survey.Y + index / _survey.Size * SBSurvey.Step;
		var z = (float)_survey.Z + Above;
		var bottom = (float)_survey.Z - Below;
		var floors = new List<int>();
		var walls = new List<int[]>();
		for ( int i = 0; i < 24 && floors.Count < SBSurvey.MaximumLayers && z > bottom; i++ )
		{
			var hit = trace.Ray( new Vector3( x, y, z ), new Vector3( x, y, bottom ) ).Run();
			if ( hit.StartedSolid ) { z -= 48f; continue; }
			if ( !hit.Hit ) break;
			z = hit.EndPosition.z;
			floors.Add( (int)Math.Round( z - _survey.Z ) );
			walls.Add( Walls( trace, new Vector3( x, y, z ) ) );
			z -= 8f;
		}
		if ( floors.Count == 0 ) return;
		_survey.Floors[index] = floors;
		_survey.Walls[index] = walls;
	}

	static int[] Walls( SceneTrace trace, Vector3 floor )
	{
		var walls = new int[] { -1, 0, -1, 0, -1, 0, -1, 0 };
		for ( int side = 0; side < 4; side++ )
		{
			var way = side == 0 ? new Vector3( SBSurvey.Step, 0f, 0f ) : side == 1 ? new Vector3( -SBSurvey.Step, 0f, 0f ) : side == 2 ? new Vector3( 0f, SBSurvey.Step, 0f ) : new Vector3( 0f, -SBSurvey.Step, 0f );
			var from = floor + new Vector3( 0f, 0f, 36f );
			var hit = trace.Ray( from, from + way ).Run();
			// A slope is a floor. Only something upright is a wall.
			if ( !hit.Hit || hit.StartedSolid || Math.Abs( hit.Normal.z ) > 0.5f ) continue;
			var top = 0;
			while ( top < SBSurvey.Tops.Length - 1 )
			{
				var higher = floor + new Vector3( 0f, 0f, SBSurvey.Tops[top] + 4f );
				if ( !trace.Ray( higher, higher + way ).Run().Hit ) break;
				top++;
			}
			walls[side * 2] = Math.Clamp( (int)(hit.Fraction * 10f), 0, 9 );
			walls[side * 2 + 1] = top;
		}
		return walls;
	}
}
