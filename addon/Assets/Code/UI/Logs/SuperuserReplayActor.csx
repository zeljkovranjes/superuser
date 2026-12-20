/// <summary>
/// One review subject. Only the replay camera's synchronous draw may run between Present and Hide.
/// Neither model has a GameObject, a controller, physics, networking or animation event listeners.
/// </summary>
public sealed class SuperuserReplayActor
{
	const string Citizen = "models/citizen/citizen.vmdl";
	const int Ducked = 1;
	const int Grounded = 2;
	const int Dead = 4;
	const int Aiming = 8;

	Scene _scene;
	SuperuserReplayClip _clip;
	Color _tint;
	Model _citizen;
	SceneModel _body;
	SceneObject _gun;
	string _gunPath;
	float _posed = -1f;
	int _frame = -1;
	string _stockName;
	string _stockPath;
	string _stockHold;
	Transform _stockOffset;

	// Retain the result of the draw through Hide so the overlay can select its wire fallback.
	public bool BodyRendered { get; private set; }
	public bool WeaponRendered { get; private set; }

	public SuperuserReplayActor( Scene scene, SuperuserReplayClip clip, Color accent )
	{
		_scene = scene;
		_clip = clip;
		_tint = Color.Lerp( Color.White, accent.WithAlpha( 1f ), 0.48f );
		_citizen = SuperuserReplayPropView.LocalModel( Citizen );
	}

	public void Present()
	{
		BodyRendered = false;
		WeaponRendered = false;
		var dead = (_clip.Flags[_clip.Frame] & Dead) != 0;
		if ( _citizen is not null && _citizen.IsValid() && !_citizen.IsError )
		{
			if ( _posed != _clip.Time ) Pose( dead );
			BodyRendered = _body is not null && _body.IsValid();
		}
		if ( !dead ) ShowWeapon();
		if ( BodyRendered ) _body.RenderingEnabled = true;
		if ( WeaponRendered ) _gun.RenderingEnabled = true;
	}

	// The Citizen's legacy graph blends gestures and has no time setter. Advance only by the change
	// in evidence time. On a discontinuity recreate its state from a bounded run of actual samples,
	// never by integrating backwards, replaying an entire match, or carrying a gesture across respawn.
	void Pose( bool dead )
	{
		var time = _clip.Time;
		var frame = _clip.Frame;
		var reset = _frame < 0 || time < _posed || time - _posed > 0.15f || dead != ((_clip.Flags[_frame] & Dead) != 0);
		if ( reset )
		{
			if ( _body is not null && _body.IsValid() ) _body.Delete();
			_body = new SceneModel( _scene.SceneWorld, _citizen, new Transform( _clip.Position ) );
			Private( _body );
			_body.UseAnimGraph = true;
			_posed = -1f;
			_frame = -1;
			if ( !dead && frame > 0 )
			{
				var first = frame;
				while ( first > 0 && frame - first < 8 && time - _clip.Times[first - 1] <= 0.6f && (_clip.Flags[first - 1] & Dead) == 0 ) first--;
				if ( first < frame )
				{
					try
					{
						for ( int i = first; i < frame; i++ )
						{
							_clip.Seek( _clip.Times[i] );
							Animate();
						}
					}
					finally { _clip.Seek( time ); }
				}
			}
		}
		if ( !dead )
		{
			Animate();
			return;
		}

		// There is a death sample, not a recorded ragdoll. Rest the body at that location without
		// simulating a fall, spawning a corpse or interpolating towards the next spawn.
		var yaw = _clip.View.yaw;
		var centre = _clip.Position + Vector3.Up * 9f - Rotation.FromYaw( yaw ).Forward * 33f;
		_body.Transform = new Transform( centre, new Angles( 90f, yaw, 0f ).ToRotation(), 1f );
		_body.SetAnimParameter( "face_override", "eyes_closed" );
		_body.SetAnimParameter( "aim_body_weight", 0f );
		_body.SetAnimParameter( "aim_head_weight", 0f );
		_body.ColorTint = Color.Lerp( _tint, Color.White, 0.6f );
		_body.Update( 0f );
		_frame = frame;
		_posed = time;
	}

	void Animate()
	{
		var i = _clip.Frame;
		var flags = _clip.Flags[i];
		var grounded = (flags & Grounded) != 0;
		var duck = (flags & Ducked) != 0;
		var aiming = (flags & Aiming) != 0;
		var facing = Rotation.FromYaw( _clip.View.yaw );
		_body.Transform = new Transform( _clip.Position, facing, 1f );
		var velocity = _clip.Velocities[i];
		if ( i + 1 < _clip.Times.Length && _clip.Time > _clip.Times[i] && (_clip.Flags[i + 1] & Dead) == 0 )
		{
			var share = (_clip.Time - _clip.Times[i]) / (_clip.Times[i + 1] - _clip.Times[i]);
			velocity += (_clip.Velocities[i + 1] - velocity) * share;
		}
		// Citizen's move_y is positive right, unlike world Y. Only velocity is recorded, not input.
		_body.SetAnimParameter( "move_x", Vector3.Dot( velocity, facing.Forward ) );
		_body.SetAnimParameter( "move_y", Vector3.Dot( velocity, facing.Right ) );
		_body.SetAnimParameter( "move_z", velocity.z );
		_body.SetAnimParameter( "move_groundspeed", MathF.Sqrt( velocity.x * velocity.x + velocity.y * velocity.y ) );
		_body.SetAnimParameter( "b_grounded", grounded );
		_body.SetAnimParameter( "duck", duck ? 1f : 0f );
		if ( !grounded && velocity.z > 0f && _frame >= 0 && (_clip.Flags[_frame] & Grounded) != 0 )
			_body.SetAnimParameter( "b_jump", true );

		var hold = Hold();
		var aim = _clip.View.Forward;
		if ( _clip.Props is not null && _clip.Props.Holding )
		{
			var offset = _clip.Props.Point - (_clip.Position + Vector3.Up * (duck ? 42f : 64f));
			if ( offset.LengthSquared > 1f ) aim = offset.Normal;
		}
		_body.SetAnimParameter( "holdtype", hold );
		_body.SetAnimParameter( "holdtype_handedness", hold == "melee_weapons" || hold == "holditem" ? 1 : 0 );
		_body.SetAnimParameter( "aim_eyes", _clip.View.Forward );
		_body.SetAnimParameter( "aim_head", _clip.View.Forward );
		_body.SetAnimParameter( "aim_body", aim );
		_body.SetAnimParameter( "aim_body_pitch", 90f - aim.Angle( Vector3.Up ) );
		_body.SetAnimParameter( "aim_body_weight", aiming || hold == "physgun" ? 1f : 0.85f );

		// A damage path belongs to the shooter, not the victim. Only the weapon ray triggers recoil;
		// pellets and the subsequent damage report must not fire the weapon a second time.
		var since = _posed < 0f ? _clip.Time - 0.001f : _posed;
		for ( int j = _clip.Shot; j >= 0 && _clip.Shots[j] > since; j-- )
		{
			if ( _clip.Hits[j] ) continue;
			_body.SetAnimParameter( "b_attack", true );
			break;
		}
		_body.ColorTint = _tint;
		for ( int j = _clip.Wounds.Length - 1; j >= 0; j-- )
		{
			var at = _clip.Wounds[j];
			if ( at > _clip.Time ) continue;
			if ( at > since ) _body.SetAnimParameter( "hit", true );
			var age = _clip.Time - at;
			if ( age < 0.18f ) _body.ColorTint = Color.Lerp( _tint, new Color( 1f, 0.26f, 0.21f ), 1f - age / 0.18f );
			break;
		}
		_body.Update( _posed < 0f ? 0f : _clip.Time - _posed );
		_frame = i;
		_posed = _clip.Time;
	}

	string Hold()
	{
		if ( _clip.Props is not null && _clip.Props.Holding ) return "physgun";
		var weapon = _clip.Weapon;
		if ( weapon is not null && weapon.Visible )
		{
			var hold = CitizenHold( weapon.HoldType );
			if ( hold == "" ) hold = CitizenHold( weapon.FallbackHoldType );
			if ( hold != "" ) return hold;
		}
		Stock();
		return _stockHold;
	}

	// The stock Citizen graph uses nine pose options, not the entire BaseCombatWeapon vocabulary.
	static string CitizenHold( string hold )
	{
		switch ( hold )
		{
			case "none": return "none";
			case "pistol": case "pistol_two_handed": case "dual_pistols": return "pistol";
			case "smg": case "rifle": return "rifle";
			case "shotgun": return "shotgun";
			case "rpg": case "shoulder": return "rpg";
			case "tool": case "physgun": return "physgun";
			case "holditem": case "item": case "throwable": return "holditem";
			case "melee_punch": case "fists": return "melee_punch";
			case "melee_weapons": case "melee": case "melee_two_handed": case "knife": return "melee_weapons";
		}
		return "";
	}

	void ShowWeapon()
	{
		var weapon = _clip.Weapon;
		var recorded = weapon is not null && weapon.Visible;
		if ( !recorded ) Stock();
		var path = recorded ? weapon.ModelPath : _stockPath;
		var pose = recorded ? new Transform( weapon.Position, weapon.Rotation, weapon.Scale ) : _stockOffset;
		if ( !recorded || weapon.HandRelative )
		{
			if ( !recorded && path == "" ) return;
			var hand = BodyRendered ? _body.GetBoneWorldTransform( "hold_R" ) : WireGrip();
			pose = new Transform( SuperuserReplayProps.WorldPoint( hand, pose.Position ), hand.Rotation * pose.Rotation, hand.Scale * pose.Scale );
			// Even without a local model the viewer needs the recorded bounds in this exact pose.
			if ( recorded )
			{
				weapon.Position = pose.Position;
				weapon.Rotation = pose.Rotation;
				weapon.Scale = pose.Scale;
			}
		}
		if ( _gunPath != path )
		{
			if ( _gun is not null && _gun.IsValid() ) _gun.Delete();
			_gun = null;
			_gunPath = path;
			var model = SuperuserReplayPropView.LocalModel( path );
			if ( model is null ) return;
			if ( model.BoneCount > 0 )
			{
				var rig = new SceneModel( _scene.SceneWorld, model, pose );
				_gun = rig;
				Private( rig );
				rig.UseAnimGraph = false;
			}
			else
			{
				_gun = new SceneObject( _scene.SceneWorld, model, pose );
				Private( _gun );
			}
		}
		if ( _gun is null || !_gun.IsValid() ) return;
		_gun.Transform = pose;
		// No viewmodel graph, autonomous animations, particles or sounds from someone else's weapon.
		if ( _gun is SceneModel skinned ) skinned.UpdateToBindPose();
		WeaponRendered = true;
	}

	Transform WireGrip()
	{
		var flags = _clip.Flags[_clip.Frame];
		var eyes = _clip.Position + Vector3.Up * ((flags & Ducked) != 0 ? 42f : 64f);
		var grip = eyes + _clip.View.Forward * 21f - Vector3.Up * ((flags & Aiming) != 0 ? 3f : 10f);
		return new Transform( grip, _clip.View.ToRotation(), 1f );
	}

	// Older pages have only GameObject.Name. Match stock Sandbox names exactly and use their
	// world-model prefab offsets from hold_R. Never substitute a stock gun for a missing recorded one.
	void Stock()
	{
		var name = _clip.Weapons[_clip.Frame];
		if ( _clip.Props is not null && _clip.Props.Holding ) name = "physgun";
		if ( name == _stockName ) return;
		_stockName = name;
		_stockPath = "";
		_stockHold = name == "" ? "none" : "holditem";
		var rotation = Rotation.Identity;
		var offset = Vector3.Zero;
		var scale = Vector3.One;
		switch ( name.ToLowerInvariant() )
		{
			case "physgun":
				_stockHold = "physgun";
				_stockPath = "weapons/physgun/w_physgun.vmdl";
				offset = new Vector3( 4.041f, -0.417f, -6.390f );
				break;
			case "toolgun":
				_stockHold = "pistol";
				_stockPath = "weapons/toolgun/w_toolgun.vmdl";
				offset = new Vector3( 1.343f, -0.605f, -3.460f );
				break;
			case "colt1911":
				_stockHold = "pistol";
				_stockPath = "weapons/1911/w_1911.vmdl";
				offset = new Vector3( 3.534f, 0.073f, -3.207f );
				break;
			case "usp":
				_stockHold = "pistol";
				_stockPath = "weapons/usp/w_usp.vmdl";
				offset = new Vector3( 2.945f, -0.033f, -3.053f );
				break;
			case "revolver":
				_stockHold = "pistol";
				_stockPath = "weapons/magnum/w_magnum.vmdl";
				offset = new Vector3( 2.131f, 0.064f, -2.613f );
				break;
			case "m4a1":
				_stockHold = "rifle";
				_stockPath = "weapons/m4a1/w_m4a1.vmdl";
				offset = new Vector3( 1.704f, -0.197f, -5.877f );
				break;
			case "mp5":
				_stockHold = "rifle";
				_stockPath = "weapons/mp5/w_mp5.vmdl";
				offset = new Vector3( 0.475f, -0.063f, -5.541f );
				rotation = new Rotation( 0f, 0.038962f, 0f, 0.999241f );
				scale = new Vector3( 1f, 1f, 1.05f );
				break;
			case "sniper":
				_stockHold = "rifle";
				_stockPath = "weapons/m700/w_m700.vmdl";
				offset = new Vector3( 5.444f, -0.109f, -4.860f );
				rotation = new Rotation( -0.000147f, 0.006891f, -0.021344f, 0.999748f );
				break;
			case "shotgun":
				_stockHold = "shotgun";
				_stockPath = "weapons/shotgun/w_spaghellim4.vmdl";
				offset = new Vector3( 4.928f, -0.054f, -5.337f );
				rotation = new Rotation( 0f, 0f, -0.019985f, 0.999800f );
				break;
			case "rpg":
				_stockHold = "rpg";
				_stockPath = "weapons/rpg/w_recoillessrifle.vmdl";
				offset = new Vector3( -9.668f, 0.325f, -7.408f );
				rotation = new Rotation( 0f, 0f, 0.060124f, 0.998191f );
				break;
			case "crowbar":
				_stockHold = "melee_weapons";
				_stockPath = "weapons/crowbar/w_crowbar.vmdl";
				offset = new Vector3( 1.888f, 1.019f, -7.881f );
				rotation = new Rotation( -0.061580f, -0.012933f, 0.961581f, -0.267212f );
				break;
			case "grenade":
				_stockPath = "weapons/grenade/w_he_grenade.vmdl";
				scale = new Vector3( 1.25f, 1.25f, 1.25f );
				break;
			case "camera": _stockPath = "weapons/camera/camera_film.vmdl"; break;
			case "fists": _stockHold = "melee_punch"; break;
		}
		_stockOffset = new Transform( offset, rotation, scale );
	}

	static void Private( SceneObject model )
	{
		model.RenderingEnabled = false;
		model.Flags.CastShadows = false;
		model.Flags.IncludeInCubemap = false;
	}

	public void Hide()
	{
		if ( _body is not null && _body.IsValid() ) _body.RenderingEnabled = false;
		if ( _gun is not null && _gun.IsValid() ) _gun.RenderingEnabled = false;
	}

	public void Release()
	{
		if ( _gun is not null && _gun.IsValid() ) _gun.Delete();
		if ( _body is not null && _body.IsValid() ) _body.Delete();
		_gun = null;
		_body = null;
		_citizen = null;
		_gunPath = null;
		BodyRendered = false;
		WeaponRendered = false;
	}
}
