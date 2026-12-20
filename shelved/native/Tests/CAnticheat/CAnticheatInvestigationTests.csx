/// <summary>Replay eligibility, shared reviews and the separation between private and ordinary flag pages.</summary>
public static class CAnticheatInvestigationTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Crossings( failures );
		Reviews( failures );
		Retention( failures );
		return failures;
	}

	static void Crossings( List<string> failures )
	{
		var score = new CAnticheatScore();
		var first = CAnticheatClipThreshold.Add( score, "1", "aim", 4, true, 1, 120, 5 );
		var hint = CAnticheatClipThreshold.Add( score, "1", "lag", 1, false, 2, 120, 5 );
		var above = CAnticheatClipThreshold.Add( score, "1", "lag", 1, false, 3, 120, 5 );
		var boundary = CAnticheatClipThreshold.Add( score, "1", "lag", 1, false, 121, 120, 5 );
		var again = CAnticheatClipThreshold.Add( score, "1", "aim", 4, true, 122, 120, 5 );
		Check( failures, "only the hint that reaches the threshold and a second crossing after expiry record", !first && hint && !above && !boundary && again );
		Check( failures, "recording does not consume the score or raise a punishment stage", score.Value( "1", 122, 120 ) == 7 && score.StageOf( "1" ) == CAnticheatScore.None );
		for ( int i = 0; i < 4; i++ )
			Check( failures, "a capped family can't cross on raw points", !CAnticheatClipThreshold.Add( score, "2", "lag", 1, false, i, 120, 4 ) );
		Check( failures, "zero turns off capture without turning off scoring", !CAnticheatClipThreshold.Add( score, "2", "aim", 4, true, 5, 120, 0 ) && score.Value( "2", 5, 120 ) == 7 );
		score.Forget( "2" );
		Check( failures, "forgiveness re-arms capture", CAnticheatClipThreshold.Add( score, "2", "aim", 4, true, 6, 120, 3 ) );
	}

	static void Reviews( List<string> failures )
	{
		var log = new CAnticheatFlagLog();
		var flag = Flag( 1 );
		log.Add( flag );
		log.AttachClip( flag, ClipId( 1 ) );
		for ( int i = 2; i <= CAnticheatFlagLog.PartSize + 1; i++ ) log.Add( Flag( i ) );
		log.Saved( 0 );
		log.Saved( 1 );
		var note = "Check \"the turn\" and \\path";
		log.SetReview( flag, "reviewed", note, "A" );
		log.SetReview( flag, "falsepositive", null, "B" );
		Check( failures, "editing an older flag marks its own part, keeping the note when omitted", log.DirtyParts().Count == 1 && log.DirtyParts()[0] == 0 && flag.Note == note );
		var ordinary = flag.Row();
		Check( failures, "ordinary pages cannot expose private fields", ordinary["clip"] is null && ordinary["review"] is null && ordinary["note"] is null && ordinary["reviewer"] is null );
		var copy = Read( log );
		var read = copy.Find( flag.Id );
		Check( failures, "review, reviewer, note and clip survive reload", read.Review == "falsepositive" && read.Note == note && read.Reviewer == "B" && read.ClipId == ClipId( 1 ) );
		Check( failures, "legacy flags without private fields start unreviewed", copy.Find( "f2" ).Review == "unreviewed" && copy.Find( "f2" ).ClipId == "" );
		var tooLong = "x".PadLeft( CAnticheatFlag.MostNote + 1, 'x' );
		Check( failures, "bad requests leave the previous review untouched", !copy.SetReview( read, "removed", "", "C" ) && !copy.SetReview( read, "reviewed", tooLong, "C" )
			&& read.Review == "falsepositive" && read.Note == note && read.Reviewer == "B" );
		copy.SetReview( read, "unreviewed", "", "C" );
		var cleared = Read( copy ).Find( flag.Id );
		Check( failures, "explicit empty note clears on disk even when reopening", cleared.Note == "" && cleared.Review == "unreviewed" && cleared.Reviewer == "C" );
	}

	static void Retention( List<string> failures )
	{
		var log = new CAnticheatFlagLog();
		log.ClipLimit = CAnticheatFlagLog.MostClips;
		for ( int i = 0; i <= CAnticheatFlagLog.MostClips; i++ )
		{
			var flag = Flag( i );
			flag.Check = "clip";
			flag.ActorName = "Staff";
			flag.ActorSteamId = "99";
			log.Add( flag );
			log.AttachClip( flag, ClipId( i ) );
		}

		var expired = log.ExpireClips( 2000 );
		Check( failures, "only the oldest recording loses its link at capacity", expired.Count == 1 && expired[0] == ClipId( 0 ) && log.Find( "f0" ).ClipId == "" );
		var copy = Read( log );
		copy.ClipLimit = log.ClipLimit;
		log.ClipLimit = 2;
		var trimmed = log.ExpireClips( 2000 );
		Check( failures, "lowering the limit keeps newest clips and all flags", trimmed.Count == CAnticheatFlagLog.MostClips - 2
			&& log.Recent( 1 ).ClipId != "" && log.Recent( 2 ).ClipId == "" && log.Count == CAnticheatFlagLog.MostClips + 1 );
		var total = new int[1];
		var flags = copy.Page( "", "", "", 0, 20, total );
		Check( failures, "manual recordings retain their actor but never appear as detections", copy.Recent( 0 ).ActorSteamId == "99" && copy.Recent( 0 ).ActorName == "Staff"
			&& flags.Count == 0 && total[0] == 0 && copy.CountSince( "", "", 0 ) == 0 && copy.Last( "" ) is null );
		var cutoff = 1001 + CAnticheatFlagLog.ClipLifetime;
		Check( failures, "expired clips are unreadable even before sweeping", copy.Clip( ClipId( 1 ), cutoff ) is null && copy.Clip( ClipId( 2 ), cutoff ).Id == "f2" );
		expired = copy.ExpireClips( cutoff );
		Check( failures, "the expiry sweep does not remove reviewable history", expired.Count == 1 && expired[0] == ClipId( 1 ) && copy.Find( "f1" ).Manual );
		var files = new HashSet<string> { ClipId( 2 ), ClipId( 99 ) };
		var stale = copy.StaleClips( files );
		Check( failures, "startup clears broken links and identifies orphan files", stale.Count == 1 && stale[0] == ClipId( 99 ) && copy.Find( "f3" ).ClipId == "" && copy.Find( "f2" ).ClipId != "" );
		var partial = CAnticheatFlagLog.Read( new List<string> { copy.Part( 0 ), null }, new List<long> { 0, 1 }, 1, new List<string>() );
		Check( failures, "no orphan sweep with unreadable parts", partial.StaleClips( new HashSet<string> { ClipId( 2 ), ClipId( 99 ) } ).Count == 0 );
		for ( int i = copy.Count; i < CAnticheatFlagLog.MostFlags + 3; i++ ) copy.Add( Flag( i ) );
		expired = copy.ExpireClips( 3000 );
		Check( failures, "rolling off a flag retires its replay even before its age limit", expired.Count == 1 && expired[0] == ClipId( 2 ) && copy.Clip( ClipId( 2 ), 3000 ) is null );
		Check( failures, "clip ids cannot name unrelated module files", !CAnticheatFlagLog.IsClipId( "c12345678901234." ) && !CAnticheatFlagLog.IsClipId( "f123456789012345" ) );
	}

	static string ClipId( int index ) => "c" + index.ToString().PadLeft( 15, '0' );

	static CAnticheatFlag Flag( int index )
	{
		var flag = new CAnticheatFlag();
		flag.Id = "f" + index;
		flag.Check = "aim";
		flag.SteamId = "123";
		flag.Name = "Target";
		flag.At = 1000 + index;
		return flag;
	}

	static CAnticheatFlagLog Read( CAnticheatFlagLog log ) => CAnticheatFlagLog.Read( new List<string> { log.Part( 0 ) }, new List<long> { 0 }, 0, new List<string>() );

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "CAnticheat investigations: " + what );
	}
}
