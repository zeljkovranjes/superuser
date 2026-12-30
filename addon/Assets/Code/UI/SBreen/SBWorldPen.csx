/// <summary>
/// Lines in the world as thick as the UI around them. The engine draws one screen pixel at any resolution, which at 4K is
/// half of what it is at 1080p, so this lays as many side by side as the UI is scaled. Call <see cref="Begin"/> each frame.
/// </summary>
public sealed class SBWorldPen
{
	Scene _scene;
	Vector3 _eye, _dir;
	int _count = 1;
	// World units one screen pixel covers, for each unit of depth
	float _pixel;

	public void Begin( Scene scene, CameraComponent camera )
	{
		_scene = scene;
		_eye = camera.WorldPosition;
		_dir = camera.WorldRotation.Forward;
		_count = Math.Max( 1, (int)MathF.Round( Screen.Height / 1080f ) );
		if ( _count == 1 ) return;
		var ahead = _eye + _dir * 100f;
		var across = camera.PointToScreenPixels( ahead + camera.WorldRotation.Right ) - camera.PointToScreenPixels( ahead );
		_pixel = 0.01f / MathF.Max( across.Length, 0.001f );
	}

	float Pixel( Vector3 p ) => Vector3.Dot( p - _eye, _dir ) * _pixel;

	public void Line( Vector3 a, Vector3 b, Color color )
	{
		_scene.DebugOverlay.Line( a, b, color, overlay: true );
		if ( _count == 1 ) return;
		// Square to both the line and the sight line, so the copies lie beside it on screen
		var side = Vector3.Cross( b - a, a - _eye ).Normal;
		for ( int i = 1; i < _count; i++ )
			_scene.DebugOverlay.Line( a + side * (Pixel( a ) * i), b + side * (Pixel( b ) * i), color, overlay: true );
	}

	public void Sphere( Vector3 p, float radius, Color color )
	{
		for ( int i = 0; i < _count; i++ ) _scene.DebugOverlay.Sphere( new Sphere( p, radius + Pixel( p ) * i ), color, overlay: true );
	}
}
