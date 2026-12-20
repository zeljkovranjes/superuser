using System.Globalization;
using static SBDataValue;

// Only the game observations and command context are fixtures.
var folder = Path.GetFullPath( "../../../../../../modules/basicanticheat", AppContext.BaseDirectory );
var files = new[] { "main.sbreen", "network.sbreen", "training.sbreen" }
    .ToDictionary( file => file, file => File.ReadAllText( Path.Combine( folder, file ) ) );
var result = SBCompiler.Project( files );
if ( result.Program is null ) throw new Exception( string.Join( "\n", result.Diagnostics.Select( d => $"{d.File}:{d.Line}:{d.Column}: {d.Message}" ) ) );
new TrainingTrace( result.Program ).Exercise();

sealed class TrainingTrace( SBProgram program ) : SBHost
{
    static readonly SBValue Subject = new( "player", "76561198000000123" );
    static readonly SBValue Victim = new( "player", "76561198000000456" );
    static readonly SBValue Reviewer = new( "player", "76561198000000789" );
    const string Evidence = "eaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    string gunKey = "local-gun";
    const string SecretName = "sample-user-content";
    readonly SBBuffers buffers = new();
    readonly SBTrainingWire wire = new( new SuperuserRemoteText(), new string( 'a', 64 ), "test", "trace" );
    readonly ILookup<string, SBHandler> events = program.Events.OrderByDescending( e => e.Priority ).ToLookup( e => e.Name );
    readonly Dictionary<string, SBValue> settings = program.Settings.ToDictionary( s => "settings." + s.Name, s => new SBValue( s.Type == "enum" ? "string" : s.Type, s.Default ) );
    readonly List<List<SBValue>> submitted = new();
    int calls, peakCalls, peakMemory, peakSteps, outcomes, handlers, frame;
    double now = 100, random;
    bool enabled, optedOut, reject, refuse, noPing, stationary, missingInput;
    string epoch = "first", review = "", reviewer = "";
    static void Require( bool condition, string reason ) { if ( !condition ) throw new Exception( reason ); }

    void Run( SBHandler handler, SBValue[] values )
    {
        calls = 0;
        var locals = new Dictionary<string, SBValue>();
        if ( handler.Perm != "" ) locals["caller"] = Reviewer;
        for ( int i = 0; i < values.Length; i++ ) locals[handler.Args[i].Name] = values[i];
        var vm = new SBVm();
        vm.Execute( handler, locals, this );
        handlers++;
        peakMemory = Math.Max( peakMemory, vm.Allocated );
        peakSteps = Math.Max( peakSteps, vm.Used );
        peakCalls = Math.Max( peakCalls, calls );
    }

    void Fire( string name, params SBValue[] values )
    {
        foreach ( var handler in events[name] ) Run( handler, values );
    }

    void Feedback()
    {
        reject = false;
        Run( program.Commands.Single( c => c.Name == "acfeedback" ), [Text( Evidence )] );
    }

    void Tick( int n, bool combat = false )
    {
        for ( int i = 0; i < n; ++i )
        {
            frame++;
            now = 100 + frame / 10.0;
            if ( combat )
            {
                Fire( "combat.fired", Subject, Text( gunKey ) );
                Fire( "combat.strike", Subject );
                Fire( "observe.hurt", Victim, Text( Subject.Text ), Number( 10 ) );
                Fire( "observe.trace", Subject, Text( "0,0,0" ), Text( "50,0,0" ), Text( "miss" ) );
                Fire( "combat.ammo", Subject, Text( gunKey ) );
            }
            Fire( "motion.sample", Subject, Number( now ) );
        }
    }

    public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
    {
        calls++;
        if ( name == "settings.training_opt_out" ) return Bool( optedOut );
        if ( name == "training.enabled" ) return Bool( enabled );
        Require( enabled && !optedOut, $"Ungated operation: {name}" );
        if ( name == "training.epoch" ) return Text( epoch );
        if ( name == "training.submit" )
        {
            Require( args[0] == Subject, "No typed subject" );
            foreach ( var item in args.Skip( 1 ) )
                Require( !item.Text.Contains( SecretName ) && !item.Text.Contains( "local-" ) && !item.Text.Contains( Subject.Text ) && !item.Text.Contains( Victim.Text ), "Identity or user text in submission" );
            var serialized = wire.Sample( 100000, Subject.Text, args[1].Text, args[2].Text, args[3].Text, args[4].Text, args[5].Text, args[6].Text, args[7].Text );
            Require( serialized != null && !serialized.Contains( Subject.Text ), "Sample rejected or subject not pseudonymized" );
            submitted.Add( args );
            return Bool( !refuse );
        }
        if ( name == "training.outcome" )
        {
            Require( args[0].Text == Evidence && args[1].Text == review, "Unlinked outcome" );
            outcomes++;
            return Bool( true );
        }
        if ( name.StartsWith( "settings." ) ) return settings[name];
        if ( name.StartsWith( "buffer." ) ) return buffers.Call( name, args, now );
        if ( name.StartsWith( "text." ) ) return SBDataText.Call( name, args );
        if ( name.StartsWith( "math." ) ) return SBMath.Call( name, args );
        if ( name.StartsWith( "space." ) ) return SBSpaceValues.Call( name, args );
        return name switch
        {
            "motion.read" => Text( args[1].Text switch {
                "body" => "body", "position" => stationary ? "0,0,0" : SBGeometry.Point( frame * frame / 10.0, frame * 0.5, 0 ), "finite" => "true",
                "ping" => noPing ? "" : "48", "changes" => frame.ToString(), "jumpDown" => missingInput ? "" : Bool( frame % 5 == 0 ).Text,
                "leftDown" => "true", "rightDown" or "water" or "vehicle" or "noclip" or "ladder" => "false", _ => "" } ),
            "motion.velocity" => Text( stationary ? "0,0,0" : SBGeometry.Point( 2 * frame, 5, 0 ) ), "motion.grounded" => Bool( frame % 5 == 0 ),
            "motion.pitch" => Number( frame % 20 ), "motion.yaw" => Number( (174 + frame * 2 + 180) % 360 - 180 ),
            "motion.finite" => Bool( true ), "motion.crouched" or "peers.host" => Bool( false ),
            "player.id" => Text( args[0].Text ), "player.rank" => Text( "player" ), "player.name" => Text( SecretName ),
            "server.clock" or "clock.simulation" => Number( now ), "clock.random" => Number( random ),
            "clock.fixed" => Number( args[0].Text == "0" ? now : now - 0.017 ),
            "metrics.ping" => Int( 48 ), "metrics.frameMs" => Number( 12.3 ), "metrics.tickRate" => Number( 60 ),
            "combat.active" => Text( gunKey ), "combat.tag" => Bool( args[0].Text == "bullet" ),
            "combat.read" => Text( args[1].Text switch {
                "id" => args[0].Text, "package" => SecretName, "kind" => "hitscan", "delay" => "0.2", "pellets" => "8", "max1" => "30",
                "spreadBase" or "spreadCurrent" or "spreadGrowth" or "recoil" or "recoilYaw" => "1.2,0.5,0",
                "adsScale" => "0.5", "range" => "95", "spreadScale" => frame.ToString(), "automatic" or "usesClip1" or "primaryDown" or "penetration" => "true", "reloading" => "false", _ => "" } ),
            "combat.hit" => Text( args[0].Text switch { "shooter" => Subject.Text, "victim" => "unit", "origin" => "0,0,0", "position" => "100,0,0", "weapon" => gunKey, _ => "" } ),
            "sight.ray" or "sight.hit" => Bool( true ), "sight.dynamic" or "sight.solid" => Bool( false ), "sight.fraction" => Number( 0.75 ),
            "sight.angle" => Number( 12.25 ), "evidence.append" => Text( Evidence ), "hooks.emit" => null,
            "evidence.field" => Text( args[1].Text switch { "category" => "anticheat", "status" => review, "reviewer" => reviewer, "banned" => "false", _ => "" } ),
            "command.reject" => Denied(),
            _ => throw new Exception( $"Unexpected VM request: {name}" )
        };
    }

    SBValue Denied() { reject = true; return null; }
    static double[][] Frames( List<SBValue> row ) => row[4].Text.Split( ';' ).Select( f => f.Split( ',' ).Select( s => double.Parse( s, CultureInfo.InvariantCulture ) ).ToArray() ).ToArray();

    public void Exercise()
    {
        Tick( 41, true ); enabled = true; optedOut = true; Tick( 41, true );
        Require( submitted.Count == 0 && buffers.Size == 0, "Disabled collection" );
        optedOut = false; Tick( 20 ); epoch = "next"; Tick( 24 );
        Require( submitted.Count == 0, "Pre-consent frames survived epoch change" );
        Tick( 17 );
        Require( submitted.Count == 1 && submitted[0][2].Text == "baseline" && submitted[0][1].Text == "", "Missing sampled baseline" );
        var frames = Frames( submitted[0] );
        Require( frames.Length == 8 && frames.Sum( f => f[0] ) == 4000 && frames.All( f => f.Length == 42 ), "Invalid 4-second feature shape" );
        Require( frames.All( f => f[4] > 0 && f[7] == 20 && f[11] == 10 && f[16] == 48 && f[17] == -1 && f[19] == 0 && f[22] == -1 ), "Wrong movement, acceleration, yaw wrap or network values" );
        var gun = submitted[0][5].Text.Split( ',' );
        Require( gun.Length == 24 && gun.Take( 3 ).All( h => SBTrainingWire.Hex( h, 64 ) ) && gun[3] == "200" && gun[4] == "300" && gun[6] == "8" && gun[9] == "0.6", "Wrong weapon fingerprint" );
        random = 1; noPing = true;
        Tick( 10, true ); Fire( "peers.request", Subject, Int( 500 ) ); Tick( 30, true );
        Require( submitted.Count == 2 && submitted[1][1].Text == Evidence && submitted[1][2].Text == "flood" && submitted[1][3].Text == "3" && submitted[1][7].Text == "3", "Lost flagged journal reference or VL" );
        frames = Frames( submitted[1] );
        Require( frames.All( f => f[16] == -1 && f[19] == 5 && f[20] == 5 && f[21] == 100 && f[22] == 12.25 && f[23] == 100 && f[32] == 25 && f[33] == 5 && f[34] >= 512 && f[35] == 1.2 ), "Wrong confirmed damage, shot timing, geometry or weapon state" );
        Require( outcomes == 0, "Finding implied guilt" );
        review = "confirmed_kick"; Feedback(); Require( reject, "Accepted another staff member's review" );
        reviewer = Reviewer.Text; review = "confirmed_ban"; Feedback(); Require( reject, "Accepted unlinked ban" );
        review = "suspicious"; Feedback(); Require( reject && outcomes == 0, "Accepted unconfirmed label" );
        review = "staff_dismissed_false_positive"; Feedback(); Require( !reject && outcomes == 1, "Missing authorized dismissal" );
        random = 0; Tick( 40 ); Require( submitted.Count == 2, "Elevated VL became a clean baseline" );
        buffers.Call( "buffer.clear", [Text( "v" + Subject.Text )], now );
        random = 1; Tick( 40 ); Require( submitted.Count == 2, "Baseline lottery ignored" );
        random = 0; refuse = true; Tick( 40 ); refuse = false; Tick( 40 );
        Require( submitted.Count == 4, "Refusal stalled subsequent windows or caused a retry burst" );
        Require( submitted[0][5].Text == submitted[3][5].Text && gun[17] == "1", "Dynamic spread polluted fingerprint or missed follow-through" );
        stationary = true; Tick( 80, true );
        Require( submitted.Count == 5, "Flat movement loop submitted despite varying combat counters" );
        stationary = false; missingInput = true;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Tick( 400, true );
        clock.Stop();
        Require( submitted.Count == 15 && Frames( submitted.Last() ).All( f => f[24] == -1 ), "Lost sustained samples or invented jump measurements" );
        Console.WriteLine( $"400 combat + motion ticks: {clock.ElapsedMilliseconds} ms in dotnet fixture (not live game timing)" );
        Tick( 20, true ); gunKey = "local-sidearm"; Tick( 20, true );
        var mixed = Frames( submitted.Last() );
        Require( submitted.Count == 16 && submitted.Last()[5].Text != submitted[0][5].Text && mixed.Take( 4 ).All( f => f[19] == -1 && f[20] == -1 ) &&
            mixed.Skip( 4 ).All( f => f[19] == 5 && f[20] == 5 ), "Weapon switch blocked a window or mixed combat measurements" );
        Fire( "leave", Subject );
        Require( !Enumerable.Range( 0, buffers.Size ).Any( i => buffers.Key( i ).StartsWith( "training:" ) ), "Training data survived disconnect" );
        Console.WriteLine( $"PASS: {handlers} VM handlers, {submitted.Count} window attempts; peak {peakCalls} host calls, {peakSteps} steps, {peakMemory} VM bytes" );
    }
}
