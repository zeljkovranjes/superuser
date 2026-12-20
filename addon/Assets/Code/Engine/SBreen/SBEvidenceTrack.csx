/// <summary>Host gameplay samples for one connection. Frames, traces and annotations have independent clocks.</summary>
public sealed class SBEvidenceTrack
{
	const int Capacity = 128;
	public Connection Player;
	public string Target;
	public string Gate;
	public double Start;
	public double Next;
	SBEvidenceFrame[] _frames = new SBEvidenceFrame[Capacity];
	int _head;
	int _size;
	double[] _at = new double[Capacity];
	Vector3[] _from = new Vector3[Capacity];
	Vector3[] _to = new Vector3[Capacity];
	bool[] _hits = new bool[Capacity];
	int _shots;
	double[] _hurt = new double[Capacity];
	Guid[] _source = new Guid[Capacity];
	int _wounds;
	double[] _marked = new double[32];
	string[] _labels = new string[32];
	int _markers;
	int _serial;
	BaseCombatWeapon _weapon;
	GameObject _world;
	ModelRenderer _mesh;
	Model _gunModel;
	SBEvidenceModel _gun;
	Rigidbody _body;
	Model _model;
	SBEvidenceModel _prop;
	double _release;

	public int Recent( double now )
	{
		while ( _size > 0 && At( 0 ).At < now - 10.0 ) _size--;
		return _size;
	}

	SBEvidenceFrame At( int i ) => _frames[(_head + Capacity - _size + i) % Capacity];
	static bool Point( Vector3 p ) => p.IsFinite && MathF.Abs( p.x ) <= 100000000f && MathF.Abs( p.y ) <= 100000000f && MathF.Abs( p.z ) <= 100000000f;

	public bool Sample( SuperuserHost host, SBWorldSignalGame game, double now, bool dead )
	{
		Next = now + 1.0 / 12.0;
		var body = host.Adapter.Body( Player );
		if ( body is null || !body.IsValid() || body.IsDestroyed ) return false;
		var controller = body.Components.Get<PlayerController>( FindMode.EnabledInSelfAndDescendants );
		if ( controller is null || !controller.IsValid() || controller.GameObject.Root.Network.Owner != Player ) return false;
		var position = controller.WorldPosition;
		var velocity = controller.Velocity + controller.GroundVelocity;
		var view = controller.EyeAngles;
		if ( !Point( position ) || !Point( velocity ) || !Point( new Vector3( view.pitch, view.yaw, view.roll ) ) ) return false;
		if ( _size > 0 && now - At( _size - 1 ).At < 0.002 )
		{
			if ( dead ) At( _size - 1 ).Flags |= 4;
			return dead;
		}
		var frame = _frames[_head];
		if ( frame is null ) { frame = new SBEvidenceFrame(); _frames[_head] = frame; }
		frame.At = now;
		frame.Position = position;
		frame.Velocity = velocity;
		frame.View = view;
		var inventory = controller.GameObject.Components.Get<BaseInventoryComponent>();
		var weapon = inventory is null ? null : inventory.ActiveItem as BaseCombatWeapon;
		if ( weapon is not null && !weapon.IsValid() ) weapon = null;
		frame.Weapon = weapon is null ? "" : SBChatText.Clean( weapon.GameObject.Name, 32 );
		frame.Flags = (controller.IsOnGround ? 2 : 0) | (controller.IsDucking ? 1 : 0) | (dead ? 4 : 0)
			| (game is not null && weapon is not null && game.Aiming( weapon ) ? 8 : 0);
		Gun( frame, weapon );
		Grip( frame, host, game, dead ? null : weapon );
		_head = (_head + 1) % Capacity;
		if ( _size < Capacity ) _size++;
		return true;
	}

	void Gun( SBEvidenceFrame frame, BaseCombatWeapon weapon )
	{
		frame.Gun = null;
		if ( weapon is null ) { _weapon = null; _mesh = null; _world = null; _gunModel = null; _gun = null; return; }
		var relative = weapon.WorldModel is null || !weapon.WorldModel.IsValid();
		var source = relative ? weapon.WorldModelPrefab : weapon.WorldModel;
		if ( source is null || !source.IsValid() ) return;
		if ( _weapon != weapon || _world != source || _mesh is null || !_mesh.IsValid() )
		{
			_weapon = weapon;
			_world = source;
			_mesh = source.Components.Get<ModelRenderer>( FindMode.EverythingInSelfAndDescendants );
			_gun = null;
		}
		if ( _mesh is null || _mesh.Model is null || !_mesh.Model.IsValid() || _mesh.Model.IsError ) return;
		if ( _gun is null || _gunModel != _mesh.Model )
		{
			_gunModel = _mesh.Model;
			var bounds = _gunModel.RenderBounds;
			if ( !Point( bounds.Mins ) || !Point( bounds.Maxs ) ) { _gun = null; return; }
			_gun = new SBEvidenceModel( ++_serial, _gunModel, bounds, "" );
			_gun.Relative = relative;
			_gun.Hold = SBChatText.Clean( weapon.HoldType, 64 );
			_gun.Fallback = SBChatText.Clean( weapon.HoldFallback, 64 );
		}
		var pose = _mesh.WorldTransform;
		if ( relative ) pose = new Transform( SuperuserReplayProps.LocalPoint( source.WorldTransform, pose.Position ),
			source.WorldRotation.Inverse * pose.Rotation, SuperuserReplayProps.Divide( pose.Scale, source.WorldScale ) );
		if ( !Point( pose.Position ) || !Point( pose.Scale ) || !pose.Rotation.Forward.IsFinite ) return;
		frame.GunPose = pose;
		frame.Gun = _gun;
	}

	void Grip( SBEvidenceFrame frame, SuperuserHost host, SBWorldSignalGame game, BaseCombatWeapon weapon )
	{
		frame.Prop = null;
		if ( game is null ) return;
		var held = weapon is null ? null : game.Grip( weapon );
		if ( held is not null )
		{
			if ( _body != held ) { _body = held; _prop = null; }
			_release = frame.At + 10;
		}
		if ( _body is null || !_body.IsValid() || !_body.Active || _body.GameObject.IsDestroyed || frame.At > _release )
		{
			_body = null;
			_prop = null;
			_model = null;
			return;
		}
		var owner = _body.GameObject.Root.Network.Owner;
		if ( owner is not null && host.State.Vanish.IsVanished( owner.SteamId.ToString() ) ) return;
		var renderer = _body.Components.Get<ModelRenderer>( FindMode.EnabledInSelf );
		var prop = _body.Components.Get<Prop>( FindMode.EnabledInSelf );
		if ( renderer is null && prop is null ) renderer = _body.Components.Get<ModelRenderer>( FindMode.EnabledInSelfAndDescendants );
		var model = renderer is not null ? renderer.Model : prop is null ? null : prop.Model;
		if ( _prop is null || model != _model )
		{
			_model = model;
			var valid = model is not null && model.IsValid() && !model.IsError;
			var bounds = valid ? model.Bounds : game.MountBounds( _body );
			if ( !valid && bounds.Size == Vector3.Zero ) bounds = _body.GameObject.GetLocalBounds();
			_prop = new SBEvidenceModel( ++_serial, model, bounds, valid ? "" : game.MountTitle( _body ) );
		}
		var pose = renderer is null ? _body.WorldTransform : renderer.WorldTransform;
		var point = held is null ? Vector3.Zero : game.GripOffset( weapon );
		if ( held is not null && renderer is not null && renderer.GameObject != _body.GameObject )
			point = SuperuserReplayProps.LocalPoint( pose, SuperuserReplayProps.WorldPoint( _body.WorldTransform, point ) );
		if ( !SuperuserReplayProps.Valid( pose.Position, pose.Rotation, pose.Scale, _prop.Bounds, point ) ) return;
		frame.Prop = _prop;
		frame.PropPose = pose;
		frame.Contact = point;
		frame.Grip = !_body.MotionEnabled ? SuperuserReplayProps.Fixed : held is null ? SuperuserReplayProps.Released
			: game.Pulling( weapon ) ? SuperuserReplayProps.Gravity : SuperuserReplayProps.Beam;
	}

	static Vector3 Vector( SBGeometry point ) => new Vector3( (float)point.X( 0 ), (float)point.Y( 0 ), (float)point.Z( 0 ) );

	public bool Trace( double now, string from, string to, bool hit )
	{
		var a = SBGeometry.Single( from );
		var b = SBGeometry.Single( to );
		if ( a is null || b is null ) return false;
		var i = _shots++ % Capacity;
		_at[i] = now;
		_from[i] = Vector( a );
		_to[i] = Vector( b );
		_hits[i] = hit;
		return true;
	}

	public bool Mark( double now, string label )
	{
		label = SBChatText.Clean( label, 64 ).Trim();
		if ( label == "" ) return false;
		var i = _markers++ % 32;
		_marked[i] = now;
		_labels[i] = label;
		return true;
	}

	public void Wound( double now, Guid source )
	{
		var i = _wounds++ % Capacity;
		_hurt[i] = now;
		_source[i] = source;
	}

	public bool HurtBy( Guid player, double since )
	{
		for ( int i = 0; i < Math.Min( Capacity, _wounds ); i++ ) if ( _hurt[i] >= since && _source[i] == player ) return true;
		return false;
	}

	public bool Near( SBEvidenceTrack other, double now, float radius )
	{
		if ( radius <= 0 || other.Recent( now ) < 2 ) return false;
		var j = 0;
		for ( int i = 0; i < _size; i++ )
		{
			var a = At( i );
			while ( j + 1 < other._size && other.At( j + 1 ).At <= a.At ) j++;
			var b = other.At( j );
			if ( Math.Abs( a.At - b.At ) < 0.2 && a.Position.Distance( b.Position ) <= radius ) return true;
		}
		return false;
	}

	public JsonObject Freeze( double now )
	{
		if ( Recent( now ) < 2 ) return null;
		Start = At( 0 ).At;
		var frames = new JsonArray();
		var traces = new JsonArray();
		var guns = new JsonArray();
		var poses = new JsonArray();
		var props = new JsonArray();
		var markers = new JsonArray();
		var wounds = new JsonArray();
		var lastGun = 0;
		var lastProp = 0;
		var number = 0;
		for ( int i = 0; i < _size; i++ )
		{
			var f = At( i );
			var time = (float)(f.At - Start);
			f.Write( frames, time );
			if ( f.Gun is not null )
			{
				if ( f.Gun.Id != lastGun ) { f.Gun.Gun( guns ); lastGun = f.Gun.Id; }
				f.WriteGun( poses, i, guns.Count - 1 );
			}
			if ( f.Prop is null && lastProp == 0 ) continue;
			var id = f.Prop is null ? 0 : f.Prop.Id;
			var first = id != 0 && lastProp != id;
			if ( first ) number++;
			f.WriteProp( props, time, number, first );
			lastProp = id;
		}
		for ( int n = Math.Max( 0, _shots - Capacity ); n < _shots; n++ )
		{
			var i = n % Capacity;
			if ( _at[i] < Start ) continue;
			var row = new JsonArray();
			row.Add( JsonValue.Create( (float)(_at[i] - Start) ) );
			SBEvidenceModel.Vector( row, _from[i] );
			SBEvidenceModel.Vector( row, _to[i] );
			row.Add( JsonValue.Create( _hits[i] ) );
			traces.Add( row );
		}
		for ( int n = Math.Max( 0, _markers - 32 ); n < _markers; n++ )
		{
			var i = n % 32;
			if ( _marked[i] < Start ) continue;
			var row = new JsonArray();
			row.Add( JsonValue.Create( (float)(_marked[i] - Start) ) );
			row.Add( JsonValue.Create( _labels[i] ) );
			markers.Add( row );
		}
		for ( int n = Math.Max( 0, _wounds - Capacity ); n < _wounds; n++ )
		{
			var i = n % Capacity;
			if ( _hurt[i] >= Start ) wounds.Add( JsonValue.Create( (float)(_hurt[i] - Start) ) );
		}
		var clip = new JsonObject();
		clip["frames"] = frames;
		clip["traces"] = traces;
		clip["guns"] = guns;
		clip["poses"] = poses;
		clip["props"] = props;
		clip["incidents"] = markers;
		clip["wounds"] = wounds;
		return clip;
	}
}
