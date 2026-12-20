/// <summary>Switching targets and revoking several watches must not release or strand the wrong spectator.</summary>
public static class SuperuserPlayerCommandsWatchesTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var watches = new SuperuserPlayerCommandsWatches();
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		var c = Guid.NewGuid();
		var first = Guid.NewGuid();
		var second = Guid.NewGuid();
		watches.Start( a, first );
		watches.Start( b, first );
		watches.Start( c, first );
		if ( !watches.Start( b, second ) || watches.Start( b, second ) || watches.Start( b, b ) || watches.Target( b ) != second )
			failures.Add( "Spectate: a refused duplicate or self-target must leave the current view intact." );

		// The original target leaves or vanishes; release everyone still watching that connection.
		for ( var i = watches.Count - 1; i >= 0; i-- )
		{
			var viewer = watches.Viewer( i );
			if ( watches.Target( viewer ) == first ) watches.Stop( viewer );
		}
		if ( watches.Active( a ) || watches.Active( c ) || !watches.Active( b ) || watches.Count != 1 || watches.Viewer( 0 ) != b )
			failures.Add( "Spectate: only viewers of the departed target should regain gameplay input." );
		if ( !watches.Stop( b ) || watches.Stop( b ) || watches.Active( b ) || watches.Count != 0 )
			failures.Add( "Spectate: stopping after switching must not leave duplicate sessions." );
		return failures;
	}
}
