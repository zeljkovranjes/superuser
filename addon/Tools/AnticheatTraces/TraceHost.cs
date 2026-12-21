using static SBDataValue;
using static SuperuserArgumentParser;

readonly record struct Finding( double At, string Check, double VL, string Details );

// Only the engine observations, command admission and output sinks are fixtures. The compiler,
// VM (including its instruction and host-call limits), buffers, geometry, text and math are Core.
sealed partial class TraceHost : SBHost
{
	SBValue Player = new( "player", "76561198000000123" );
	static readonly SBValue Staff = new( "player", "76561198000000456" );
	static readonly SBValue Victim = new( "player", "76561198000000789" );
	static readonly SBValue Weapon = Text( "weapon-1" );
	const string WeaponId = "trace_rifle";
	const double Origin = 120;
	readonly SBBuffers buffers;
	readonly SuperuserRateLimiter journal = new( 12, 2 );
	readonly Dictionary<string, SBValue> settings;
	readonly ILookup<string, SBHandler> events;
	readonly SBProgram program;
	readonly Scenario scenario;
	readonly Link link;
	readonly (double At, Pose Value)[] history = new (double, Pose)[512];
	int samples;
	int Count => Math.Min( samples, history.Length );
	(double At, Pose Value) At( int back ) => history[(samples - 1 - back) % history.Length];
	Pose pose;
	double clock, simulation, frameMs, lastNoclip = -1, lastMoved = -1;
	int changes, calls, ping, body;
	bool impact, trace;
	double signalWindow, firstAlert = double.PositiveInfinity;
	int signals, entries;
	public int Exemptions, Resets, Cancellations;
	public bool AlertsEnabled = true;
	public readonly List<Finding> Findings = new();
	public int Alerts, Handlers, MaxSteps, MaxCalls;
	public double HalfLife => ReadNumber( settings["half_life"].Text );

	public TraceHost( SBProgram program, Scenario scenario, Link link, string preset )
	{
		this.program = program;
		buffers = new SBBuffers( program.Capabilities.Contains( "archive.save" ) );
		this.scenario = scenario;
		this.link = link;
		settings = program.Settings.ToDictionary( s => s.Name, s => new SBValue( s.Type == "enum" ? "string" : s.Type, s.Default ) );
		if ( preset != null ) settings["preset"] = Text( preset );
		if ( scenario.Bypass ) settings["ranks"] = Text( "builder,member" );
		if ( scenario.Blocked )
		{
			settings["wall"] = Bool( true );
			settings["solid_weapons"] = Text( scenario.Penetrating ? "other_rifle" : WeaponId );
		}
		events = program.Events.OrderByDescending( e => e.Priority ).ToLookup( e => e.Name );
	}

	public void Frame( double elapsed, double sim, Pose p )
	{
		var now = Origin + elapsed;
		frameMs = clock == 0 ? 1000.0 / link.Frames : (now - clock) * 1000;
		clock = now;
		simulation = Origin + sim;
		pose = p;
		ping = link.RTT( elapsed );
		if ( body != p.Body )
		{
			body = p.Body;
			samples = 0;
			lastNoclip = lastMoved = -1;
			changes = 0;
		}
		if ( !double.IsFinite( p.X ) || !double.IsFinite( p.Z ) ) { samples = 0; return; }
		if ( samples > 0 )
		{
			var last = At( 0 );
			if ( now < last.At + 0.01 ) return;
			if ( last.Value.X != p.X || last.Value.Z != p.Z ) changes++;
		}
		if ( p.Mode == "noclip" ) lastNoclip = now;
		history[samples++ % history.Length] = (now, p);
	}

	// Isolate per-script state pressure from delivery effects. Each actor has its own session,
	// an identical stationary body, one pre-admission request and one ordinary volley.
	public int FullBuffers { get; private set; }
	public int BufferKeys => (int)ReadInteger( buffers.Call( "buffer.size", [], clock ).Text );
	public void Select( int actor ) => Player = new( "player", Whole( 76561198000100000L + actor ) );
	public void Sample() => Event( "motion.sample", Player, Number( clock ) );
	public void EnableVeto() => settings["cancel"] = Bool( true );
	public void Request( int count ) => Event( "peers.request", Player, Int( count ) );
	public void ExemptionHook( string sender )
	{
		settings["trusted"] = Text( "arena@1.0.0" );
		Event( "hooks.request", Text( sender ), Player, Text( "exempt" ), Text( "movement:5" ) );
	}
	public void Leave() => Event( "leave", Player );
	public void Blast() => Event( "combat.blast", Text( "0,0,0" ), Number( 256 ) );
	public void Fire()
	{
		Event( "combat.fired", Player, Weapon );
		if ( scenario.HitDistance > 0 && !Event( "combat.damage" ) && !Event( "combat.strike", Player ) )
			Event( "observe.hurt", Victim, Text( Player.Text ), Number( 25 ) );
	}
	public void Impact()
	{
		impact = true;
		if ( !Event( "combat.damage" ) ) Event( "observe.hurt", Player, Text( "" ), Number( 25 ) );
		impact = false;
	}
	public void Move()
	{
		lastMoved = clock;
		Event( "motion.moved", Player );
	}

	bool Event( string name, params SBValue[] values )
	{
		var prior = Cancellations;
		foreach ( var handler in events[name] )
		{
			Run( handler, values );
			if ( Cancellations != prior ) return true;
		}
		return false;
	}

	public void Command( string name )
	{
		var handler = program.Commands.Single( c => c.Name == name );
		if ( handler.Perm != "basicanticheat.manage" || !handler.Immunity || !SBDataValue.LocalPermission( program, handler.Perm ) )
			throw new Exception( $"Missing staff permission/immunity: {name}" );
		// The command dispatcher itself needs the engine. Use the addon's real rank resolver on
		// the compiled declarations; a refused command must never be passed on to SBVm.
		const string reviewer = "76561198000000321";
		const string peer = "76561198000000654";
		var ranks = SuperuserDefaultRanks.Create();
		foreach ( var (permission, group) in program.PermissionRanks )
			if ( group != "" ) ranks.Group( group ).Allow( permission );
		ranks.AddUser( new SuperuserRankUser( Staff.Text ).Join( "admin" ) );
		ranks.AddUser( new SuperuserRankUser( reviewer ).Join( "moderator" ) );
		ranks.AddUser( new SuperuserRankUser( peer ).Join( "admin" ) );
		var access = new SuperuserRankResolver( ranks, new SuperuserOwners(), program.Permissions, false );
		if ( access.Explain( Player.Text, "basicanticheat.review" ).IsAllowed ||
			!access.Explain( reviewer, "basicanticheat.review" ).IsAllowed ||
			access.MayAct( reviewer, handler.Perm, Player.Text ).IsAllowed ||
			access.MayAct( Staff.Text, handler.Perm, peer ).IsAllowed ||
			!access.MayAct( Staff.Text, handler.Perm, Player.Text ).IsAllowed )
			throw new Exception( $"Incorrect staff access for {name}" );
		Run( handler, [Player] );
	}

	void Run( SBHandler handler, SBValue[] args )
	{
		if ( handler.Gate != "" && handler.Gate.Split( '&' ).Any( key => settings[key].Text != "true" ) ) return;
		var locals = new Dictionary<string, SBValue>();
		if ( handler.Perm != "" ) locals["caller"] = Staff;
		if ( profile != null ) profile.Actor = handler.Perm == "" ? "" : Staff.Text;
		for ( int i = 0; i < Math.Min( args.Length, handler.Args.Count ); i++ ) locals[handler.Args[i].Name] = args[i];
		if ( clock >= signalWindow ) { signalWindow = clock + 5; signals = 0; }
		trace = false;
		calls = 0;
		var vm = new SBVm();
		vm.Execute( handler, locals, this );
		MaxSteps = Math.Max( MaxSteps, vm.Used );
		MaxCalls = Math.Max( MaxCalls, calls );
		Handlers++;
	}

	string Field( string key ) => key switch
	{
		"body" => pose.Body == 0 ? "" : pose.Body.ToString( "x32" ),
		"position" => SBGeometry.Point( pose.X, 0, pose.Z ),
		"finite" => Bool( pose.Finite ).Text,
		"velocityZ" => Format( pose.Vz ),
		"groundVelocity" => SBGeometry.Point( scenario.GroundSpeed, 0, 0 ),
		"speed" => "470",
		"jump" => "340",
		"physics" => "false",
		"noclip" => Bool( pose.Mode == "noclip" ).Text,
		"allowed" => Bool( pose.Allowed ).Text,
		"water" => Bool( pose.Mode == "swim" ).Text,
		"ladder" => Bool( pose.Mode == "ladder" ).Text,
		"vehicle" => Bool( pose.Mode == "seated" ).Text,
		"mode" => pose.Mode,
		"gravity" => Format( pose.Gravity ),
		"changes" => Whole( changes ),
		"ping" => Whole( ping ),
		"tick" => Whole( link.Tick ),
		"noclipAt" => lastNoclip < 0 ? "" : Format( lastNoclip ),
		"movedAt" => lastMoved < 0 ? "" : Format( lastMoved ),
		_ => ""
	};

	SBValue Angle( string name, List<SBValue> args )
	{
		var p = pose;
		if ( args.Count > 1 )
		{
			var at = ReadNumber( args[1].Text );
			var back = 0;
			while ( back < Count && At( back ).At > at + 1e-9 ) back++;
			if ( back == Count || at > At( 0 ).At + 1e-9 ) return name == "motion.finite" ? Bool( false ) : Number( 0 );
			var (t, a) = At( back );
			p = a;
			if ( back > 0 && at > t + 1e-9 )
			{
				var (next, b) = At( back - 1 );
				var f = (at - t) / (next - t);
				var dy = (b.Yaw - a.Yaw) % 360;
				p = a with { Pitch = a.Pitch + f * (b.Pitch - a.Pitch), Yaw = a.Yaw + f * (dy > 180 ? dy - 360 : dy < -180 ? dy + 360 : dy) };
			}
		}
		if ( name == "motion.finite" ) return Bool( double.IsFinite( p.Pitch ) && double.IsFinite( p.Yaw ) );
		return Number( name == "motion.pitch" ? p.Pitch : p.Yaw );
	}

	static double Separation( List<SBValue> args )
	{
		double Radians( int i ) => ReadNumber( args[i].Text ) * Math.PI / 180;
		var a = Radians( 0 );
		var b = Radians( 2 );
		var dot = Math.Sin( a ) * Math.Sin( b ) + Math.Cos( a ) * Math.Cos( b ) * Math.Cos( Radians( 1 ) - Radians( 3 ) );
		return Math.Acos( Math.Clamp( dot, -1, 1 ) ) * 180 / Math.PI;
	}

	SBValue Hit( string key )
	{
		var yaw = pose.Yaw * Math.PI / 180;
		var d = scenario.HitDistance;
		return Text( key switch
		{
			"target" => impact ? Player.Text : Victim.Text,
			"shooter" or "source" => impact ? "" : Player.Text,
			"weapon" => impact ? "" : Weapon.Text,
			"origin" => SBGeometry.Point( pose.X, 0, pose.Z + 64 ),
			"position" => SBGeometry.Point( pose.X + d * Math.Cos( yaw ), d * Math.Sin( yaw ), pose.Z + 64 ),
			_ => ""
		} );
	}

	SBValue Append( List<SBValue> args )
	{
		if ( args[0].Text != Player.Text || args[1].Text != "anticheat" ) throw new Exception( "Unexpected evidence subject or category" );
		if ( !journal.Allow( "writes", clock, 1 ) ) return Text( "" );
		var fields = args[2].Text.Split( " | " );
		if ( fields[0] == "reset" ) Resets++;
		else if ( fields[0] == "exempt" ) Exemptions++;
		else if ( fields[0] != "revoke" )
		{
			var vl = double.Parse( fields[1].Split( ' ' )[0] );
			Findings.Add( new( clock - Origin, fields[0], vl, args[3].Text ) );
		}
		var id = "e" + (++entries).ToString( "x32" );
		profile?.Record( id, args[2].Text, args[3].Text );
		return Text( id );
	}

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		calls++;
		if ( name.StartsWith( "settings." ) ) return settings[name[9..]];
		if ( name.StartsWith( "buffer." ) )
		{
			var result = buffers.Call( name, args, clock );
			if ( name == "buffer.push" && result.Text == "false" ) FullBuffers++;
			return result;
		}
		if ( name.StartsWith( "math." ) ) return SBMath.Call( name, args );
		if ( name.StartsWith( "space." ) ) return SBSpaceValues.Call( name, args );
		if ( name.StartsWith( "text." ) ) return SBDataText.Call( name, args );
		switch ( name )
		{
			case "training.enabled": return Bool( false );
			case "server.clock": return Number( clock );
			case "clock.simulation": return Number( simulation );
			case "clock.random": return Number( 0.5 );
			case "pulse.send": return Probe( args );
			case "metrics.tickRate": return Number( link.Tick );
			case "metrics.frameMs": return Number( frameMs );
			case "metrics.ping": return Int( ping );
			case "motion.read": return Text( Field( args[1].Text ) );
			case "motion.root": return Bool( true );
			case "motion.grounded": return Bool( pose.Ground );
			case "motion.seated": return Bool( pose.Mode == "seated" );
			case "motion.velocity": return Text( SBGeometry.Point( pose.Vx, 0, pose.Vz ) );
			case "motion.eye": return Text( SBGeometry.Point( pose.X, 0, pose.Z + 64 ) );
			case "motion.limit": return Number( 89 );
			case "motion.samples": return Int( Count );
			case "motion.at":
				var back = ReadInteger( args[1].Text );
				return Number( back < 0 || back >= Count ? -1 : At( (int)back ).At );
			case "motion.finite": case "motion.pitch": case "motion.yaw": return Angle( name, args );
			case "peers.host": return Bool( false );
			case "peers.session": return Text( ReadInteger( Player.Text ).ToString( "x32" ) );
			case "player.id": return Text( Handle( args[0] ) );
			case "player.rank": return Text( args[0].Text == Staff.Text ? "admin" : "member" );
			case "player.name": return Text( args[0].Text == Staff.Text ? "Staff" : "Runner" );
			case "combat.read": return Text( args[0].Text != Weapon.Text ? "" : args[1].Text switch
			{
				"id" => WeaponId, "delay" => Format( scenario.WeaponDelay ), "range" => "1024", _ => ""
			} );
			case "combat.hit": return Hit( args[0].Text );
			case "combat.tag": return Bool( args[0].Text == (impact ? "impact" : "bullet") );
			case "sight.angle": return Number( Separation( args ) );
			case "sight.ray": trace = true; return Bool( true );
			case "sight.hit": return Bool( trace && scenario.Blocked );
			case "sight.end": return Text( trace && scenario.Blocked ? SBGeometry.Point( scenario.HitDistance / 2, 0, 64 ) : Hit( "position" ).Text );
			case "sight.fraction": return Number( !trace ? -1 : scenario.Blocked ? 0.5 : 1 );
			case "sight.solid": case "sight.dynamic": return Bool( false );
			case "evidence.append": return Append( args );
			case "event.cancel":
				if ( settings["cancel"].Text != "true" || firstAlert >= clock || Findings.Count == 0 || Findings[^1].Check is not ("reach" or "wall") )
					throw new Exception( "Hit veto without opt-in, prior staff signal and range or cover evidence" );
				Cancellations++;
				return null;
			case "hooks.emit":
				if ( !program.Exports.Contains( args[0].Text ) || args[1].Text.Length > 1024 ) throw new Exception( "Invalid hook" );
				signals++;
				return null;
			case "evidence.alert":
				if ( args[0].Text != "basicanticheat.review" || !LocalPermission( program, args[0].Text ) ) throw new Exception( "Unscoped alert" );
				if ( signals++ >= 8 || !AlertsEnabled ) return Bool( false );
				Alerts++;
				firstAlert = Math.Min( firstAlert, clock );
				if ( profile != null && args.Count == 4 ) profile.Alert( args[2].Text, args[3].Text );
				return Bool( true );
			default:
				if ( profile != null ) return profile.Call( name, args );
				return base.Call( name, args, named ); // Includes any attempted automatic sanctions or vetoes.
		}
	}
}
