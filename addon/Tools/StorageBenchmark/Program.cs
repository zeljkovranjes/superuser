using System.Diagnostics;
using System.Security.Cryptography;

// Run with dotnet run -c Release --project Tools/StorageBenchmark. A rewrite counts one primary table replacement;
// bytes include .new and .bak too. Separate save from initial open and crash recovery, which includes replay
// and compaction. Timings are medians of three runs. Idle averages 100,000 clean save calls per run.
// Begin from a healthy checkpoint and matching backup, not an upgrade that first needs its mirror repaired.
var quick = args.Contains( "--quick" );
Run( 10, 2, false );
Run( 10, 0, false );
Console.WriteLine( "records,dirty,path,save_ms,bytes_written,full_rewrites,startup_ms,restart_ms" );
foreach ( var count in quick ? new[] { 100 } : new[] { 100, 1000, 2000, 10000 } )
	foreach ( var dirty in quick ? new[] { 0, 1, 10 } : new[] { 0, 1, 10, 100 } ) Run( count, dirty, true );

static void Run( int count, int dirty, bool report )
{
	var keys = Enumerable.Range( 0, count ).Select( i => $"superuser/records/modules/bench/p{i:D5}.a.json" ).ToList();
	var values = Enumerable.Range( 0, count ).Select( i => $"{{\"name\":\"Player {i}\",\"coins\":100,\"score\":400,\"team\":\"green\"}}" ).ToList();
	var seed = SuperuserDatabase.Write( keys, values );
	var changed = values.Take( dirty ).Select( s => s.Replace( "100,", "101," ) ).ToArray();
	foreach ( var mode in new[] { "old", "new" } )
	{
		var samples = new Sample[report ? 3 : 1];
		for ( var i = 0; i < samples.Length; i++ ) samples[i] = Measure( mode );
		if ( !report ) continue;
		var first = samples[0];
		if ( samples.Any( s => s.Bytes != first.Bytes || s.Rewrites != first.Rewrites ) ) throw new IOException( "Unstable write counts." );
		var elapsed = samples.Select( s => s.Save ).Order().ElementAt( 1 );
		var startup = samples.Select( s => s.Startup ).Order().ElementAt( 1 );
		var restart = samples.Select( s => s.Restart ).Order().ElementAt( 1 );
		Console.WriteLine( FormattableString.Invariant( $"{count},{dirty},{mode},{elapsed:F8},{first.Bytes},{first.Rewrites},{startup:F3},{restart:F3}" ) );
	}

	Sample Measure( string mode )
	{
		using var disk = new BenchmarkDisk();
		disk.Write( SuperuserRecordFile.Path, seed );
		disk.Write( SuperuserRecordFile.Backup, seed );
		var table = new SuperuserRecordFile( disk );
		var old = new LegacyTable( disk );
		var timer = Stopwatch.StartNew();
		if ( mode == "old" ) old.Open();
		else table.Open();
		var startup = timer.Elapsed.TotalMilliseconds;
		disk.Bytes = 0;
		disk.Rewrites = 0;
		var iterations = dirty == 0 ? 100000 : 1;
		timer.Restart();
		if ( mode == "old" )
		{
			if ( dirty == 0 ) for ( var i = 0; i < iterations; i++ ) old.Save();
			for ( var i = 0; i < dirty; i++ )
			{
				old.Put( keys[i], changed[i] );
				old.Save();
			}
		}
		else
		{
			for ( var i = 0; i < dirty; i++ ) table.Put( keys[i], changed[i] );
			for ( var i = 0; i < iterations; i++ )
			{
				var error = table.Save();
				if ( error is not null ) throw new IOException( error );
			}
		}
		var elapsed = timer.Elapsed.TotalMilliseconds / iterations;
		var bytes = disk.Bytes;
		var rewrites = disk.Rewrites;
		var reopened = new SuperuserRecordFile( disk );
		var previous = new LegacyTable( disk );
		timer.Restart();
		if ( mode == "old" ) previous.Open();
		else reopened.Open();
		var restart = timer.Elapsed.TotalMilliseconds;
		for ( var i = 0; i < count; i++ )
		{
			var got = mode == "old" ? previous.Get( keys[i] ) : reopened.Get( keys[i] );
			if ( got != (i < dirty ? changed[i] : values[i]) ) throw new IOException( $"Unexpected {mode} result at {i}." );
		}
		return new Sample( elapsed, bytes, rewrites, startup, restart );
	}
}

readonly record struct Sample( double Save, long Bytes, int Rewrites, double Startup, double Restart );

// Original single-writer success path: lazy position index, one complete verified save per put.
sealed class LegacyTable( BenchmarkDisk disk )
{
	readonly List<string> _keys = new();
	readonly List<string> _values = new();
	readonly Dictionary<string, int> _positions = new();
	string _verified;
	bool _dirty;

	public void Open()
	{
		_verified = disk.Read( SuperuserRecordFile.Path );
		SuperuserDatabase.Read( _verified, _keys, _values );
	}

	int Index( string key )
	{
		if ( _positions.Count != _keys.Count )
			for ( var i = 0; i < _keys.Count; i++ ) _positions[_keys[i]] = i;
		return _positions[key];
	}

	public string Get( string key ) => _values[Index( key )];

	public void Put( string key, string value )
	{
		_values[Index( key )] = value;
		_dirty = true;
	}

	public void Save()
	{
		if ( !_dirty ) return;
		var previous = disk.Read( SuperuserRecordFile.Path );
		if ( previous != _verified ) throw new IOException( "Unexpected concurrent writer." );
		var next = SuperuserDatabase.Write( _keys, _values );
		disk.Write( SuperuserRecordFile.Temporary, next );
		disk.Write( SuperuserRecordFile.Backup, previous );
		disk.Write( SuperuserRecordFile.Path, next );
		disk.Delete( SuperuserRecordFile.Temporary );
		_verified = next;
		_dirty = false;
	}
}

sealed class BenchmarkDisk : SuperuserTableIO, IDisposable
{
	readonly string _root = Directory.CreateTempSubdirectory( "superuser-bench-" ).FullName;
	public long Bytes;
	public int Rewrites;
	string FileName( string path ) => Path.Combine( _root, Path.GetFileName( path ) );
	public override string Read( string path ) => File.Exists( FileName( path ) ) ? File.ReadAllText( FileName( path ) ) : null;
	public override long Length( string path ) => File.Exists( FileName( path ) ) ? new FileInfo( FileName( path ) ).Length : 0;
	public override long SizeOf( string text ) => Encoding.UTF8.GetByteCount( text );
	public override string Stamp( string path )
	{
		if ( !File.Exists( FileName( path ) ) ) return null;
		using var stream = File.OpenRead( FileName( path ) );
		return Convert.ToHexString( MD5.HashData( stream ) );
	}
	public override bool Delete( string path ) { File.Delete( FileName( path ) ); return true; }
	public override string Write( string path, string text )
	{
		File.WriteAllText( FileName( path ), text );
		Bytes += SizeOf( text );
		if ( path == SuperuserRecordFile.Path ) Rewrites++;
		if ( Read( path ) != text ) throw new IOException( "Verification failed: " + path );
		return null;
	}
	public override string Append( string path, string text, long expected )
	{
		if ( Length( path ) != expected ) throw new IOException( "Unexpected offset." );
		File.AppendAllText( FileName( path ), text );
		Bytes += SizeOf( text );
		return Length( path ) == expected + SizeOf( text ) ? null : "Incomplete append.";
	}
	public void Dispose() => Directory.Delete( _root, true );
}

// Equivalent of the native checksum extension supplied by the game's script environment.
static class BenchmarkText
{
	public static string Md5( this string text ) => Convert.ToHexString( MD5.HashData( Encoding.UTF8.GetBytes( text ) ) ).ToLowerInvariant();
}
