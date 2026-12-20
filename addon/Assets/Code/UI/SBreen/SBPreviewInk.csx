/// <summary>Project onto a bounded transparent canvas above the private scene, never the game debug overlay.</summary>
public sealed class SBPreviewInk : Sandbox.UI.Panel
{
	Bitmap _ink;
	Texture _texture;
	CameraComponent _camera;
	Vector2 _size;
	List<Sandbox.UI.Label> _labels = new List<Sandbox.UI.Label>();
	int _shown, _lines;
	float[] _dash = new float[2];

	public static Color Ink( string text ) => (text.Length == 7 || text.Length == 9) && text[0] == '#' ? Color.Parse( text ) ?? Color.White : Color.White;

	public void Present( CameraComponent camera, List<SBPreviewDraw> draws )
	{
		var size = Parent.Box.Rect.Size;
		if ( size.x < 2f || size.y < 2f ) return;
		_camera = camera;
		_camera.CustomSize = size;
		bool paint = false;
		_shown = 0;
		_lines = 0;
		foreach ( var draw in draws )
		{
			if ( _lines > 4096 ) break;
			switch ( draw.Name )
			{
				case "preview.dot": case "preview.text": case "preview.line": case "preview.beam":
				case "preview.box": case "preview.curve": case "preview.ring":
					var point = draw.Point( 0 );
					if ( point is null ) break;
					if ( !paint ) { Begin( size ); paint = true; }
					Primitive( draw, SBMotion.Vector( point ) );
					break;
			}
		}
		SetClass( "hidden", !paint );
		if ( !paint ) return;
		for ( int i = _shown; i < _labels.Count; i++ ) _labels[i].AddClass( "hidden" );
		if ( _texture is null )
		{
			_texture = _ink.ToTexture( false );
			Style.BackgroundImage = _texture;
		}
		else _texture.Update( _ink );
	}

	// A plain 3D surface needs no CPU bitmap clear or full-frame texture upload.
	void Begin( Vector2 size )
	{
		var ratio = MathF.Min( 1f, MathF.Min( 1440f / size.x, 900f / size.y ) );
		var pixels = new Vector2( MathF.Ceiling( size.x * ratio ), MathF.Ceiling( size.y * ratio ) );
		if ( _ink is null || pixels != _size )
		{
			Release();
			_size = pixels;
			_ink = new Bitmap( (int)pixels.x, (int)pixels.y, false );
		}
		_ink.Clear( Color.Transparent );
	}

	float Depth( Vector3 point ) => Vector3.Dot( point - _camera.WorldPosition, _camera.WorldRotation.Forward ) - _camera.ZNear;
	Vector2 Project( Vector3 point ) => _camera.PointToScreenNormal( point ) * _size;

	// Clip before passing a dashed stroke to the bitmap. Otherwise a line near the eye can project millions of dashes.
	void Line( Vector3 a, Vector3 b )
	{
		_lines++;
		var da = Depth( a );
		var db = Depth( b );
		if ( da < 0f && db < 0f ) return;
		if ( da < 0f ) a += (b - a) * (da / (da - db));
		else if ( db < 0f ) b += (a - b) * (db / (db - da));
		var start = Project( a );
		var end = Project( b );
		var delta = end - start;
		var low = 0f;
		var high = 1f;
		if ( delta.x != 0f )
		{
			var left = (-16f - start.x) / delta.x;
			var right = (_size.x + 16f - start.x) / delta.x;
			low = MathF.Max( low, MathF.Min( left, right ) );
			high = MathF.Min( high, MathF.Max( left, right ) );
		}
		if ( delta.y != 0f )
		{
			var top = (-16f - start.y) / delta.y;
			var bottom = (_size.y + 16f - start.y) / delta.y;
			low = MathF.Max( low, MathF.Min( top, bottom ) );
			high = MathF.Min( high, MathF.Max( top, bottom ) );
		}
		if ( low <= high ) _ink.DrawLine( start + delta * low, start + delta * high );
	}

	void Primitive( SBPreviewDraw draw, Vector3 a )
	{
		if ( draw.Name == "preview.dot" || draw.Name == "preview.text" )
		{
			if ( Depth( a ) < 0f ) return;
			var point = Project( a );
			if ( point.x < 0 || point.x > _size.x || point.y < 0 || point.y > _size.y ) return;
			if ( draw.Name == "preview.dot" )
			{
				_ink.SetFill( Ink( draw.Text( 2 ) ) );
				_ink.DrawCircle( point, Math.Clamp( draw.Float( 1 ), 0.5f, 64f ) );
				return;
			}
			if ( _shown >= 64 ) return;
			if ( _shown == _labels.Count ) _labels.Add( SBPreviewControl.Literal( this, "preview-tag" ) );
			var label = _labels[_shown++];
			label.RemoveClass( "hidden" );
			label.Text = draw.Label( 1 );
			label.Style.FontColor = Ink( draw.Text( 2 ) );
			label.Style.Left = Sandbox.UI.Length.Percent( 100f * point.x / _size.x );
			label.Style.Top = Sandbox.UI.Length.Percent( 100f * point.y / _size.y );
			return;
		}
		if ( draw.Name == "preview.ring" )
		{
			_ink.SetPen( Ink( draw.Text( 2 ) ), Math.Clamp( draw.Float( 3, 2f ), 0.5f, 16f ) );
			var radius = Math.Clamp( draw.Float( 1 ), 0f, 65536f );
			var previous = a + Vector3.Forward * radius;
			for ( int i = 1; i <= 36; i++ )
			{
				var next = a + Rotation.FromYaw( i * 10f ).Forward * radius;
				Line( previous, next );
				previous = next;
			}
			return;
		}
		var second = draw.Point( 1 );
		if ( second is null ) return;
		var b = SBMotion.Vector( second );
		if ( draw.Name == "preview.box" || draw.Name == "preview.curve" )
		{
			var third = draw.Point( 2 );
			if ( third is null ) return;
			var c = SBMotion.Vector( third );
			if ( draw.Name == "preview.box" ) { Bounds( draw, a, b, c ); return; }
			_ink.SetPen( Ink( draw.Text( 3 ) ), Math.Clamp( draw.Float( 4, 2f ), 0.5f, 16f ) );
			var previous = a;
			for ( int i = 1; i <= 24; i++ )
			{
				var t = i / 24f;
				var u = 1f - t;
				var next = a * (u * u) + b * (2f * u * t) + c * (t * t);
				Line( previous, next );
				previous = next;
			}
			return;
		}
		var color = Ink( draw.Text( 2 ) );
		var width = Math.Clamp( draw.Float( 3, 2f ), 0.5f, 16f );
		if ( draw.Name == "preview.beam" )
		{
			_ink.SetPen( color.WithAlpha( color.a * 0.32f ), width * 2f );
			Line( a, b );
		}
		if ( draw.Float( 4 ) > 0f )
		{
			_dash[0] = Math.Clamp( draw.Float( 4 ), 2f, 256f );
			_dash[1] = _dash[0];
			_ink.SetDashedPen( color, width, _dash );
		}
		else _ink.SetPen( color, width );
		Line( a, b );
	}

	void Bounds( SBPreviewDraw draw, Vector3 origin, Vector3 min, Vector3 max )
	{
		var angles = draw.Point( 3 );
		var scale = SBPreviewModels.Scale( draw, 5 );
		if ( angles is null || scale == Vector3.Zero ) return;
		var rot = new Angles( (float)angles.X( 0 ), (float)angles.Y( 0 ), (float)angles.Z( 0 ) ).ToRotation();
		var corner = origin + (min * scale) * rot;
		var span = (max - min) * scale;
		var x = rot.Forward * span.x;
		var y = rot.Left * span.y;
		var z = rot.Up * span.z;
		_ink.SetPen( Ink( draw.Text( 4 ) ), 1.5f );
		for ( int i = 0; i <= 1; i++ )
		{
			var p = corner + z * i;
			Line( p, p + x );
			Line( p, p + y );
			Line( p + x, p + x + y );
			Line( p + y, p + x + y );
			var q = corner + x * i;
			Line( q, q + z );
			Line( q + y, q + y + z );
		}
	}

	void Release()
	{
		Style.BackgroundImage = null;
		if ( _texture is not null ) _texture.Dispose();
		if ( _ink is not null ) _ink.Dispose();
		_texture = null;
		_ink = null;
	}

	public override void OnDeleted()
	{
		Release();
		base.OnDeleted();
	}
}
