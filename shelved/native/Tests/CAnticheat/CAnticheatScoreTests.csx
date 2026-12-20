/// <summary>
/// The suspicion score: one noisy check can't carry a player, many different ones do; the bar rises with what the
/// other players score; hints alone remove nobody unless enough different checks gave them; a server-wide event
/// isn't any one player's; a host hitch is known for a moment.
/// </summary>
public static class CAnticheatScoreTests
{
	const double Window = 600;

	public static List<string> Run()
	{
		var failures = new List<string>();
		Capped( failures );
		Stages( failures );
		Typical( failures );
		Crowd( failures );
		Hitch( failures );
		Habit( failures );
		return failures;
	}

	static void Capped( List<string> failures )
	{
		var score = new CAnticheatScore();
		for ( int i = 0; i < 40; i++ ) score.Add( "a", "airborne", 1.0, false, 10.0 + i );
		Check( failures, "forty flags of one check count as three", score.Value( "a", 60, Window ) == 3.0 && score.Checks( "a", 60, Window ) == 1 );
		score.Add( "a", "ammo", 4.0, true, 55 );
		score.Add( "a", "lag", 1.0, false, 56 );
		Check( failures, "different checks add up, a proof four times a hint", score.Value( "a", 60, Window ) == 8.0 && score.Checks( "a", 60, Window ) == 3 && score.Proofs( "a", 60, Window ) == 1 );
		Check( failures, "the strongest reason comes first", score.Reasons( "a", 60, Window, 2 ).Count == 2 && score.Reasons( "a", 60, Window, 2 )[0] == "ammo" );
		Check( failures, "flags age out of the window", score.Value( "a", 56 + Window + 1, Window ) == 0.0 );
		score.Prune( 56 + Window + 1, Window );
		Check( failures, "a player whose flags all aged out is forgotten", score.Count == 0 );
		score.Add( "b", "speed", 1.0, false, 5 );
		score.Forget( "b" );
		Check( failures, "a forgiven player scores nothing", score.Value( "b", 6, Window ) == 0.0 && score.StageOf( "b" ) == CAnticheatScore.None );
	}

	static void Stages( List<string> failures )
	{
		Check( failures, "below the watch score nothing happens", CAnticheatScore.StageFor( 7, 0, 8, 15, 0, 1, 3, 5 ) == CAnticheatScore.None );
		Check( failures, "the watch score needs no proof", CAnticheatScore.StageFor( 9, 0, 8, 15, 0, 0, 3, 5 ) == CAnticheatScore.Watch );
		Check( failures, "hints from too few checks never kick", CAnticheatScore.StageFor( 40, 0, 8, 15, 0, 0, 4, 5 ) == CAnticheatScore.Watch );
		Check( failures, "hints from enough different checks kick", CAnticheatScore.StageFor( 16, 0, 8, 15, 0, 0, 6, 5 ) == CAnticheatScore.Kick );
		Check( failures, "with hints set to 0 only a proof lets the score kick", CAnticheatScore.StageFor( 99, 0, 8, 15, 0, 0, 9, 0 ) == CAnticheatScore.Watch && CAnticheatScore.StageFor( 21, 0, 12, 20, 0, 1, 4, 0 ) == CAnticheatScore.Kick );
		Check( failures, "a ban score of 0 never bans", CAnticheatScore.StageFor( 500, 0, 8, 15, 0, 3, 9, 5 ) == CAnticheatScore.Kick );
		Check( failures, "the ban score bans", CAnticheatScore.StageFor( 31, 0, 6, 12, 30, 1, 5, 4 ) == CAnticheatScore.Ban );
		Check( failures, "every bar rises by twice what the others score", CAnticheatScore.StageFor( 16, 4, 8, 15, 0, 1, 5, 5 ) == CAnticheatScore.Watch && CAnticheatScore.StageFor( 23, 4, 8, 15, 0, 1, 5, 5 ) == CAnticheatScore.Kick );

		var score = new CAnticheatScore();
		Check( failures, "a stage is new once", score.Reached( "a", CAnticheatScore.Watch ) && !score.Reached( "a", CAnticheatScore.Watch ) );
		Check( failures, "a higher stage is new again", score.Reached( "a", CAnticheatScore.Kick ) && !score.Reached( "a", CAnticheatScore.Watch ) );
		score.Reached( "a", CAnticheatScore.None );
		Check( failures, "after falling back the climb counts again", score.Reached( "a", CAnticheatScore.Watch ) );
	}

	static void Typical( List<string> failures )
	{
		var score = new CAnticheatScore();
		var online = new List<string> { "a", "b", "c" };
		score.Add( "b", "airborne", 1.0, false, 1 );
		Check( failures, "too few other players give no typical score", score.Typical( online, "a", 2, Window ) == 0.0 );
		// Eight others, one of them noisy: the upper quartile is still a clean player's
		online = new List<string> { "a", "p1", "p2", "p3", "p4", "p5", "p6", "p7", "p8" };
		for ( int i = 0; i < 3; i++ ) score.Add( "p8", "lag", 1.0, false, 1 );
		Check( failures, "one noisy player doesn't raise the bar", score.Typical( online, "a", 2, Window ) == 0.0 );
		// Everyone trips the same check (an addon, a rough map): the bar rises for all
		for ( int p = 1; p <= 7; p++ )
			for ( int i = 0; i < 3; i++ ) score.Add( "p" + p, "airborne", 1.0, false, 1 );
		Check( failures, "when everyone scores, the typical score is theirs", score.Typical( online, "a", 2, Window ) == 3.0 );
		for ( int i = 0; i < 3; i++ ) score.Add( "a", "airborne", 1.0, false, 1 );
		score.Add( "a", "lag", 1.0, false, 1 );
		var stage = CAnticheatScore.StageFor( score.Value( "a", 2, Window ), score.Typical( online, "a", 2, Window ), 4, 0, 0, 0, 2, 0 );
		Check( failures, "a player scoring like everyone else isn't watched", stage == CAnticheatScore.None );
	}

	static void Crowd( List<string> failures )
	{
		var crowd = new CAnticheatCrowd();
		crowd.Note( "teleport", "a", 100 );
		crowd.Note( "teleport", "a", 101 );
		crowd.Note( "fakelag", "b", 101 );
		Check( failures, "one player flagged twice is one player", crowd.Count( "teleport", 100 ) == 1 && !crowd.Drops( "teleport", 100 ) );
		crowd.Note( "teleport", "b", 102 );
		crowd.Note( "teleport", "c", 102.5 );
		Check( failures, "three players flagged by one check at once is the server", crowd.Drops( "teleport", 100 ) && crowd.Dropped == 1 );
		Check( failures, "another check's hints stay", !crowd.Drops( "fakelag", 101 ) );
		crowd.Note( "teleport", "d", 120 );
		Check( failures, "a hint long after the event stays", !crowd.Drops( "teleport", 120 ) );
	}

	static void Hitch( List<string> failures )
	{
		var host = new CAnticheatHostHealth();
		for ( int i = 0; i <= 100; i++ ) host.Frame( i * 0.016 );
		Check( failures, "steady frames are no hitch", !host.HitchedWithin( 1.6, 5 ) );
		host.Frame( 2.4 );
		Check( failures, "a long frame is a hitch", host.HitchedWithin( 2.5, 2.5 ) && host.HitchSeconds > 0.7 );
		for ( int i = 1; i <= 200; i++ ) host.Frame( 2.4 + i * 0.016 );
		Check( failures, "a hitch is over after a while", !host.HitchedWithin( 5.6, 2.5 ) );
		host.Reset();
		host.Frame( 100 );
		Check( failures, "the first frame after a reset is no hitch", !host.HitchedWithin( 100, 2.5 ) );
	}

	static void Habit( List<string> failures )
	{
		// The cheater: the view at the top for the whole stretch while running and shooting
		var pinned = new CAnticheatViewHabit();
		pinned.Start( 0 );
		for ( int i = 0; i < 600; i++ ) pinned.Sample( i % 50 == 0 ? -60f : -89f, 10f, 89f, 1.5 );
		pinned.Move( 900 );
		for ( int i = 0; i < 12; i++ ) pinned.Shot();
		Check( failures, "the view held at the top while moving and shooting is anti-aim", pinned.Verdict( 60, 3, 200, 90, 40 ) == CAnticheatViewHabit.Pinned && pinned.Up && pinned.Share > 97 );

		// A builder looks at the floor for a long while and fires nothing
		var builder = new CAnticheatViewHabit();
		builder.Start( 0 );
		for ( int i = 0; i < 600; i++ ) builder.Sample( 89f, 10f, 89f, 1.5 );
		builder.Move( 900 );
		Check( failures, "looking at the floor without shooting says nothing", builder.Verdict( 60, 3, 200, 90, 40 ) == CAnticheatViewHabit.None && !builder.Up );

		// An honest fight: the view moves about, at the limit now and then
		var honest = new CAnticheatViewHabit();
		honest.Start( 0 );
		for ( int i = 0; i < 600; i++ ) honest.Sample( i % 20 == 0 ? 89f : (float)(Math.Sin( i * 0.1 ) * 30.0), (float)(Math.Sin( i * 0.05 ) * 90.0), 89f, 1.5 );
		honest.Move( 900 );
		for ( int i = 0; i < 30; i++ ) honest.Shot();
		Check( failures, "an honest fight is neither pinned nor spinning", honest.Verdict( 60, 3, 200, 90, 40 ) == CAnticheatViewHabit.None && honest.Share < 10 && honest.Turns < 10 );

		// A spinbot: 40 degrees a sample across the wrap at 180
		var spin = new CAnticheatViewHabit();
		spin.Start( 0 );
		var yaw = 0f;
		for ( int i = 0; i < 600; i++ )
		{
			yaw += 40f;
			if ( yaw > 180f ) yaw -= 360f;
			spin.Sample( 0f, yaw, 89f, 1.5 );
		}

		spin.Move( 900 );
		for ( int i = 0; i < 12; i++ ) spin.Shot();
		Check( failures, "a view that never stops turning is anti-aim", spin.Verdict( 60, 3, 200, 90, 40 ) == CAnticheatViewHabit.Spinning && spin.Turns > 60 && spin.Turns < 70 );
		spin.Sample( float.NaN, 0f, 89f, 1.5 );
		Check( failures, "angles that aren't numbers are left out", spin.Samples == 600 );
		Check( failures, "standing still says nothing", new CAnticheatViewHabit().Verdict( 60, 3, 200, 90, 40 ) == CAnticheatViewHabit.None );
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "CAnticheatScore: " + what );
	}
}
