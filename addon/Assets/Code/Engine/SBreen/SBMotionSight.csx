/// <summary>A trace result lives for one handler only. All filters and collision sizes are bounded.</summary>
public sealed class SBMotionSight
{
	SBInstance _script;
	GameObject _object;
	bool _hit;
	bool _solid;
	bool _dynamic;
	Vector3 _end;
	Vector3 _normal;
	float _fraction;
	bool _valid;
	int _queries;
	double _window;
	public GameObject LastHit => _valid && _hit && _object is not null && _object.IsValid() && !_object.IsDestroyed ? _object : null;

	public SBMotionSight( SBInstance script ) { _script = script; }

	public void Clear()
	{
		_valid = false;
		_object = null;
	}

	public SBValue Query( SuperuserHost host, string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "sight.angle": case "sight.sweep": case "sight.cylinder": return SBDataValue.Number( Measure( name, args ) );
			case "sight.ray": case "sight.box": case "sight.sphere": return SBDataValue.Bool( Cast( host, name, args ) );
			case "sight.hit": return SBDataValue.Bool( _valid && _hit );
			case "sight.solid": return SBDataValue.Bool( _valid && _solid );
			case "sight.dynamic": return SBDataValue.Bool( _valid && _hit && _dynamic );
			case "sight.end": return _valid ? SBMotion.Point( _end ) : SBDataValue.Text( "" );
			case "sight.normal": return _valid && _hit ? SBMotion.Point( _normal ) : SBDataValue.Text( "" );
			case "sight.fraction": return SBDataValue.Number( _valid ? _fraction : -1.0 );
			case "sight.name": return SBDataValue.Label( LastHit is null ? "" : LastHit.Name );
			case "sight.subject":
				var subject = _script.Subject;
				return SBDataValue.Bool( LastHit is not null && subject is not null && subject.IsValid() && !subject.IsDestroyed && LastHit.Root == subject.Root );
			case "sight.player":
				var player = SBMotion.Resolve( _script, args[0] );
				var body = player is null ? null : SBMotionFeed.Body( host, player );
				return SBDataValue.Bool( LastHit is not null && body is not null && body.IsValid() && LastHit.Root == body.Root );
		}
		throw new Exception( "Unknown sight query." );
	}

	static bool Offset( Vector3 v ) => Math.Abs( v.x ) <= 512 && Math.Abs( v.y ) <= 512 && Math.Abs( v.z ) <= 512;

	bool Cast( SuperuserHost host, string name, List<SBValue> args )
	{
		Clear();
		var now = RealTime.NowDouble;
		if ( now >= _window ) { _window = now + 0.1; _queries = 0; }
		if ( ++_queries > 64 || host.Adapter is null && _script.State.Vanish.Count > 0 ) return false;
		var index = name == "sight.box" ? 4 : name == "sight.sphere" ? 3 : 2;
		var player = SBMotion.Resolve( _script, args[index] );
		if ( player is null ) return false;
		var body = SBMotionFeed.Body( host, player );
		if ( body is null || !body.IsValid() || body.IsDestroyed ) return false;
		var start = SBGeometry.Single( args[0].Text );
		var end = SBGeometry.Single( args[1].Text );
		if ( start is null || end is null ) return false;
		var a = SBMotion.Vector( start );
		var b = SBMotion.Vector( end );
		var distance = a.Distance( b );
		if ( distance > 65536f || distance == 0f && index == 2 ) return false;
		var trace = host.Scene.Trace;
		if ( index == 4 )
		{
			var mins = SBGeometry.Single( args[2].Text );
			var maxs = SBGeometry.Single( args[3].Text );
			if ( mins is null || maxs is null ) return false;
			var low = SBMotion.Vector( mins );
			var high = SBMotion.Vector( maxs );
			if ( !Offset( low ) || !Offset( high ) || low.x >= high.x || low.y >= high.y || low.z >= high.z ) return false;
			trace = trace.Box( new BBox( low, high ), a, b );
		}
		else if ( index == 3 )
		{
			var radius = SBMotion.Read( args[2] );
			if ( radius < 0.01 || radius > 512 ) return false;
			trace = trace.Sphere( (float)radius, a, b );
		}
		else trace = trace.Ray( a, b );
		trace = trace.IgnoreGameObjectHierarchy( body.Root );
		if ( args.Count > index + 2 && args[index + 2].Text == "true" )
		{
			var subject = _script.Subject;
			if ( subject is not null && subject.IsValid() && !subject.IsDestroyed ) trace = trace.IgnoreGameObjectHierarchy( subject.Root );
		}
		switch ( args[index + 1].Text )
		{
			case "solid": trace = trace.WithoutTags( "trigger" ); break;
			case "world": trace = trace.IgnoreDynamic().WithoutTags( "player", "playercontroller", "trigger", "playerclip", "ragdoll" ); break;
			case "visibility": trace = trace.WithoutTags( "trigger", "playerclip", "ragdoll" ); break;
			case "floor": trace = trace.WithoutTags( "trigger", "ragdoll" ); break;
			case "map": trace = trace.IgnoreDynamic().WithoutTags( "player", "playercontroller", "trigger", "ragdoll", "noclip", "superuser_jail" ); break;
			case "walls": trace = trace.IgnoreDynamic().WithoutTags( "player", "playercontroller", "trigger", "playerclip", "ragdoll", "camera_entity", "noclip", "superuser_jail" ); break;
			case "tool": trace = trace.WithoutTags( "player", "trigger", "constraint", "collision" ); break;
			case "grip": trace = trace.WithoutTags( "player", "playercontroller", "trigger", "playerclip", "ragdoll", "camera_entity", "noclip" ); break;
			case "ladder": trace = trace.WithTag( "ladder" ); break;
			case "water": trace = trace.HitTriggers().WithTag( "water" ); break;
			default: return false;
		}
		// Ignore hidden bodies before tracing. Merely masking their hit label leaks their location.
		if ( _script.State.Vanish.Count > 0 )
		{
			var seen = 0;
			foreach ( var peer in Connection.All )
			{
				if ( ++seen > SuperuserArgumentParser.MaximumOnlinePlayers ) return false;
				var id = SuperuserHostState.PlayerId( peer );
				if ( id is null || !_script.State.Vanish.IsVanished( id ) ) continue;
				var hidden = SBMotionFeed.Body( host, peer );
				if ( hidden is not null && hidden.IsValid() ) trace = trace.IgnoreGameObjectHierarchy( hidden );
			}
		}
		var result = trace.Run();
		if ( !float.IsFinite( result.Fraction ) || !result.EndPosition.IsFinite || result.Hit && !result.Normal.IsFinite ) return false;
		if ( result.GameObject is not null && _script.State.Vanish.Count > 0 )
		{
			var owner = SuperuserHostState.PlayerId( host.Adapter.PlayerOf( result.GameObject ) );
			if ( owner is not null && _script.State.Vanish.IsVanished( owner ) ) return false;
		}
		_object = result.GameObject;
		_hit = result.Hit;
		_solid = result.StartedSolid;
		_dynamic = result.Component is Rigidbody;
		_end = result.EndPosition;
		_normal = result.Normal;
		_fraction = result.Fraction;
		_valid = true;
		return true;
	}

	static Vector3 Forward( List<SBValue> args, int index ) => new Angles( (float)(SBMotion.Read( args[index] ) % 360), (float)(SBMotion.Read( args[index + 1] ) % 360), 0f ).ToRotation().Forward;

	static double Angle( Vector3 a, Vector3 b ) => Math.Atan2( Vector3.Cross( a, b ).Length, Vector3.Dot( a, b ) ) * 180.0 / Math.PI;

	static double Measure( string name, List<SBValue> args )
	{
		if ( name == "sight.cylinder" )
		{
			var eye = SBGeometry.Single( args[0].Text );
			var feet = SBGeometry.Single( args[3].Text );
			var radius = SBMotion.Read( args[4] );
			var height = SBMotion.Read( args[5] );
			if ( eye is null || feet is null || radius < 0 || height < 0 ) return -1;
			var direction = Forward( args, 1 );
			var offset = SBMotion.Vector( feet ) - SBMotion.Vector( eye );
			var along = Vector3.Dot( offset.WithZ( 0f ), direction );
			if ( along <= 0 ) return 180;
			var flat = direction.WithZ( 0f );
			var rise = direction.z * along / Vector3.Dot( flat, flat ) - offset.z;
			var to = offset + Vector3.Up * (float)Math.Clamp( (double)rise, 0.0, height );
			if ( to.Length <= radius ) return 0;
			return Math.Max( 0.0, Angle( direction, to ) - Math.Asin( radius / to.Length ) * 180.0 / Math.PI );
		}
		var aim = Forward( args, 0 );
		var first = Forward( args, 2 );
		if ( name == "sight.angle" ) return Angle( aim, first );
		var chord = Forward( args, 4 ) - first;
		var length = Vector3.Dot( chord, chord );
		var fraction = length == 0 ? 0f : Math.Clamp( Vector3.Dot( aim - first, chord ) / length, 0f, 1f );
		return Angle( aim, first + chord * fraction );
	}
}
