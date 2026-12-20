/// <summary>Run the actual vote descriptors through the host's tokenizer, rank resolver and typed parser.</summary>
public static class SuperuserVotesCommandsTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var ranks = SuperuserDefaultRanks.Create();
		var starter = new SuperuserRankUser( "11" );
		starter.Permissions.Set( SuperuserVotesCommands.Open, SuperuserPermissionEffect.Allow );
		ranks.AddUser( starter );
		var voter = new SuperuserRankUser( "12" );
		voter.Permissions.Set( SuperuserVotesCommands.Cast, SuperuserPermissionEffect.Allow );
		ranks.AddUser( voter );
		ranks.Group( "admin" ).Allow( SuperuserVotesCommands.Veto );
		ranks.AddUser( new SuperuserRankUser( "13" ).Join( "admin" ) );
		var permissions = SuperuserPermissions.All();
		permissions.AddRange( new List<string> { SuperuserVotesCommands.Open, SuperuserVotesCommands.Cast, SuperuserVotesCommands.Veto } );
		var resolver = new SuperuserRankResolver( ranks, new SuperuserOwners(), permissions, false );
		var dispatcher = new SuperuserDispatcher();
		dispatcher.Register( SuperuserVotesCommands.Vote(), "votes", false );
		dispatcher.Register( SuperuserVotesCommands.Cancel(), "votes", false );
		dispatcher.Register( SuperuserVotesCommands.Confirm(), "votes", false );
		var players = new List<SuperuserPlayerCandidate>();

		var poll = dispatcher.Prepare( "11", "/vote Play one more round?", resolver, players );
		if ( !poll.IsReady || poll.Arguments.Text( "choice" ) != "Play one more round?" ) failures.Add( "The starter's whole question should reach the vote." );
		var cast = dispatcher.Prepare( "12", "/vote YES", resolver, players );
		if ( !cast.IsReady || SuperuserVotesCommands.Answer( cast.Arguments.Text( "choice" ) ) != "yes" ) failures.Add( "A voter without start permission should be able to vote." );
		if ( dispatcher.Prepare( "14", "/vote no", resolver, players ).Outcome != "denied" || dispatcher.Prepare( "12", "/vetovote", resolver, players ).Outcome != "denied"
			|| dispatcher.Prepare( "11", "/confirmvote kick 12", resolver, players ).Outcome != "denied" ) failures.Add( "Voting and starting do not grant review permission." );
		if ( !dispatcher.Prepare( "13", "/vetovote", resolver, players ).IsReady ) failures.Add( "Staff should be able to veto without cast permission." );
		var confirm = dispatcher.Prepare( "13", "/confirmvote MUTE 12 30m", resolver, players );
		if ( !confirm.IsReady || confirm.Arguments.Text( "action" ) != "mute" || confirm.Arguments.Duration( "length" ).Seconds != 1800 ) failures.Add( "The staff duration must be parsed as a duration." );
		if ( dispatcher.Prepare( "13", "/confirmvote rank 12 owner", resolver, players ).IsReady
			|| dispatcher.Prepare( "13", "/confirmvote ban 12 1h kick 11", resolver, players ).IsReady ) failures.Add( "Staff confirmation cannot run extra commands." );
		var console = dispatcher.Prepare( SuperuserRankResolver.Console, "vote map org.name", resolver, players );
		if ( !console.IsReady || SuperuserVotesBallot.Parse( console.Arguments.Text( "choice" ) ).Target != "org.name" ) failures.Add( "A console request must not need a local player." );
		return failures;
	}
}
