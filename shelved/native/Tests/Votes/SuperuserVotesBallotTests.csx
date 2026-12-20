public static class SuperuserVotesBallotTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var poll = SuperuserVotesBallot.Parse( "  Play one more round?  " );
		Check( failures, "plain text preserves the whole question", poll.Kind == "poll" && poll.Question.Contains( "Play one more round?" ) );
		Check( failures, "poll text never acts", SuperuserVotesBallot.Parse( "poll org.map" ).Kind == "poll"
			&& SuperuserVotesBallot.Parse( "poll ban 123" ).Kind == "poll" && SuperuserVotesBallot.Parse( "/kick 123" ).ModerationLine() is null );
		Check( failures, "map syntax", SuperuserVotesBallot.Parse( "org.map" ).Kind == "map"
			&& SuperuserVotesBallot.Parse( "Map  ORG.Map_2" ).Target == "org.map_2" );
		Check( failures, "reject missing and malformed actions", SuperuserVotesBallot.Parse( " " ) is null && SuperuserVotesBallot.Parse( "kick" ) is null
			&& SuperuserVotesBallot.Parse( "BAN   " ) is null && SuperuserVotesBallot.Parse( "map" ) is null
			&& SuperuserVotesBallot.Parse( "map ../org.map" ) is null && SuperuserVotesBallot.Parse( "map org.map; kick 123" ) is null );

		poll.Open( 10f, 30, 0.6 );
		Check( failures, "an empty ballot cannot pass", !poll.Passed );
		Check( failures, "one vote per Steam ID", poll.Cast( "101", true, 10f ) && !poll.Cast( "101", false, 11f ) && !poll.Cast( "0", true, 11f )
			&& poll.Yes == 1 && poll.No == 0 );
		Check( failures, "a tie misses 60 percent", poll.Cast( "102", false, 12f ) && !poll.Passed );
		Check( failures, "exactly 60 percent passes", poll.Cast( "103", true, 13f ) && poll.Cast( "104", false, 14f ) && poll.Cast( "105", true, 39.99f ) && poll.Passed );
		Check( failures, "the deadline closes voting before the next frame", !poll.Cast( "106", false, 40f ) && poll.Passed );

		var players = new List<SuperuserPlayerCandidate> { new SuperuserPlayerCandidate( "101", "Two Words" ),
			new SuperuserPlayerCandidate( "102", "Trick; ban 101 perm" ), SuperuserPlayerCandidate.Offline( "103", "Gone" ) };
		var mute = SuperuserVotesBallot.Parse( "MUTE two words" );
		Check( failures, "resolve a multi-word online name once", mute.Resolve( players ) is null && mute.Target == "101" );
		Check( failures, "unknown or offline players cannot be nominated", SuperuserVotesBallot.Parse( "ban 103" ).Resolve( players ) is not null
			&& SuperuserVotesBallot.Parse( "kick 104" ).Resolve( players ) is not null );
		players.Add( new SuperuserPlayerCandidate( "104", "TWO WORDS" ) );
		Check( failures, "ambiguous names rejected", SuperuserVotesBallot.Parse( "kick Two Words" ).Resolve( players ) is not null );
		mute.Open( 0f, 10, 1 );
		mute.Cast( "102", true, 1f );
		mute.Review( 9f );
		Check( failures, "approval before the result is rejected", !mute.Approve( 9f, "mute", "101", 1800 ) );
		mute.Review( 10f );
		Check( failures, "review is not voting time", !mute.Cast( "104", false, 11f ) );
		Check( failures, "approval matches action, exact Steam ID and duration", !mute.Approve( 11f, "ban", "101", 1800 )
			&& !mute.Approve( 11f, "mute", "102", 1800 ) && !mute.Approve( 11f, "mute", "101", -1 ) && mute.ModerationLine() is null );
		Check( failures, "mute uses the existing gag command once", mute.Approve( 11f, "mute", "101", 1800 )
			&& !mute.Approve( 12f, "mute", "101", 0 ) && mute.ModerationLine().StartsWith( "gag 101 30m " ) );
		var kick = Review( "kick Trick; ban 101 perm", players );
		Check( failures, "player input cannot become command arguments", !kick.Approve( 12f, "kick", "102", 0 )
			&& kick.Approve( 12f, "kick", "102", -1 ) && kick.ModerationLine().StartsWith( "kick 102 " ) && !kick.ModerationLine().Contains( "ban" ) );
		var ban = Review( "ban 101", players );
		Check( failures, "explicit staff duration for bans", ban.Approve( 11f, "ban", "101", 3600 ) && ban.ModerationLine().StartsWith( "ban 101 1h " ) );
		var expired = Review( "ban 101", players );
		Check( failures, "expired votes cannot be approved", !expired.Approve( expired.Ends, "ban", "101", 0 ) && expired.ModerationLine() is null );
		return failures;
	}

	static SuperuserVotesBallot Review( string choice, List<SuperuserPlayerCandidate> players )
	{
		var vote = SuperuserVotesBallot.Parse( choice );
		vote.Resolve( players );
		vote.Open( 0f, 10, 0.6 );
		vote.Cast( "104", true, 1f );
		vote.Review( 10f );
		return vote;
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "Votes: " + what );
	}
}
