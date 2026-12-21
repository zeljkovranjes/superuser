using System.Globalization;
using System.Security.Cryptography;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if ( args is not ["--pulse" or "--profile"] && args.Any( a => a is not ("--matrix" or "--presets" or "--details") && !a.StartsWith( "--case=" ) ) )
{
	Console.Error.WriteLine( "Usage: dotnet run -c Release --project addon/Tools/AnticheatTraces -- [--matrix] [--presets] [--details] [--case=prefix,...] or --pulse or --profile" );
	return 2;
}
var folder = Path.GetFullPath( "../../../../../../modules/basicanticheat", AppContext.BaseDirectory );
var sources = Directory.GetFiles( folder, "*.sbreen" ).ToDictionary( Path.GetFileName, File.ReadAllText );
var compiled = SBCompiler.Project( sources );
foreach ( var d in compiled.Diagnostics ) Console.Error.WriteLine( $"{d.File}:{d.Line}:{d.Column}: {d.Severity}: {d.Message}" );
if ( compiled.Program is not { Id: "basicanticheat" } program ) return 2;
var bytes = Encoding.UTF8.GetBytes( SBCompiler.Join( sources ) );
Console.WriteLine( $"{program.Id}@{program.Version} {bytes.Length} bytes sha256={Convert.ToHexStringLower( SHA256.HashData( bytes ) )}" );
if ( args is ["--profile"] )
{
	TraceHost.ProfileGuards( program );
	return 0;
}
if ( args is ["--pulse"] )
{
	TraceHost.PulseGuards( program );
	return 0;
}
var prefixes = args.SingleOrDefault( a => a.StartsWith( "--case=" ) )?[7..].Split( ',' );
var cases = Scenario.Cases().Where( s => prefixes is null || prefixes.Any( s.Name.StartsWith ) ).ToArray();
if ( cases.Length == 0 ) throw new ArgumentException( "Unknown scenario" );
var profiles = Link.Profiles( args.Contains( "--matrix" ) ).ToArray();
var failed = false;
var presets = args.Contains( "--presets" ) ? new[] { "lenient", "balanced", "strict" } : [null];
foreach ( var preset in presets )
{
	var runs = (from s in cases from link in profiles select (s, link)).ToArray();
	var scores = new Score[runs.Length];
	Parallel.For( 0, runs.Length, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
	{
		var (s, link) = runs[i];
		try
		{
			var host = new TraceHost( program, s, link, preset );
			link.Replay( s, host );
			scores[i] = new( s, link, host );
		}
		catch ( Exception e ) { throw new Exception( $"{s.Name} {link}: {e.Message}", e ); }
	} );
	Console.WriteLine( $"\n{preset ?? "default preset"}; one trial per scenario/link. Delay = first matching journal entry - source onset, seconds. Alerts = trials with accepted staff signal." );
	Console.WriteLine( "Opt-ins: named exempt/bypass cases, wall enabled + matching solid weapon (nonmatching for legit-penetration). Links: Hz/RTT±one-way jitter/snapshot loss/batch/render/observer stride." );
	Console.WriteLine( $"{"Scenario",-30}  TP  FN  FP  TN   p50   p95   max Alerts" );
	foreach ( var group in scores.GroupBy( x => x.Case ) )
	{
		var s = group.Key;
		Print( (s.Probe ? "? " : "") + s.Name, group );
		foreach ( var x in group )
		{
			if ( !args.Contains( "--details" ) && x.Result is not ("FP" or "FN") && !x.Premature ) continue;
			Console.WriteLine( $"  {x.Result} {x.Link} expected={s.Expected ?? "none"} got={x.Observed} {x.Details}" );
		}
		// Benign scenarios must stay clean on every link. Require a matching positive control for
		// each attack; report every missed link, even where coalescing erased the original signal.
		if ( !s.Probe && (group.Any( x => x.Result == "FP" || x.Premature ) || group.All( x => x.Result == "FN" )) ) failed = true;
	}
	var primary = scores.Where( x => !x.Case.Probe ).ToArray();
	if ( primary.Length > 0 )
	{
		Print( "Total (excluding ? probes)", primary );
		foreach ( var net in primary.GroupBy( x => x.Link ) ) Print( net.Key.ToString(), net );
	}
	if ( scores.Any( x => x.Case.Probe ) )
	{
		Print( "? Ambiguous probes", scores.Where( x => x.Case.Probe ) );
		Print( "All (including probes)", scores );
	}
	Console.WriteLine( $"VM: {scores.Sum( x => x.Handlers )} handlers, peaks {scores.Max( x => x.Steps )}/{SBVm.MaximumSteps} steps, {scores.Max( x => x.Calls )}/{SBVm.MaximumHostCalls} calls" );
}
if ( prefixes is null ) Guards( program );
return failed ? 1 : 0;

static void Print( string label, IEnumerable<Score> group )
{
	int Count( string kind ) => group.Count( x => x.Result == kind );
	var delays = group.Where( x => x.Result == "TP" ).Select( x => x.Delay ).Order().ToArray();
	string P( double q ) => delays.Length == 0 ? "-" : delays[(int)Math.Ceiling( delays.Length * q ) - 1].ToString( "F2" );
	Console.WriteLine( $"{label,-30} {Count( "TP" ),3} {Count( "FN" ),3} {Count( "FP" ),3} {Count( "TN" ),3} {P( .5 ),5} {P( .95 ),5} {P( 1 ),5} {group.Count( x => x.Alerts > 0 ),5}" );
}

static void Guards( SBProgram program )
{
	TraceHost.PulseGuards( program );
	TraceHost.ProfileGuards( program );
	// Repeated identical invalid observations exactly one configured half-life apart. Compare
	// evidence visible to reviewers, not the module's internal buffer keys or field offsets.
	var host = new TraceHost( program, new( "decay", t => new( 0 ) ), new( 60, 8 ), null );
	void Invalid( double t )
	{
		host.Frame( t, t, new( double.NaN ) );
		host.Sample();
	}
	Invalid( 1 );
	Invalid( 1 + host.HalfLife );
	if ( host.Findings.Count != 2 || Math.Abs( host.Findings[1].VL - 1.5 * host.Findings[0].VL ) > 0.1 || host.Alerts == 0 )
		throw new Exception( "VL half-life or staff alert failed" );
	host.Command( "acreset" );
	Invalid( 2 + host.HalfLife );
	if ( host.Resets != 1 || host.Findings.Count != 3 || host.Findings[2].VL != host.Findings[0].VL ) throw new Exception( "Reset did not clear violations" );
	Console.WriteLine( $"VL: {host.Findings[0].VL} -> {host.Findings[1].VL} (+same violation after {host.HalfLife}s) -> {host.Findings[2].VL} (first after staff reset)" );
	host.ExemptionHook( "arena@1.0.1" );
	Invalid( 4 + host.HalfLife );
	if ( host.Exemptions != 0 || host.Findings.Count != 4 ) throw new Exception( "Untrusted version exempted a target" );
	host.ExemptionHook( "arena@1.0.0" );
	Invalid( 6 + host.HalfLife );
	if ( host.Exemptions != 1 || host.Findings.Count != 4 ) throw new Exception( "Exact module grant failed" );
	Invalid( 10 + host.HalfLife );
	if ( host.Findings.Count != 5 ) throw new Exception( "Temporary grant outlived its deadline" );
	host.Leave();
	Invalid( 11 + host.HalfLife );
	if ( host.Findings.Count != 6 || host.Findings[5].VL != host.Findings[0].VL ) throw new Exception( "Reconnect retained violations" );
	var blast = new TraceHost( program, new( "overlap", t => new( 0 ) ), new( 60, 8 ), null );
	blast.Frame( 1, 1, new( 0 ) );
	blast.Sample();
	blast.Frame( 1.1, 1.1, new( 0 ) );
	for ( int i = 0; i < 4; i++ ) blast.Blast();
	blast.Sample();
	if ( blast.Findings.Count != 0 ) throw new Exception( "Overlapping explosions attributed to player" );
	Console.WriteLine( $"Exact sender, expiry, reconnect, reset, overlapping blasts passed (peak {blast.MaxCalls} calls)." );
	// Give each repeated out-of-range strike a separate volley. The blocking policy is opt-in
	// and needs both earlier staff notification and corroborating evidence. No kick/ban host exists.
	var badHit = new Scenario( "blocked-hit", t => new( 0 ), FireEvery: 0.5, WeaponDelay: 0.5, HitDistance: 4096 );
	foreach ( var allowAlerts in new[] { false, true } )
	{
		var link = new Link( 60, 8 );
		var combat = new TraceHost( program, badHit, link, null ) { AlertsEnabled = allowAlerts };
		combat.EnableVeto();
		link.Replay( badHit, combat );
		if ( combat.Findings.Count == 0 || (combat.Cancellations > 0) != allowAlerts ) throw new Exception( "Veto failed alert-first policy" );
	}
	Console.WriteLine( "Opt-in range veto with and without staff alerts passed." );
	BufferLimits();
	foreach ( var peers in new[] { 64, 160, 256 } ) Pressure( program, peers );
}

static void BufferLimits()
{
	// Growing the key budget must not relax normal modules' independent storage quotas.
	// At each boundary, a failed insertion must not evict live state or leak a reservation.
	void Fill( int keys, int slots, string text )
	{
		var buffers = new SBBuffers();
		List<SBValue> args = [SBDataValue.Text( "0" ), SBDataValue.Int( slots ), SBDataValue.Text( text )];
		bool Push( int i )
		{
			args[0] = SBDataValue.Text( i.ToString() );
			return buffers.Call( "buffer.push", args, i ).Text == "true";
		}
		for ( int i = 0; i < keys; i++ )
			if ( !Push( i ) ) throw new Exception( $"Rejected {i + 1} of {keys} permitted keys" );
		args[1] = SBDataValue.Int( 1 );
		args[2] = SBDataValue.Text( "x" );
		if ( Push( keys ) || buffers.Size != keys || buffers.Ring( "0" ).At( 0 ) != text )
			throw new Exception( "Quota did not reject atomically" );
		buffers.Call( "buffer.clear", [SBDataValue.Text( "0" )], keys );
		if ( !Push( keys ) ) throw new Exception( "Clearing a ring did not restore its budget" );
	}
	Fill( SBBuffers.MaxKeys, 1, "live" );
	Fill( 64, 256, "live" );
	Fill( 256, 1, new string( 'x', 4096 ) );
	Console.WriteLine( $"Buffer boundaries: {SBBuffers.MaxKeys} keys, 16,384 slots and 1,048,576 characters, refusal and recovery passed." );
}

static void Pressure( SBProgram program, int peers )
{
	var host = new TraceHost( program, new( "pressure", t => new( 0 ), WeaponDelay: 0.1 ), new( 60, 90 ), null );
	// Fill the live module's own buffers at the host's 32 observations and four request
	// senders per round. Then check that the last peer's bad pose can still be journaled.
	for ( var round = 0; round < peers / 4; round++ )
	{
		var now = 1 + round * 0.11;
		host.Frame( now, now, new( 0 ) );
		for ( var i = 0; i < 32; i++ )
		{
			host.Select( (32 * round + i) % peers );
			host.Sample();
		}
		for ( var i = 0; i < 4; i++ )
		{
			host.Select( 4 * round + i );
			host.Request( 1 );
			host.Fire();
		}
	}
	if ( host.Findings.Count != 0 ) throw new Exception( "False positives under state pressure" );
	host.Frame( 10, 10, new( double.NaN ) );
	host.Sample();
	var seen = host.Findings.Any( f => f.Check == "invalid" );
	Console.WriteLine( $"State pressure: {peers} peers, {host.BufferKeys} keys, {host.FullBuffers} refused buffer writes, final invalid pose journaled={seen}." );
	if ( !seen || host.FullBuffers > 0 ) throw new Exception( $"Lost protection in {peers}-player workload" );
}

sealed class Score
{
	public readonly Scenario Case;
	public readonly Link Link;
	public readonly string Result, Observed, Details;
	public readonly bool Premature;
	public readonly double Delay;
	public readonly int Alerts, Handlers, Steps, Calls;
	public Score( Scenario s, Link link, TraceHost host )
	{
		Case = s;
		Link = link;
		var findings = host.Findings;
		var index = findings.FindIndex( f => f.Check == s.Expected && f.At >= s.Start );
		Premature = s.Expected != null && findings.Any( f => f.At < s.Start );
		Result = s.Expected == null ? findings.Count == 0 ? "TN" : "FP" : index < 0 ? "FN" : "TP";
		Delay = index < 0 ? double.NaN : findings[index].At - s.Start;
		Observed = findings.Count == 0 ? "none" : string.Join( ",", findings.GroupBy( f => f.Check ).Select( g => $"{g.Key}@{g.First().At:F2}" ) );
		Details = findings.Count == 0 ? "" : findings[0].Details;
		Alerts = host.Alerts;
		Handlers = host.Handlers;
		Steps = host.MaxSteps;
		Calls = host.MaxCalls;
	}
}
