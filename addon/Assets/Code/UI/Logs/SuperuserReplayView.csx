/// <summary>
/// A private, disabled camera renders the current map on demand. Draw evidence over that texture only,
/// never into the world's shared debug overlay or the player's camera.
/// </summary>
public sealed class SuperuserReplayView : Sandbox.UI.Panel
{
	SuperuserReplayClip _clip;
	List<SuperuserReplayParticipant> _cast = new List<SuperuserReplayParticipant>();
	int _focus;
	bool _wire;
	public SuperuserReplayParticipant Following => _cast[_cast[_focus].Visible ? _focus : 0];
	Color _accent;
	Sandbox.UI.Panel _world;
	CameraComponent _camera;
	Texture _target;
	Sandbox.UI.Panel _lines;
	Bitmap _ink;
	Texture _texture;
	SceneTrace _walls;
	float _yaw;
	float _pitch = 22f;
	Vector2 _pointer;
	bool _dragging;
	Vector2 _size;
	Vector2 _pixels;
	float _drawn = -1f;
	Vector3 _eye;
	Vector3 _forward;

	public SuperuserReplayView( Scene scene, SuperuserReplayClip clip )
	{
		_clip = clip;
		_accent = SuperuserUiSystem.Current().Aurora.Accent;
		_yaw = clip.View.yaw + 38f;
		AddClass( "replay-view" );
		AcceptsFocus = true;
		_walls = scene.Trace.IgnoreDynamic().IgnoreKeyframed().WithoutTags( "player", "playercontroller", "playerclip", "trigger", "ragdoll", "npc", "weapon" );
		_world = AddChild<Sandbox.UI.Panel>( "replay-world" );
		var holder = scene.CreateObject( false );
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
		_camera = holder.Components.Create<CameraComponent>();
		_camera.IsMainCamera = false;
		_camera.RenderExcludeTags = new TagSet( new string[] { "ui", "firstperson", "viewmodel", "player", "playercontroller", "ragdoll" } );
		_camera.FieldOfView = 76f;
		_camera.ZNear = 2f;
		_camera.ZFar = 32768f;
		_lines = AddChild<Sandbox.UI.Panel>( "replay-lines" );
		_cast.Add( new SuperuserReplayParticipant( scene, clip, this, true ) );
		foreach ( var other in clip.Others ) _cast.Add( new SuperuserReplayParticipant( scene, other, this, false ) );
	}

	public void Follow( int index )
	{
		if ( index < 0 || index >= _cast.Count ) return;
		_focus = index;
		_drawn = -1f;
	}

	public void Wire( bool enabled )
	{
		_wire = enabled;
		_drawn = -1f;
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		Focus();
		_dragging = true;
		_pointer = MousePosition;
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( e.MouseButton == MouseButtons.Left ) _dragging = false;
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		var key = e.Button.ToLowerInvariant();
		if ( key == "left" || key == "right" || key == "up" || key == "down" )
		{
			e.StopPropagation = true;
			Orbit( key == "left" ? 10f : key == "right" ? -10f : 0f, key == "up" ? 5f : key == "down" ? -5f : 0f );
			return;
		}
		base.OnButtonTyped( e );
	}

	void Orbit( float yaw, float pitch )
	{
		_yaw = (_yaw + yaw) % 360f;
		_pitch = Math.Clamp( _pitch + pitch, 3f, 85f );
		_drawn = -1f;
	}

	// Called after the owner's access check. Freeze both the world and evidence while paused, until a seek or orbit.
	public void Present()
	{
		if ( _dragging && !HasFocus ) _dragging = false;
		if ( _dragging && MousePosition != _pointer )
		{
			var delta = (MousePosition - _pointer) * ScaleFromScreen;
			_pointer = MousePosition;
			Orbit( -delta.x * 0.35f, delta.y * 0.25f );
		}
		var size = Box.Rect.Size;
		if ( size.x < 2f || size.y < 2f || (_drawn == _clip.Time && size == _size) ) return;
		var angles = new Angles( _pitch, _yaw, 0f );
		_forward = angles.Forward;
		foreach ( var person in _cast ) person.Seek( _clip.Time );
		var focus = Following.Clip;
		var centre = focus.Position + Vector3.Up * 35f;
		var distance = MathF.Max( 180f, 96f * size.x / size.y );
		// Frame both ends of a grab, or the player and the nearest recorded victim.
		var point = centre;
		if ( focus.Props.Holding ) point = focus.Props.Point;
		else if ( focus == _clip )
		{
			var best = 1024f;
			foreach ( var other in _cast )
			{
				if ( !other.Visible || !other.Clip.Victim ) continue;
				var span = (other.Clip.Position - focus.Position).Length;
				if ( span >= best ) continue;
				best = span;
				point = other.Clip.Position + Vector3.Up * 35f;
			}
		}
		var spanToPoint = point - centre;
		if ( spanToPoint.Length > 0.1f )
		{
			centre += spanToPoint * 0.5f;
			distance += MathF.Min( 1100f, spanToPoint.Length * 0.8f );
		}
		var wall = _walls.Ray( centre, centre - _forward * distance ).Radius( 4f ).Run();
		if ( wall.Hit && !wall.StartedSolid ) distance = MathF.Max( 64f, (wall.EndPosition - centre).Length );
		_eye = centre - _forward * distance;
		if ( size != _size ) Resize( size );
		_camera.WorldPosition = _eye;
		_camera.WorldRotation = angles.ToRotation();
		try
		{
			foreach ( var person in _cast ) person.Present();
			_camera.RenderToTexture( _target );
		}
		finally
		{
			foreach ( var person in _cast ) person.Hide();
		}
		_drawn = _clip.Time;
		_ink.Clear( Color.Transparent );
		Trail();
		foreach ( var person in _cast )
		{
			if ( !person.Visible ) continue;
			Identify( person );
			if ( _wire || !person.Actor.BodyRendered ) Ghost( person.Clip, person.Tint );
			Equipment( person );
			Shots( person.Clip );
		}
		Aim( focus );
		if ( _texture is null )
		{
			_texture = _ink.ToTexture( false );
			_lines.Style.BackgroundImage = _texture;
		}
		else _texture.Update( _ink );
	}

	void Resize( Vector2 size )
	{
		Release();
		_size = size;
		var scale = MathF.Min( 1f, MathF.Min( 1280f / size.x, 900f / size.y ) );
		_ink = new Bitmap( (int)MathF.Ceiling( size.x * scale ), (int)MathF.Ceiling( size.y * scale ), false );
		_pixels = new Vector2( _ink.Width, _ink.Height );
		_target = Texture.CreateRenderTarget( "SuperuserReplay", ImageFormat.RGBA8888, _pixels );
		_camera.CustomSize = _pixels;
		_world.Style.BackgroundImage = _target;
	}

	void Release()
	{
		if ( _lines.IsValid ) _lines.Style.BackgroundImage = null;
		if ( _world.IsValid ) _world.Style.BackgroundImage = null;
		if ( _target is not null ) _target.Dispose();
		_target = null;
		if ( _texture is not null ) _texture.Dispose();
		if ( _ink is not null ) _ink.Dispose();
		_texture = null;
		_ink = null;
	}

	public override void OnDeleted()
	{
		Release();
		foreach ( var person in _cast ) person.Release();
		if ( _camera.IsValid() ) _camera.GameObject.Destroy();
		base.OnDeleted();
	}

	Vector2 Project( Vector3 point ) => _camera.PointToScreenNormal( point ) * _pixels;

	float Depth( Vector3 point )
	{
		var d = point - _eye;
		return d.x * _forward.x + d.y * _forward.y + d.z * _forward.z - 2f;
	}

	// Clip in world space first. A pellet ending behind the camera shouldn't reverse across the screen.
	void Line( Vector3 a, Vector3 b )
	{
		var da = Depth( a );
		var db = Depth( b );
		if ( da < 0f && db < 0f ) return;
		if ( da < 0f ) a = a + (b - a) * (da / (da - db));
		else if ( db < 0f ) b = b + (a - b) * (db / (db - da));
		_ink.DrawLine( Project( a ), Project( b ) );
	}

	void Trail()
	{
		var feet = _clip.Positions;
		var offset = Vector3.Up * 2f;
		_ink.SetPen( _accent.WithAlpha( 0.78f ), 2.5f );
		for ( int i = 1; i <= _clip.Frame; i++ )
			if ( (_clip.Flags[i - 1] & 4) == 0 ) Line( feet[i - 1] + offset, feet[i] + offset );
		Line( feet[_clip.Frame] + offset, _clip.Position + offset );
		if ( (_clip.Flags[_clip.Frame] & 4) != 0 ) return;
		// The velocity line covers a tenth of a second at the recorded speed.
		var start = _clip.Position + offset;
		_ink.SetPen( Color.White, 2f );
		Line( start, start + _clip.Velocities[_clip.Frame] * 0.1f );
	}

	static float EyeHeight( int flags ) => (flags & 4) != 0 ? 10f : (flags & 1) != 0 ? 42f : 64f;

	void Identify( SuperuserReplayParticipant person )
	{
		var clip = person.Clip;
		var low = clip.Position;
		var high = low + Vector3.Up * (EyeHeight( clip.Flags[clip.Frame] ) + 10f);
		if ( Depth( low ) < 2f || Depth( high ) < 2f ) { person.Label.AddClass( "hidden" ); return; }
		var a = Project( low );
		var b = Project( high );
		var x = (a.x + b.x) * 0.5f;
		var y = MathF.Min( a.y, b.y ) - 5f;
		if ( x < 0f || x > _pixels.x || y > _pixels.y || a.y < 0f ) { person.Label.AddClass( "hidden" ); return; }
		person.Label.RemoveClass( "hidden" );
		person.Label.Style.Left = Sandbox.UI.Length.Percent( 100f * x / _pixels.x );
		person.Label.Style.Top = Sandbox.UI.Length.Percent( 100f * y / _pixels.y );
		var width = Math.Clamp( MathF.Abs( a.y - b.y ) * 0.27f, 10f, 180f );
		for ( int pass = 0; pass < 2; pass++ )
		{
			_ink.SetPen( person.Tint.WithAlpha( pass == 0 ? 0.18f : 0.94f ), pass == 0 ? 6f : 2f );
			for ( int sx = -1; sx <= 1; sx += 2 )
			{
				for ( int sy = -1; sy <= 1; sy += 2 )
				{
					var corner = new Vector2( x + width * sx, sy < 0 ? y : a.y + 4f );
					_ink.DrawLine( corner, corner - new Vector2( sx * 9f, 0f ) );
					_ink.DrawLine( corner, corner - new Vector2( 0f, sy * 11f ) );
				}
			}
		}
	}

	void Equipment( SuperuserReplayParticipant person )
	{
		var clip = person.Clip;
		var gun = clip.Weapon;
		if ( gun.Visible && !person.Actor.WeaponRendered )
		{
			var size = (gun.Maxs - gun.Mins) * gun.Scale * 0.5f;
			var middle = gun.Position + ((gun.Maxs + gun.Mins) * gun.Scale * 0.5f) * gun.Rotation;
			_ink.SetPen( new Color( 1f, 0.72f, 0.31f ), 2f );
			BoxWire( middle, gun.Rotation.Forward * size.x, gun.Rotation.Right * size.y, gun.Rotation.Up * size.z );
		}
		if ( !clip.Props.Holding ) return;
		var start = gun.Visible ? gun.Position : clip.Position + Vector3.Up * (EyeHeight( clip.Flags[clip.Frame] ) - 10f) + clip.View.Forward * 20f;
		var end = clip.Props.Point;
		_ink.SetPen( new Color( 0.2f, 0.74f, 1f, 0.42f ), 7f );
		Line( start, end );
		_ink.SetPen( new Color( 0.68f, 0.94f, 1f ), 2f );
		Line( start, end );
		BoxWire( end, Vector3.Forward * 1.2f, Vector3.Right * 1.2f, Vector3.Up * 1.2f );
	}

	void Ghost( SuperuserReplayClip clip, Color tint )
	{
		var i = clip.Frame;
		var flags = clip.Flags[i];
		var feet = clip.Position;
		var face = clip.View.ToRotation();
		var up = Vector3.Up;
		var forward = new Angles( 0f, clip.View.yaw, 0f ).Forward;
		var side = new Vector3( forward.y, -forward.x, 0f );
		var eyes = feet + up * EyeHeight( flags );
		var dead = (flags & 4) != 0;
		var duck = (flags & 1) != 0;
		var hips = dead ? eyes - forward * 28f : feet + up * (duck ? 17f : 34f);
		var shoulders = dead ? eyes - forward * 10f : eyes - up * 10f;
		var grip = eyes + face.Forward * 21f - up * ((flags & 8) != 0 ? 3f : 10f);
		_ink.SetPen( dead ? Color.White.WithAlpha( 0.72f ) : tint, 2.2f );
		BoxWire( eyes, face.Forward * 5f, face.Right * 5f, face.Up * 6f );
		Line( eyes, shoulders );
		Line( shoulders - side * 10f, shoulders + side * 10f );
		Line( hips - side * 6f, hips + side * 6f );
		for ( int sign = -1; sign <= 1; sign += 2 )
		{
			var right = side * sign;
			var shoulder = shoulders + right * 10f;
			var hip = hips + right * 6f;
			var elbow = (shoulder + grip) * 0.5f + right * 6f - up * 7f;
			var knee = dead ? hip - forward * 17f : feet + right * 6f + up * 17f + forward * (duck ? 13f : 3f);
			var foot = dead ? knee - forward * 16f : feet + right * 8f + forward * (sign * 4f);
			Line( shoulder, elbow );
			Line( elbow, grip );
			Line( shoulder, hip );
			Line( hip, knee );
			Line( knee, foot );
			Line( foot, foot + forward * 5f );
		}
	}

	void Aim( SuperuserReplayClip track )
	{
		var i = track.Frame;
		if ( (track.Flags[i] & 4) != 0 || track.Props.Holding ) return;
		var eyes = track.Position + Vector3.Up * EyeHeight( track.Flags[i] );
		var face = track.View.ToRotation();
		var up = Vector3.Up;
		_ink.SetPen( new Color( 0.48f, 0.76f, 1f ), 2.2f );
		Line( eyes, eyes + face.Forward * 650f );
		// Both rays use the actual sample origins; hold the before/after pair briefly to show sharp turns at 1x.
		for ( int j = i; j > 0 && track.Time - track.Times[j] <= 0.35f; j-- )
		{
			if ( !track.Snaps[j] ) continue;
			var a = track.Positions[j - 1] + up * EyeHeight( track.Flags[j - 1] );
			var b = track.Positions[j] + up * EyeHeight( track.Flags[j] );
			_ink.SetPen( new Color( 0.86f, 0.66f, 1f ), 2f );
			Line( a, a + track.Views[j - 1].Forward * 96f );
			Line( b, b + track.Views[j].Forward * 96f );
			break;
		}
	}

	void BoxWire( Vector3 centre, Vector3 x, Vector3 y, Vector3 z )
	{
		for ( int sign = -1; sign <= 1; sign += 2 )
		{
			var a = centre + x * sign;
			Line( a - y - z, a - y + z );
			Line( a + y - z, a + y + z );
			Line( a - y + z, a + y + z );
			Line( a - y - z, a + y - z );
			var b = centre + y * sign;
			Line( b - x + z, b + x + z );
			Line( b - x - z, b + x - z );
		}
	}

	void Shots( SuperuserReplayClip track )
	{
		for ( int i = track.Shot; i >= 0 && track.Time - track.Shots[i] <= 0.45f; i-- )
		{
			var end = track.Ends[i];
			var hit = track.Hits[i];
			_ink.SetPen( hit ? new Color( 1f, 0.43f, 0.38f ) : new Color( 1f, 0.77f, 0.34f ), 2.5f );
			Line( track.Starts[i], end );
			if ( !hit && track.Time - track.Shots[i] <= 0.10f && Depth( track.Starts[i] ) > 0f )
			{
				var start = Project( track.Starts[i] );
				_ink.SetPen( new Color( 1f, 0.91f, 0.61f ), 4f );
				_ink.DrawLine( start - new Vector2( 6f, 0f ), start + new Vector2( 6f, 0f ) );
				_ink.DrawLine( start - new Vector2( 0f, 6f ), start + new Vector2( 0f, 6f ) );
			}
			if ( !hit || Depth( end ) <= 0f ) continue;
			var point = Project( end );
			_ink.DrawLine( point - new Vector2( 5f, 5f ), point + new Vector2( 5f, 5f ) );
			_ink.DrawLine( point - new Vector2( 5f, -5f ), point + new Vector2( 5f, -5f ) );
		}
	}
}
