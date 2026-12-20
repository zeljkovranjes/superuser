/// <summary>
/// Only the exposed end of Home's banner. The addon cannot read the standalone renderer settings;
/// level of detail follows actual screen coverage and frame time, never camera or scene quality overrides.
/// </summary>
public sealed class SuperuserHomeAurora : Sandbox.UI.Panel
{
	const string ShaderPath = "shaders/superuser/aurora.shader";
	ComputeShader _shader;
	Texture _image;
	SuperuserAuroraPalette _palette;
	int _appliedSeed = -1;
	float _next;
	float _phase;
	float _frameSeconds = 0.016f;
	bool _still;
	bool _unavailable;

	public SuperuserHomeAurora()
	{
		AddClass( "home-aurora" );
	}

	// Called by the section's update, never from the render thread or while prewarming.
	public void Illuminate()
	{
		if ( _unavailable || !IsVisible || Box.Rect.Width < 1f || Box.Rect.Height < 1f ) return;
		_frameSeconds += (MathF.Min( RealTime.Delta, 0.1f ) - _frameSeconds) * 0.08f;
		if ( RealTime.Now < _next ) return;
		_next = RealTime.Now + 0.05f;
		var still = Box.Rect.Width < 300f || _frameSeconds > (_still ? 0.023f : 0.033f);
		var at = Parent;
		for ( int i = 0; at is not null && i < SuperuserUiLimits.MostDepth; i++ )
		{
			if ( at is SuperuserWindow window && (window.IsMinimised || window.Dragging || window.HasClass( "passive" )) ) return;
			if ( at is SuperuserMenuRoot root )
			{
				if ( !root.IsOpen ) return;
				still = still || root.HasClass( "reduce-motion" );
				break;
			}
			at = at.Parent;
		}
		if ( _palette is null ) _palette = SuperuserUiSystem.Current().Aurora;
		if ( still && _still && _image is not null && _appliedSeed == _palette.Seed ) return;
		_still = still;
		if ( _image is null )
		{
			// Editor-hosted clients may have scripts but no mounted Workshop assets.
			if ( !FileSystem.Mounted.FileExists( ShaderPath + "_c" ) )
			{
				_unavailable = true;
				return;
			}
			_shader = new ComputeShader( ShaderPath );
			_image = Texture.Create( 512, 144 ).WithUAVBinding().Finish();
			_shader.Attributes.Set( "RibbonOut", _image, 0 );
			Style.BackgroundImage = _image;
		}
		if ( _appliedSeed != _palette.Seed )
		{
			SetTint( "RibbonLeft", _palette.Left );
			SetTint( "RibbonMiddle", _palette.Middle );
			SetTint( "RibbonRight", _palette.Right );
			_appliedSeed = _palette.Seed;
		}
		var x = MousePosition.x / Box.Rect.Width;
		var y = MousePosition.y / Box.Rect.Height;
		var hovered = !still && Parent.HasHovered && x > 0f && x < 1f && y > 0f && y < 1f;
		if ( !still ) _phase += 0.008f;
		_shader.Attributes.Set( "RibbonView", new Vector4( _image.Width, _image.Height, _phase, still ? 0f : 1f ) );
		_shader.Attributes.Set( "RibbonPointer", new Vector4( x, y, hovered ? 1f : 0f, _palette.Pattern ) );
		_shader.Dispatch( _image.Width, _image.Height, 1 );
	}

	// The texture is display-encoded, so send raw RGB rather than linearising a Color attribute.
	void SetTint( string name, Color tint )
	{
		_shader.Attributes.Set( name, new Vector4( tint.r, tint.g, tint.b, 1f ) );
	}

	public override void OnDeleted()
	{
		_shader = null;
		if ( _image is not null ) _image.Dispose();
		_image = null;
		base.OnDeleted();
	}
}
