using static SBDataValue;
using static TraceHost;

static void Check( bool ok, string message )
{
	if ( !ok ) throw new Exception( message );
}
static SBProgram Load( string id )
{
	var root = Path.GetFullPath( "../../../../../../modules/" + id, AppContext.BaseDirectory );
	var files = Directory.GetFiles( root, "*.sbreen" ).ToDictionary( Path.GetFileName, File.ReadAllText );
	var result = SBCompiler.Project( files );
	foreach ( var d in result.Diagnostics ) Console.Error.WriteLine( $"{d.File}:{d.Line}:{d.Column} {d.Message}" );
	if ( result.Program is null ) throw new Exception( "Cannot compile " + id );
	var source = SBCompiler.Join( files );
	Console.WriteLine( $"{id} {SBCompiler.Bytes( source )} bytes, {new SBLexer( source ).Scan().Count - 1} tokens" );
	return result.Program;
}
var module = Load( "replaysystem" );
var provider = Load( "basicanticheat" );
Check( module.Requires == provider.Id && module.Game == "" && SBHooks.Problem( module, provider.Id, null ) != "", "Missing provider accepted" );
Check( SBHooks.Problem( module, provider.Id, provider ) == "", "Live provider incompatible" );
provider.Version = "1.0.0";
Check( SBHooks.Problem( module, provider.Id, provider ) != "", "Obsolete provider accepted" );
var host = new TraceHost( module ) { Prop = "held", Weapon = "pistol" };
host.Settings["checks"] = Text( "rapid, speed" );
for ( int i = 0; i <= 361; i++ )
{
	double t = i / 10.0;
	host.Pose( t, Subject );
	if ( i == 300 )
	{
		host.Pose( t, Nearby ); host.Pose( t, Far );
		host.Flag( 5.99, "speed" ); host.Flag( 99, "hover" );
		host.Settings["flags"] = Bool( false ); host.Flag( 99, "speed" );
		host.Settings["flags"] = Bool( true ); host.Flag( 6, "speed" );
		host.Event( "combat.fired", Subject, Text( "pistol" ) );
		host.Event( "observe.push", Subject, Text( "held" ) );
		host.Event( "observe.tool", Subject, Text( "paint" ) );
		foreach ( var kind in new[] { "tool", "miss", "head", "limb" } )
			host.Event( "observe.trace", Subject, Text( "0,0,60" ), Text( "100,0,60" ), Text( kind ) );
	}
	if ( i is 299 or 300 ) host.Event( "observe.projectile", Subject, Text( "shell" ) );
	host.Tick( t );
	if ( i < 360 ) Check( host.Saved.Count == 0, "Saved outside filters or before post-roll" );
}
Check( host.Saved.Count == 2 && host.Saved[1].Entry.Badge == "Prop push", "Wrong trigger set" );
var clip = host.Saved[0];
Check( clip.Entry.Event == "e42" && clip.Entry.Target == Subject.Text && clip.Entry.Start == 18 && clip.Entry.End == 36, "Incident ID or timestamp drift" );
string Actor( SBValue who ) => "a" + who.Text + ":pose";
Check( clip.Stream( Actor( Subject ) ).Count == 181 && clip.Stream( Actor( Nearby ) ) != null && clip.Stream( Actor( Far ) ) == null, "History or radius mismatch" );
Console.WriteLine( $"Flag + push: {clip.Streams.Count} streams, {clip.Entry.Bytes} bytes. Peak host handler {host.PeakSteps} steps / {host.PeakCalls} calls." );
var run = host.Open( clip.Entry );
void Frame( string action = "", double value = 0, double delta = 0 ) => Check( run.Frame( delta, action, value ), "Unexpected close" );
SBPreviewDraw Draw( string name ) => run.Draws.First( d => d.Name == "preview." + name );
void Press( string key, double delta = 0 )
{
	Check( run.Press( key ), "Unbound shortcut: " + key );
	Frame( delta: delta );
}
Frame();
Check( Draw( "scenery" ).Text( 0 ) == host.MapKey, "Scenery was not scoped to the captured map" );
Check( Draw( "readout" ).Text( 0 ) + Draw( "readout" ).Text( 1 ) == "00:00.0 / 00:18.0", "Initial clock format" );
var card = Draw( "card" );
Check( card.Text( 1 ) == "Runner" && card.Text( 2 ) == Subject.Text && card.Text( 3 ) == "#92cbd8" && card.Text( 4 ) == "Flag: speed · 6 VL"
	&& card.Text( 5 ) == "danger" && card.Text( 6 ).Contains( "48 ms" ) && card.Text( 6 ).Contains( "pistol" ) && card.Text( 6 ).Contains( "1.234567x" ), "Missing or stale subject metadata" );
Frame( "collapse", 1 );
Check( Draw( "card" ).Text( 7 ) == "true" && Draw( "scrub" ).Number( 1 ) == 18, "Collapsing the card lost transport" );
Frame( "collapse", 0 );
Press( "h" );
Check( !run.Draws.Any( d => d.Name is "preview.card" or "preview.scrub" or "preview.icon" or "preview.label" or "preview.mark" or "preview.exit" )
	&& run.Draws.Any( d => d.Name == "preview.avatar" ), "HUD toggle left clutter or hid the scene" );
Press( "space" );
Frame( delta: 0.1 );
Press( "h" );
Check( Draw( "scrub" ).Number( 1 ) == 18, "Hidden Space shortcut ignored or repeated" );
for ( int frame = 0; frame <= 100; frame++ )
{
	Frame( "seek", 29.5 + frame * 0.01 );
	var x = Draw( "avatar" ).Point( 2 ).X( 0 );
	Check( Math.Abs( x - (frame - 50) ) < 0.011, $"Interpolation discontinuity at {frame}: {x}" );
}
Frame( "seek", 30.05 ); Frame( "aim", 1 ); Frame( "bounds", 1 );
var actor = Draw( "avatar" );
Check( actor.Point( 2 ).X( 0 ) == 5 && Math.Abs( actor.Point( 3 ).Y( 0 ) ) == 180, "Angle wrapped the long way or body jittered" );
Check( actor.Scale( 4 ).All( axis => Math.Abs( axis - 1.234567 ) < 1e-8 ) && actor.Text( 5 ) == "models/hat.vmdl;models/shirt.vmdl", "Lost scale or clothing" );
Check( Math.Abs( actor.Point( 3 ).Y( 0 ) ) == 180 && run.Draws.Any( d => d.Name == "preview.animate" && d.Text( 0 ) == actor.Text( 0 ) && d.Text( 1 ) == "holdtype:pistol" && d.Text( 2 ).Contains( "duck=1" ) && Math.Abs( d.Number( 3 ) - 0.5 ) < 0.01 ), "Animation blend" );
Check( run.Draws.Any( d => d.Name == "preview.model" && d.Text( 1 ) == "models/gun.vmdl" && d.Text( 2 ) == "1,2,3" && d.Text( 6 ) == "hold_R" ), "Equipped weapon" );
Check( run.Draws.Any( d => d.Name == "preview.model" && d.Text( 0 ) == "p:held" && d.Point( 2 ).X( 0 ) == 35 && d.Text( 4 ) == "2,2,2" ), "Held prop interpolation" );
var tumbling = run.Draws.First( d => d.Name == "preview.model" && d.Text( 0 ) == "p:held" ).Point( 3 );
var expected = SBGeometry.Single( SBTurn.Mix( SBGeometry.Single( "10,170,25" ), SBGeometry.Single( "40,-160,-5" ), 0.5 ) );
Check( Math.Abs( tumbling.X( 0 ) - expected.X( 0 ) ) < 0.05 && Math.Abs( Math.IEEERemainder( tumbling.Y( 0 ) - expected.Y( 0 ), 360 ) ) < 0.05 && Math.Abs( tumbling.Z( 0 ) - expected.Z( 0 ) ) < 0.05,
	$"Tumbling prop turned the wrong way: {tumbling.X( 0 )},{tumbling.Y( 0 )},{tumbling.Z( 0 )} instead of {expected.X( 0 )},{expected.Y( 0 )},{expected.Z( 0 )}" );
Check( run.Draws.Any( d => d.Name == "preview.beam" && d.Point( 0 ).X( 0 ) == 5 && d.Point( 1 ).X( 0 ) == 35 ), "Interpolated grip beam" );
Check( run.Draws.Any( d => d.Name == "preview.beam" && d.Text( 0 ) == "0,0,60" && d.Text( 1 ) == "100,0,60" )
	&& run.Draws.Any( d => d.Name == "preview.mark" && d.Text( 2 ).Contains( "paint" ) ), "Tool trace and marker" );
Check( run.Draws.Any( d => d.Name == "preview.line" && d.Text( 4 ) == "7" && d.Point( 1 ).Y( 0 ) == 100 ), "Dashed eye did not use recorded yaw" );
Check( run.Draws.Any( d => d.Name == "preview.mark" && d.Text( 2 ).Contains( "Head · 45 dmg · 100 u" ) ), "Shot readout" );
foreach ( var color in new[] { "#30e9ff", "#ff3d55", "#f7f8fb", "#ffb343" } )
	Check( run.Draws.Any( d => d.Name == "preview.line" && d.Text( 2 ).StartsWith( color, StringComparison.OrdinalIgnoreCase ) ), "Missing line " + color );
Check( Draw( "box" ).Text( 1 ) == "5,10,0", "Wrong target bounds" );
var tint = Draw( "ring" ).Text( 2 );
var third = Draw( "camera" );
Check( third.Point( 0 ).X( 0 ) > 210 && third.Point( 0 ).Z( 0 ) > 78 && third.Number( 1 ) == 12, "Third-person framing does not follow recorded size" );
Press( "3" ); run.Keys.Add( "w" ); Frame( delta: 0.1 );
Check( Draw( "camera" ).Point( 0 ).X( 0 ) < third.Point( 0 ).X( 0 ) - 30, "Free camera did not move" );
run.Keys.Clear();
Check( Draw( "ring" ).Text( 2 ) == tint && Draw( "scrub" ).Number( 1 ) == 30.05, "Pause drifted" );
Frame( "shots", 0 ); Check( !run.Draws.Any( d => d.Name == "preview.ring" ), "Overlays did not switch off" );
Frame( "shots", 1 ); Press( "1" ); Check( Draw( "camera" ).Point( 0 ).X( 0 ) == 5, "POV drifted" );
Press( "2" ); Check( Draw( "camera" ).Text( 0 ) == third.Text( 0 ), "Third person did not restore" );
Frame( "back" ); Check( Draw( "scrub" ).Number( 1 ) == 25.05, "Back jump" );
Frame( "ahead" ); Frame( "speed", 0 ); Frame( "pause" ); Frame( delta: 0.2 );
Check( Draw( "scrub" ).Number( 1 ) == 30.1 && Draw( "ring" ).Text( 2 ) != tint, "Rate or fade mismatch" );
Frame( "seek", 32.51 ); Check( !run.Draws.Any( d => d.Name == "preview.ring" ), "Impact outlived fade" );
double[] speeds = [0.25, 0.5, 1.0, 2.0];
for ( int i = 0; i < speeds.Length; i++ )
{
	var speed = speeds[i];
	Frame( "seek", 26 ); Frame( "speed", i ); Frame( delta: 0.1 );
	Check( Math.Abs( Draw( "scrub" ).Number( 1 ) - (26 + 0.1 * speed) ) < 1e-6, "Unexpected transport speed" );
}
Check( !run.Frame( 0, "close", 0 ) && run.Closed && run.Draws.Count == 0 && run.Keys.Count == 0, "Leaked preview state" );
Console.WriteLine( "Preview: shortest arc, midpoint, outfit + scale, equipment/props, trajectories, pause/seek/rate, camera, close passed." );
StudioTraces.Timeline( host );
StudioTraces.SparseFrames( module );
StudioTraces.Dense( module );
StudioTraces.Legacy( module );

var sparse = new TraceHost( module ) { Sparse = true, Model = "workshop/custom.vmdl" };
sparse.Pose( 10, Subject );
sparse.Settings["reports"] = Bool( false ); sparse.Event( "report.created", Subject, Text( "report" ) );
sparse.Settings["manual"] = Bool( false ); sparse.Command( "record", Subject );
sparse.Settings["manual"] = Bool( true ); sparse.Command( "record", Subject );
sparse.Tick( 16 );
Check( sparse.Rejections.Count == 1 && sparse.Saved.Single().Entry.Badge == "Manual", "Sparse manual recording or gates" );
var minimal = sparse.Open( sparse.Saved.Single().Entry );
Check( minimal.Frame( 0, "", 0 ) && minimal.Draws.Any( d => d.Name == "preview.avatar" ) && !minimal.Draws.Any( d => d.Name == "preview.line" ), "Fabricated optional observations" );
var fallback = minimal.Draws.Single( d => d.Name == "preview.avatar" );
Check( fallback.Text( 1 ) == "workshop/custom.vmdl" && fallback.Text( 4 ) == "1.234567,1.234567,1.234567" && fallback.Text( 5 ) == "", "Custom-body fallback" );
Check( !minimal.Draws.Any( d => d.Name == "preview.pose" || d.Name == "preview.param" && d.Text( 1 ) is "move_x" or "duck" or "b_grounded" ), "Missing motion fields became observations" );
Check( minimal.Frame( 0, "camera", 0 ) && minimal.Draws.Any( d => d.Name == "preview.label" && d.Text( 0 ).Contains( "Eye unavailable" ) ), "Invented eye position" );
minimal.Close();
int Payloads( TraceHost source ) => source.Store.Files( "superuser/private/archives/local/" + module.Id ).Count( f => f.EndsWith( ".stream" ) );
sparse.Command( "purgeall", Bool( false ) ); Check( Payloads( sparse ) == 1, "Skipped purge confirmation" );
sparse.Command( "purgeall", Bool( true ) ); Check( Payloads( sparse ) == 0, "Confirmed purge omitted" );
host.Settings["quota"] = Int( 1 );
host.Event( "setting.changed", Text( "replaysystem.quota" ) );
for ( int i = 0; i < 40; i++ ) host.Command( "record", Subject );
for ( int i = 0; i < 40; i++ ) host.Tick( 42 + i / 10.0 );
Check( host.Book.Rows.Sum( e => e.Bytes ) <= 1048576 && host.Book.Rows.Count < host.Saved.Count
	&& Payloads( host ) == host.Book.Rows.Count && host.Book.Rows.SequenceEqual( host.Saved.TakeLast( host.Book.Rows.Count ).Select( s => s.Entry ) ), "Byte quota did not evict FIFO" );
host.Settings["days"] = Int( 3 ); host.Settings["count"] = Int( 1 );
host.Event( "setting.changed", Text( "replaysystem.count" ) );
Check( Payloads( host ) == 1 && host.Book.Rows.Single().Id == host.Saved[^1].Entry.Id, "Count limit did not evict oldest" );
host.Epoch += 3 * 86400;
host.Event( "timer", Text( "expiry" ) ); Check( Payloads( host ) == 0, "Expired payload retained" );
Console.WriteLine( "Body-only adapter, custom fallback, manual gates, confirmed purge, FIFO and expiry removed stored payloads." );

var signals = new TraceHost( module ) { Prop = "crate" };
signals.Pose( 30, Subject );
signals.Pose( 30, Nearby );
signals.Settings["grabs"] = Bool( true );
signals.Settings["damage"] = Bool( true );
signals.Settings["kills"] = Bool( true );
signals.Settings["burst"] = Int( 3 );
signals.Event( "observe.grab", Subject, Text( "crate" ), Text( "hold" ) );
signals.Event( "observe.grab", Subject, Text( "crate" ), Text( "hold" ) );
signals.Event( "report.created", Subject, Text( "report-1" ) );
signals.DamageTag = "bullet";
signals.Event( "observe.hurt", Nearby, Text( Subject.Text ), Number( 18 ) );
signals.Event( "combat.died", Nearby, Text( Subject.Text ) );
signals.DamageTag = "impact";
signals.Event( "combat.died", Nearby, Text( Subject.Text ) );
signals.Event( "observe.spawn", Subject, Int( 2 ) );
signals.Event( "observe.spawn", Subject, Int( 1 ) );
for ( int i = 0; i < 3; i++ ) signals.Event( "observe.tool", Subject, Text( "paint" ) );
for ( int i = 0; i < 8; i++ ) signals.Tick( 36 + i / 10.0 );
Check( signals.Saved.Select( s => s.Entry.Badge ).SequenceEqual( new[] { "Physgun", "Report", "Damage", "Kill", "Prop kill", "Spawn burst", "Tool burst" } ), "Wrong trigger classification or repeated grip" );
signals.Command( "deleteclip", Text( signals.Saved[3].Entry.Id ) );
Check( Payloads( signals ) == 6 && !signals.Book.Rows.Any( r => r.Id == signals.Saved[3].Entry.Id ), "Single delete removed wrong payload" );
signals.Epoch += 8 * 86400;
signals.Command( "purgeexpired", Bool( false ) ); Check( Payloads( signals ) == 6, "Unconfirmed purge" );
signals.Command( "purgeexpired", Bool( true ) ); Check( Payloads( signals ) == 0, "Expired clips not removed" );
Console.WriteLine( "Grab coalescing, reports, damage, kills, prop kills, tool/spawn bursts, individual delete and purge-expired passed." );

var isolated = new TraceHost( module );
isolated.Settings["radius"] = Int( 0 );
isolated.Pose( 22, Subject ); isolated.Pose( 31, Subject ); isolated.Pose( 31, Nearby );
isolated.Command( "record", Subject );
isolated.Now = 32;
isolated.Settings["after"] = Int( 10 ); isolated.Event( "setting.changed", Text( "replaysystem.after" ) );
isolated.Prop = "first"; isolated.Pose( 32, Subject );
isolated.Prop = "second"; isolated.Pose( 33, Subject );
isolated.Tick( 37 );
var focused = isolated.Saved.Single();
Check( focused.Stream( Actor( Nearby ) ) == null && focused.Stream( "p:first" ) != null && focused.Stream( "p:second" ) != null, "Lost post-trigger props or ignored disabled context" );
Console.WriteLine( "Radius zero excludes bystanders, retains post-roll prop swaps and honors the original trigger window." );
