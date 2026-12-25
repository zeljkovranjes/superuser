/// <summary>Per-module motion bindings. Resolve player handles on the host each time, never by arbitrary text.</summary>
public sealed class SBMotion
{
	SBInstance _script;
	SuperuserHost _host;
	SBMotionFeed _feed;
	SBMotionSight _sight;
	SBSurveyScan _survey;
	SBMotionChannel _channel;
	SBMotionPeers _peers;
	bool _sampling;
	bool _poses;
	double _next;
	int _scans;
	int _cursor;
	int _remaining;
	int _slots;
	Dictionary<Guid, double> _sampled;
	double _scanWindow;
	public bool Pending => _remaining > 0 && _slots > 0;
	public GameObject LastHit => _sight?.LastHit;

	public SBMotion( SBInstance script )
	{
		_script = script;
		foreach ( var name in script.Program.Capabilities )
		{
			if ( name.StartsWith( "peers." ) || name == "events.peers.request" ) _peers ??= new SBMotionPeers( script );
			if ( name == "clock.frame" || name == "clock.fixed" ) _sampling = true;
			if ( name == "motion.read" || name == "motion.samples" || name == "motion.at" || name == "motion.position" || name == "motion.pitch" || name == "motion.yaw"
				|| name == "motion.grounded" || name == "motion.finite" || name == "motion.contactAt" || name == "motion.nearest" || name == "motion.path" ) _poses = true;
		}
	}

	public static double Read( SBValue arg ) => SuperuserArgumentParser.ReadNumber( arg.Text );
	public static Vector3 Vector( SBGeometry point ) => new Vector3( (float)point.X( 0 ), (float)point.Y( 0 ), (float)point.Z( 0 ) );
	public static string Encode( Vector3 value ) => value.IsFinite ? SBGeometry.Point( value.x, value.y, value.z ) : "";
	static SBValue Scalar( double value ) => SBDataValue.Number( double.IsFinite( value ) ? value : 0 );
	static string Number( double value ) => double.IsFinite( value ) && Math.Abs( value ) <= SuperuserArgumentParser.MaximumMagnitude ? SuperuserArgumentParser.Format( value ) : "";
	static string Bool( bool value ) => value ? "true" : "false";
	public static SBValue Point( Vector3 value ) => SBDataValue.Text( Encode( value ) );

	// Don't record or expose vanished players, even to a handler triggered by another staff member.
	public static string Visible( SBInstance script, Connection player )
	{
		if ( player is null || player.IsDedicatedServer || !player.IsActive && !player.IsHost ) return null;
		// Arrived validated this ID. Still require the current connection and live Steam ID on every read.
		var id = script.State.Departures.Connected( player.Id.ToString() );
		if ( id is null || script.State.FindPlayer( id ) != player || script.State.Vanish.IsVanished( id ) ) return null;
		return player.SteamId.ToString() == id ? id : null;
	}

	public static Connection Resolve( SBInstance script, SBValue handle )
	{
		var id = SBDataValue.Handle( handle );
		var player = script.State.FindPlayer( id );
		return Visible( script, player ) == id ? player : null;
	}

	public static bool PrivateRead( SBInstance script )
	{
		if ( script.Caller is null ) return !script.IsCommand;
		var id = Visible( script, script.Caller );
		return id is not null && script.State.SeesPlayers( id );
	}

	SuperuserHost Host()
	{
		if ( !SuperuserHost.IsHostMachine() || _script.Failed || _script.State.IsMigrated ) return null;
		if ( _host is null || !_host.IsValid() || _host.Scene != Game.ActiveScene ) _host = SuperuserHost.Find( Game.ActiveScene );
		return _host is not null && _host.State == _script.State && !_host.Scene.IsLoading ? _host : null;
	}

	public void Join( Connection player ) => _peers?.Join( player );
	public void Request( Connection player )
	{
		if ( player is not null ) _peers?.Request( player );
	}

	public void Leave( Connection player )
	{
		if ( player is null ) return;
		_peers?.Leave( player );
		_sampled?.Remove( player.Id );
		if ( _feed is not null && _feed.IsValid() ) _feed.Forget( player.Id );
		if ( _channel is not null && _channel.IsValid() ) _channel.Forget( player );
	}

	public void Moved( Connection player )
	{
		var listening = _script.Listens( "motion.moved" );
		if ( !listening && !_poses ) return;
		var host = Host();
		if ( host is null ) return;
		var id = Visible( _script, player );
		if ( id is null ) return;
		if ( _poses && _feed is not null && _feed.IsValid() )
		{
			var track = _feed.Track( player, SBMotionFeed.Body( host, player ) );
			if ( track is not null ) track.MovedAt = RealTime.NowDouble;
		}
		if ( listening ) _script.Event( "motion.moved", new List<SBValue> { new SBValue( "player", id ) } );
	}

	public void Tick( float now )
	{
		if ( (_sampling || _poses) && (_feed is null || !_feed.IsValid() || _feed.GameObject.IsDestroyed) )
		{
			var host = Host();
			if ( host is not null ) _feed = SBMotionFeed.Acquire( host, _poses );
		}
		if ( now < _next ) return;
		var at = RealTime.NowDouble;
		if ( at < _next || Host() is null ) return;
		_next = at + 0.1;
		_peers?.Flush();
		if ( _channel is not null && _channel.IsValid() ) _channel.Flush();
		if ( _script.Listens( "motion.tick" ) ) _script.Event( "motion.tick", new List<SBValue> { SBDataValue.Number( at ) } );
		// Renew the allowance, not the cursor. Never accumulate missed ticks.
		_remaining = _script.State.IsReady && _script.Listens( "motion.sample" )
			? Math.Min( Connection.All.Count, SuperuserArgumentParser.MaximumOnlinePlayers ) : 0;
		_slots = 32;
	}

	// Keep all handlers for one player together. Resolve visibility and timestamp at dispatch,
	// not at the start of the round: players can leave, vanish or respawn between frames.
	public bool Sample()
	{
		if ( !_script.State.IsReady || Host() is null || !_script.Listens( "motion.sample" ) ) { _remaining = 0; return false; }
		var players = Connection.All;
		var count = Math.Min( players.Count, SuperuserArgumentParser.MaximumOnlinePlayers );
		_remaining = Math.Min( _remaining, count );
		var at = RealTime.NowDouble;
		while ( Pending )
		{
			if ( _cursor >= count ) _cursor = 0;
			var player = players[_cursor];
			var id = Visible( _script, player );
			if ( id is not null && _sampled is not null && _sampled.ContainsKey( player.Id ) && at < _sampled[player.Id] + 0.1 ) return false;
			_cursor++;
			_remaining--;
			if ( id is null ) continue;
			_slots--;
			_sampled ??= new Dictionary<Guid, double>();
			_sampled[player.Id] = at;
			_script.Observer( "motion.sample", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Number( at ) } );
			return true;
		}
		return false;
	}

	public void ClearTrace() => _sight?.Clear();

	public void Refresh()
	{
		// Settings can close one of several handlers sharing this channel. Drop its leases and pending replies.
		if ( _channel is not null && _channel.IsValid() && !_channel.GameObject.IsDestroyed ) _channel.Close();
		_channel = null;
	}

	public void Stop()
	{
		if ( _feed is not null && _feed.IsValid() && !_feed.GameObject.IsDestroyed ) _feed.Release( _poses );
		_feed = null;
		_peers = null;
		_sight = null;
		Refresh();
	}

	public static SBValue Missing( string name )
	{
		var spec = SBCatalog.Find( name );
		if ( spec.Result == "bool" ) return SBDataValue.Bool( false );
		if ( spec.Result == "string" ) return SBDataValue.Text( "" );
		if ( spec.Result == "int" ) return SBDataValue.Int( 0 );
		if ( spec.Result == "void" ) return null;
		return SBDataValue.Number( name == "motion.at" || name == "motion.nearest" || name == "motion.contactAt" || name == "views.at" || name == "sight.fraction" || name == "clock.fixed" || name == "clock.frame" ? -1 : 0 );
	}

	public SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		var host = Host();
		if ( host is null ) return Missing( name );
		if ( name == "views.dropped" ) return SBDataValue.Int( _channel is not null && _channel.IsValid() && PrivateRead( _script ) ? _channel.Dropped : 0 );
		if ( name == "clock.simulation" ) return Scalar( Time.Now );
		if ( name == "clock.random" ) return SBDataValue.Number( Game.Random.Float( 0f, 1f ) );
		if ( name == "clock.frame" || name == "clock.fixed" )
			return SBDataValue.Number( _feed is null || !_feed.IsValid() ? -1 : _feed.Stamp( name == "clock.fixed", SuperuserArgumentParser.ReadInteger( args[0].Text ) ) );
		if ( name == "views.poll" || name == "sight.marker" || name == "sight.remove" )
		{
			if ( _script.EventName != "motion.tick" ) throw new Exception( "Only a motion.tick observer can send view requests." );
			if ( name == "sight.remove" )
			{
				if ( _channel is not null && _channel.IsValid() ) _channel.Remove();
				return null;
			}
			var target = Resolve( _script, args[0] );
			if ( !Networking.IsActive || target is null || target.IsHost ) return Missing( name );
			if ( _channel is null || !_channel.IsValid() || _channel.GameObject.IsDestroyed ) _channel = SBMotionChannel.Open( host, _script );
			if ( name == "views.poll" ) return SBDataValue.Text( _channel.Poll( target ) );
			return SBDataValue.Bool( _channel.Marker( target, args ) );
		}
		if ( name == "sight.survey" || name == "sight.outline" )
		{
			_survey ??= new SBSurveyScan();
			if ( name == "sight.survey" ) return SBDataValue.Int( host is null ? 0 : !Scan() ? -1 : _survey.Collect( host.Scene, SBGeometry.Single( args[0].Text ), Read( args[1] ) ) );
			var row = SuperuserArgumentParser.ReadInteger( args[0].Text );
			return SBDataValue.Text( _survey.Rows is null || row < 0 || row >= _survey.Rows.Count ? "" : _survey.Rows[(int)row] );
		}
		if ( name.StartsWith( "sight." ) )
		{
			_sight ??= new SBMotionSight( _script );
			return _sight.Query( host, name, args );
		}
		var player = Resolve( _script, args[0] );
		if ( player is null ) return Missing( name );
		if ( name.StartsWith( "views." ) )
		{
			if ( !PrivateRead( _script ) || _channel is null || !_channel.IsValid() ) return Missing( name );
			var peer = _channel.Last( player );
			if ( peer is null ) return Missing( name );
			return name == "views.at" ? SBDataValue.Number( peer.At ) : SBDataValue.Text( peer.Position );
		}
		if ( name.StartsWith( "peers." ) )
		{
			if ( name == "peers.accounts" || name == "peers.connections" || name == "peers.joins" || name == "peers.returns" )
				if ( !Scan() ) return Missing( name );
			return _peers.Query( name, player, args[0].Text, args );
		}
		if ( name == "motion.read" )
		{
			if ( args[1].Text == "tick" ) return SBDataValue.Text( Number( host.Scene.FixedUpdateFrequency ) );
			if ( args[1].Text == "ping" ) return SBDataValue.Text( player.Ping < 0 ? "" : Number( player.Ping ) );
		}
		var body = SBMotionFeed.Body( host, player );
		if ( body is null || !body.IsValid() || body.IsDestroyed ) return Missing( name );
		if ( name == "motion.samples" || name != "motion.read" && args.Count > 1 )
		{
			var track = _feed is null || !_feed.IsValid() ? null : _feed.Track( player, body );
			if ( track is null ) return Missing( name );
			if ( name == "motion.samples" ) return SBDataValue.Int( track.Count );
			if ( name == "motion.path" ) return SBDataValue.Text( track.Path( Read( args[1] ) ) );
			if ( name == "motion.at" ) return SBDataValue.Number( track.TimeAt( SuperuserArgumentParser.ReadInteger( args[1].Text ) ) );
			if ( name == "motion.nearest" || name == "motion.contactAt" ) return SBDataValue.Number( Scan() ? track.Distance( args, name == "motion.contactAt" ) : -1 );
			return track.Sample( name, Read( args[1] ) );
		}
		var controller = Controller( body, player );
		if ( controller is null ) return Missing( name );
		if ( name == "motion.read" ) return SBDataValue.Text( Field( player, body, controller, args[1].Text ) );
		switch ( name )
		{
			case "motion.root": return SBDataValue.Bool( controller.GameObject == controller.GameObject.Root );
			case "motion.seated": return SBDataValue.Bool( controller.Mode is Sandbox.Movement.SitMoveMode );
			case "motion.crouched": return SBDataValue.Bool( controller.IsDucking );
			case "motion.grounded": return SBDataValue.Bool( controller.IsOnGround );
			case "motion.finite": return SBDataValue.Bool( float.IsFinite( controller.EyeAngles.pitch ) && float.IsFinite( controller.EyeAngles.yaw ) );
			case "motion.pitch": return Scalar( controller.EyeAngles.pitch );
			case "motion.yaw": return Scalar( controller.EyeAngles.yaw );
			case "motion.limit": return Scalar( controller.PitchClamp );
			case "motion.reach": return Scalar( controller.ReachLength );
			case "motion.coyote": return Scalar( controller.CoyoteTime );
			case "motion.eye": return Point( controller.EyePosition );
			case "motion.offset": return Point( controller.CameraOffset );
			case "motion.velocity": return Point( controller.Velocity );
			case "motion.wish": return Point( controller.WishVelocity );
		}
		throw new Exception( "Unknown motion query." );
	}

	public static PlayerController Controller( GameObject body, Connection player )
	{
		var controller = body.Components.Get<PlayerController>( FindMode.EnabledInSelfAndDescendants );
		return controller is not null && controller.IsValid() && controller.Network.Owner == player ? controller : null;
	}

	string Field( Connection player, GameObject body, PlayerController controller, string field )
	{
		switch ( field )
		{
			case "position": return Encode( controller.WorldPosition );
			case "velocityZ": return Number( controller.Velocity.z );
			case "groundVelocity": return Encode( controller.GroundVelocity );
			case "gravity": return Number( body.Scene.PhysicsWorld.Gravity.z );
			case "speed": return Number( Math.Max( controller.WalkSpeed, controller.RunSpeed ) );
			case "jump": return Number( controller.JumpSpeed );
			case "finite":
				var angles = controller.EyeAngles;
				return Bool( controller.WorldPosition.IsFinite && controller.Velocity.IsFinite && controller.WishVelocity.IsFinite
					&& float.IsFinite( angles.pitch ) && float.IsFinite( angles.yaw ) && float.IsFinite( angles.roll ) && controller.EyePosition.IsFinite );
			case "water": return Bool( controller.IsSwimming );
			case "ladder": return Bool( controller.IsClimbing );
			case "mode":
				if ( _feed is not null && _feed.IsValid() && _feed.Field( body, "noclip" ) == "true" ) return "noclip";
				if ( controller.Mode is Sandbox.Movement.MoveModeWalk ) return "walk";
				if ( controller.Mode is Sandbox.Movement.MoveModeSwim ) return "swim";
				if ( controller.Mode is Sandbox.Movement.MoveModeLadder ) return "ladder";
				if ( controller.Mode is Sandbox.Movement.SitMoveMode ) return "seated";
				return controller.Mode is null ? "" : "other";
			case "jumpDown": case "leftDown": case "rightDown":
				return !PrivateRead( _script ) || _feed is null || !_feed.IsValid() ? "" : _feed.Field( body, field );
			case "noclip": case "allowed": case "vehicle": case "physics":
				return _feed is null || !_feed.IsValid() ? "" : _feed.Field( body, field );
			case "body": case "changes": case "noclipAt": case "movedAt":
				var track = _feed is null || !_feed.IsValid() ? null : _feed.Track( player, body );
				if ( track is null ) return "";
				if ( field == "body" ) return track.Key;
				if ( field == "changes" ) return SuperuserArgumentParser.Whole( track.Changes );
				var at = field == "noclipAt" ? track.NoclipAt : track.MovedAt;
				return at < 0 ? "" : Number( at );
		}
		return "";
	}

	bool Scan()
	{
		var now = RealTime.NowDouble;
		if ( now >= _scanWindow ) { _scanWindow = now + 0.1; _scans = 0; }
		return ++_scans <= 32;
	}
}
