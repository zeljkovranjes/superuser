/// <summary>
/// The map is a shaded relief of static collision, not a capture of the player's scene. The same rays pick
/// corners and render the map. Draw a coarse pass first, then resolve detail along slopes and silhouettes.
/// No trace, bitmap upload or geometry pass is needed when the image has settled.
/// </summary>
public sealed class SuperuserAreaAtlasRelief
{
	const int Side = 320;
	const int Preview = 16;
	const int Tile = 4;
	const int Columns = Side / Tile;
	const long SliceTicks = 16000;
	Sandbox.UI.Panel _image;
	Bitmap _bitmap;
	Texture _texture;
	SuperuserAreaAtlasView _view;
	int _width, _height;
	int _step, _x, _y;
	Vector3 _from, _across, _down, _ray;
	float _low, _heightRange, _pixel;
	Vector2 _corner;
	float _begin, _publish;
	bool _pending;
	public bool Refining => _step != 0 && RealTime.Now > _begin + 0.18f;
	// Camera of the last uploaded image. Translate/scale it immediately during pan and zoom.
	Vector3 _anchor, _direction;
	float _worldWidth, _worldHeight;
	float[] _heights = new float[Columns * Columns];
	Vector3[] _samples = new Vector3[(Side / Preview) * (Side / Preview)];
	int _sampleCount;
	Color _base = new Color( 0.083f, 0.091f, 0.108f );

	public SuperuserAreaAtlasRelief( Sandbox.UI.Panel image, SuperuserAreaAtlasView view )
	{
		_image = image;
		_view = view;
	}

	public void Release()
	{
		// Children have already lost their styles when the atlas receives OnDeleted.
		if ( _image.IsValid ) _image.Style.BackgroundImage = null;
		if ( _texture is not null ) _texture.Dispose();
		if ( _bitmap is not null ) _bitmap.Dispose();
		_texture = null;
		_bitmap = null;
		_sampleCount = 0;
		_pending = false;
		_step = 0;
	}

	public void Request()
	{
		_step = 0;
		_pending = true;
		_begin = RealTime.Now + (_texture is null ? 0f : 0.1f);
		Position();
	}

	void Position()
	{
		var visible = _texture is not null && _direction == _view.Towards;
		_image.SetClass( "hidden", !visible );
		if ( !visible ) return;
		var at = _view.Project( _anchor );
		_image.Style.Left = Sandbox.UI.Length.Pixels( at.x );
		_image.Style.Top = Sandbox.UI.Length.Pixels( at.y );
		_image.Style.Width = Sandbox.UI.Length.Pixels( _worldWidth / _view.Units );
		_image.Style.Height = Sandbox.UI.Length.Pixels( _worldHeight / _view.Units );
	}

	// While turning, reproject a sparse sample of the previous view instead of stretching a stale image.
	public void PreviewPoints( Bitmap ink )
	{
		if ( _direction == _view.Towards ) return;
		ink.SetFill( new Color( 0.66f, 0.72f, 0.79f, 0.46f ) );
		for ( int i = 0; i < _sampleCount; i++ ) ink.DrawCircle( _view.Project( _samples[i] ), 1.5f );
	}

	void Begin()
	{
		_pending = false;
		var box = _view.Bounds;
		var extent = _view.Span( box.Size ) * (0.5f / _view.Units);
		var at = _view.Project( box.Center );
		var left = MathF.Max( 0f, at.x - extent.x );
		var top = MathF.Max( 0f, at.y - extent.y );
		var w = MathF.Min( _view.Size.x, at.x + extent.x ) - left;
		var h = MathF.Min( _view.Size.y, at.y + extent.y ) - top;
		if ( w <= 0f || h <= 0f ) return;
		// Cap both the GPU texture and the number of rays regardless of monitor or window size.
		_pixel = MathF.Max( 1f, MathF.Max( w, h ) / Side );
		_width = Math.Min( Side, (int)MathF.Ceiling( w / (_pixel * Preview) ) * Preview );
		_height = Math.Min( Side, (int)MathF.Ceiling( h / (_pixel * Preview) ) * Preview );
		if ( _bitmap is null || _bitmap.Width != _width || _bitmap.Height != _height )
		{
			if ( _bitmap is not null ) _bitmap.Dispose();
			_bitmap = new Bitmap( _width, _height, false );
			_bitmap.SetAntialias( false );
		}
		_corner = new Vector2( left, top );
		_low = box.Mins.z;
		_heightRange = MathF.Max( 64f, box.Size.z );
		_across = _view.Right * (_pixel * _view.Units);
		_down = _view.Up * (-_pixel * _view.Units);
		_ray = _view.RaySpan;
		_sampleCount = 0;
		Pass( Preview );
	}

	void Pass( int step )
	{
		_x = 0;
		_y = 0;
		_step = step;
		var half = _pixel * step * 0.5f;
		_from = _view.Origin( _corner + new Vector2( half, half ) );
	}

	// A tile with identical heights on all four sides is a horizontal plane (or empty space).
	bool Flat( int index )
	{
		if ( _x == 0 || _y == 0 || _x + Tile >= _width || _y + Tile >= _height ) return false;
		var z = _heights[index];
		return _heights[index - 1] == z && _heights[index + 1] == z && _heights[index - Columns] == z && _heights[index + Columns] == z;
	}

	void Sample( int x, int y, int index )
	{
		var start = _from + _across * x + _down * y;
		var hit = _view.StaticTrace.Ray( start, start + _ray ).Run();
		var shade = _base;
		var z = -1f;
		if ( hit.Hit && !hit.StartedSolid )
		{
			var point = hit.EndPosition;
			if ( _step == Preview )
			{
				_samples[_sampleCount] = point;
				_sampleCount++;
			}
			z = MathF.Round( point.z - _low );
			var normal = hit.Normal;
			var light = Math.Clamp( normal.z * 0.72f - normal.x * 0.44f + normal.y * 0.53f, -0.4f, 1f );
			var tone = 0.18f + light * 0.16f + 0.26f * Math.Clamp( z / _heightRange, 0f, 1f );
			// A narrow relief edge where an adjacent surface rises or drops away.
			if ( _step == 1 )
			{
				var next = _heights[index];
				if ( x == _x && x > 0 ) next = _heights[index - 1];
				if ( y == _y && y > 0 ) next = _heights[index - Columns];
				tone += Math.Clamp( (z - next) / 256f, -0.1f, 0.12f );
			}
			shade = new Color( tone * 0.84f, tone * 0.96f, tone * 1.08f );
		}
		if ( _step == Tile ) _heights[index] = z;
		if ( _step == 1 ) _bitmap.SetPixel( x, y, shade );
		else
		{
			_bitmap.SetFill( shade );
			_bitmap.DrawRect( new Rect( x, y, _step, _step ) );
		}
	}

	void Upload()
	{
		if ( _texture is null || _texture.Width != _width || _texture.Height != _height )
		{
			var old = _texture;
			_texture = _bitmap.ToTexture( false );
			_image.Style.BackgroundImage = _texture;
			if ( old is not null ) old.Dispose();
		}
		else _texture.Update( _bitmap );
		if ( _step == Preview )
		{
			_anchor = _view.Origin( _corner );
			_direction = _view.Towards;
			_worldWidth = _width * _pixel * _view.Units;
			_worldHeight = _height * _pixel * _view.Units;
			Position();
		}
		_publish = RealTime.Now + 0.12f;
	}

	// True when a new projection replaces the sparse turning preview.
	public bool Advance()
	{
		if ( _pending && RealTime.Now >= _begin ) Begin();
		if ( _step == 0 ) return false;
		var deadline = DateTime.UtcNow.Ticks + SliceTicks;
		var stride = Math.Max( Tile, _step );
		for ( int batch = 0; batch < 384; batch++ )
		{
			var index = (_y / Tile) * Columns + _x / Tile;
			if ( _step > 1 ) Sample( _x, _y, index );
			else if ( !Flat( index ) )
			{
				for ( int y = _y; y < _y + Tile; y++ )
					for ( int x = _x; x < _x + Tile; x++ ) Sample( x, y, index );
				batch += 15;
			}
			_x += stride;
			if ( _x >= _width )
			{
				_x = 0;
				_y += stride;
			}
			if ( _y >= _height )
			{
				var preview = _step == Preview;
				Upload();
				if ( _step == 1 ) _step = 0;
				else Pass( preview ? Tile : 1 );
				return preview;
			}
			if ( DateTime.UtcNow.Ticks >= deadline ) break;
		}
		if ( _step != Preview && RealTime.Now >= _publish ) Upload();
		return false;
	}
}
