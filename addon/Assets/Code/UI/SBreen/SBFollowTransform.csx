/// <summary>The engine exposes CSS transforms but not PanelTransform.AddMatrix3D to scripts. Cache each
/// elementary transform across the module instead of constructing a new matrix string as the camera moves.</summary>
public sealed class SBFollowTransform
{
	SBFollowStyles _cache;
	int _zoom = 256, _first, _height = 256, _last;
	Sandbox.UI.Panel _a, _b, _c;
	public bool EdgeOn => _height == 0;
	public bool Default => _zoom == 256 && _height == 256 && _first == 0 && _last == 0;

	public SBFollowTransform( SBFollowStyles cache ) { _cache = cache; }

	static Sandbox.UI.Panel Layer( Sandbox.UI.Panel parent )
	{
		var panel = parent.AddChild<Sandbox.UI.Panel>();
		panel.Style.PointerEvents = PointerEvents.None;
		panel.Style.TransformOriginX = Length.Pixels( 0 );
		panel.Style.TransformOriginY = Length.Pixels( 0 );
		return panel;
	}

	public void Apply( SBGuiMount mount, float scale, bool fixedFacing, Vector3 left, Rotation camera )
	{
		var zoom = (int)MathF.Round( scale * 256f );
		if ( zoom != _zoom ) { _zoom = zoom; _cache.Change( mount.Parent, "scale", 0, zoom, 256 ); }
		if ( !fixedFacing && _a is null ) return;
		if ( _a is null )
		{
			if ( !mount.View.IsValid() ) return;
			_a = Layer( mount.Parent );
			_b = Layer( _a );
			_c = Layer( _b );
			mount.View.Parent = _c;
		}
		var first = 0;
		var height = 256;
		var last = 0;
		if ( fixedFacing )
		{
			// Project the upright plane's right and down axes into camera space. One principal axis
			// retains unit length; rotate, foreshorten the other by the signed area, and rotate back.
			var horizontal = left.WithZ( 0f ).Normal;
			var a = Vector3.Dot( horizontal, camera.Right );
			var b = -camera.Right.z;
			var c = -Vector3.Dot( horizontal, camera.Up );
			var d = camera.Up.z;
			var sum = MathF.Atan2( c - b, a + d );
			var difference = MathF.Atan2( c + b, a - d );
			first = (int)MathF.Round( (sum - difference) * (360f / MathF.PI) );
			last = (int)MathF.Round( (sum + difference) * (360f / MathF.PI) );
			height = (int)MathF.Round( (a * d - b * c) * 256f );
		}
		if ( _first != first ) { _first = first; _cache.Change( _a, "rotate", 3000, first, 4 ); }
		if ( _height != height )
		{
			// Edge-on has no drawable area; don't submit a singular transform to the panel input system.
			if ( _height == 0 || height == 0 ) _b.Style.Display = height == 0 ? DisplayMode.None : DisplayMode.Flex;
			_height = height;
			if ( height != 0 ) _cache.Change( _b, "scaleY", 5000, height, 256 );
		}
		if ( _last != last ) { _last = last; _cache.Change( _c, "rotate", 3000, last, 4 ); }
	}
}
