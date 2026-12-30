/// <summary>Low-resolution, near-clipped colour wash behind the full-resolution wire. Repaint only when it changes.</summary>
public sealed class SBShapeSurface : Sandbox.UI.Panel
{
	Bitmap _bitmap;
	Texture _texture;
	Vector3[] _face = new Vector3[SBGeometry.MaxPoints];
	Vector2[] _clipped = new Vector2[SBGeometry.MaxPoints * 2];
	Dictionary<int, Vector2[]> _sizes = new Dictionary<int, Vector2[]>();
	CameraComponent _eye;
	Vector3 _from, _forward;
	Rotation _rotation;
	float _fov;
	int _revision = -1, _hot;
	float _scale;

	public SBShapeSurface() { AddClass( "shape-surface" ); }

	void Release()
	{
		if ( _texture is not null ) _texture.Dispose();
		if ( _bitmap is not null ) _bitmap.Dispose();
		_texture = null;
		_bitmap = null;
	}

	public override void OnDeleted()
	{
		Release();
		base.OnDeleted();
	}

	public void Paint( CameraComponent camera, SBShapeTools tools, int hot )
	{
		var d = tools.Draft;
		var visible = d.Closed && d.Kind != "sphere";
		SetClass( "hidden", !visible );
		if ( !visible || Screen.Width < 1 || Screen.Height < 1 ) return;
		var width = 480;
		var height = (int)Math.Clamp( MathF.Round( Screen.Height * width / Screen.Width ), 1f, 768f );
		if ( _bitmap is not null && _bitmap.Height != height ) Release();
		if ( _bitmap is not null && _revision == tools.Revision && _hot == hot && _from == camera.WorldPosition && _rotation == camera.WorldRotation && _fov == camera.FieldOfView ) return;
		_eye = camera;
		_from = camera.WorldPosition;
		_rotation = camera.WorldRotation;
		_forward = _rotation.Forward;
		_fov = camera.FieldOfView;
		_hot = hot;
		_revision = tools.Revision;
		_scale = width / (float)Screen.Width;
		_bitmap ??= new Bitmap( width, height, false );
		_bitmap.Clear( Color.Transparent );
		for ( int i = 0; i < d.Count; i++ )
		{
			var a = d.Points[i];
			var b = d.Points[(i + 1) % d.Count];
			_face[0] = a.WithZ( d.Floor );
			_face[1] = b.WithZ( d.Floor );
			_face[2] = b.WithZ( d.Ceiling );
			_face[3] = a.WithZ( d.Ceiling );
			Polygon( 4, d.Tint, hot == SBShapeDraft.Face + i );
		}
		for ( int i = 0; i < d.Count; i++ ) _face[i] = d.Points[i].WithZ( d.Floor );
		Polygon( d.Count, d.Tint, hot == SBShapeDraft.Lower );
		for ( int i = 0; i < d.Count; i++ ) _face[i] = d.Points[i].WithZ( d.Ceiling );
		Polygon( d.Count, d.Tint, hot == SBShapeDraft.Upper );
		if ( _texture is null )
		{
			_texture = _bitmap.ToTexture( false );
			Style.BackgroundImage = _texture;
		}
		else _texture.Update( _bitmap );
	}

	// The shorter overload holds a corner outside the view to the screen's edge, which bends every side that leads to it
	Vector2 Project( Vector3 p ) => _eye.PointToScreenPixels( p, out var behind ) * _scale;

	void Polygon( int count, Color tint, bool active )
	{
		var n = 0;
		var a = _face[count - 1];
		var z = Vector3.Dot( a - _from, _forward ) - 1f;
		for ( int i = 0; i < count; i++ )
		{
			var b = _face[i];
			var depth = Vector3.Dot( b - _from, _forward ) - 1f;
			if ( (z >= 0f) != (depth >= 0f) ) _clipped[n++] = Project( a + (b - a) * (z / (z - depth)) );
			if ( depth >= 0f ) _clipped[n++] = Project( b );
			a = b;
			z = depth;
		}
		if ( n < 3 ) return;
		if ( !_sizes.ContainsKey( n ) ) _sizes[n] = new Vector2[n];
		var p = _sizes[n];
		for ( int i = 0; i < n; i++ ) p[i] = _clipped[i];
		_bitmap.SetFill( active ? Color.White.WithAlpha( 0.23f ) : tint.WithAlpha( 0.09f ) );
		_bitmap.DrawPolygon( p );
	}
}
