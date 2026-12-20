/// <summary>One ballot at a time: a question, a map vote, or a moderation vote that staff must confirm.</summary>
public sealed class SuperuserVotesModule : SuperuserModule
{
	public override string Id() => "votes";
	public override string Title() => "Votes";
	public override string Description() => "Polls, map votes, and staff-confirmed kick, ban and mute votes.";
	public override string Author() => "ZEROPOINTBRUH";
	public override string Version() => "1.0";
	public override bool EnabledByDefault() => false;
	public override string Requires() => "playercommands";

	public override void Start()
	{
		Superuser.Permission( SuperuserVotesCommands.Open, "Start a vote", "Open a poll, map vote, or a kick, ban or mute vote.", "player" );
		Superuser.Permission( SuperuserVotesCommands.Cast, "Vote", "Cast yes or no.", "player" );
		Superuser.Permission( SuperuserVotesCommands.Veto, "Review votes", "Cancel a vote, or confirm a passed request if you can also run its command.", "admin" );
		Superuser.Setting( "votes.ratio", "number", "0.6", 0.5, 1, "", "Votes", "settings", "Yes ratio", "Share of yes votes required.", false );
		Superuser.Setting( "votes.seconds", "integer", "30", 10, 180, "", "Votes", "settings", "Seconds", "How long a vote stays open.", false );
		Superuser.Setting( "votes.moderation", "bool", "false", 0, 0, "", "Votes", "settings", "Allow moderation votes",
			"When on, a passed kick, ban or mute vote still waits for a staff member to confirm it.", false );
		Superuser.Command( SuperuserVotesCommands.Vote() );
		Superuser.Command( SuperuserVotesCommands.Cancel() );
		Superuser.Command( SuperuserVotesCommands.Confirm() );
		SuperuserVotesNet.Ensure( Game.ActiveScene );
	}

	public override void Stop()
	{
		var net = SuperuserVotesNet.Find( Game.ActiveScene );
		if ( net is null ) return;
		net.Halt();
		net.GameObject.Destroy();
	}

	public override void OnCommand( string command, Connection caller )
	{
		var net = SuperuserVotesNet.Find( Game.ActiveScene );
		if ( net is null )
		{
			Superuser.Refuse( "unsupported", "Votes are not running." );
			return;
		}

		if ( command == "vetovote" ) net.Veto( caller );
		else if ( command == "confirmvote" ) net.Confirm( caller );
		else if ( command == "vote" ) net.Handle( caller, Superuser.ArgText( "choice" ) );
	}

	public override void OnJoin( Connection player )
	{
		var net = SuperuserVotesNet.Find( Game.ActiveScene );
		if ( net is not null ) net.Tell( player );
	}

	public override void OnSettingChanged( string key )
	{
		if ( key != "votes.moderation" || Superuser.SettingBool( key ) ) return;
		var net = SuperuserVotesNet.Find( Game.ActiveScene );
		if ( net is not null ) net.ModerationOff();
	}
}
