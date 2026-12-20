/// <summary>The dispatcher admits either /vote permission. The host checks the specific choice again.</summary>
public static class SuperuserVotesCommands
{
	public const string Open = "votes.start";
	public const string Cast = "votes.cast";
	public const string Veto = "votes.veto";

	public static SuperuserCommandDescriptor Vote()
		=> new SuperuserCommandDescriptor( "vote", Cast, "Vote yes or no, or start a poll, map or moderation vote.", SuperuserExecutionPolicy.ChangesState )
			.OrNarrow( Open )
			.Argument( SuperuserArgumentDescriptor.Remainder( "choice", "yes, no, a question, map org.name, or kick, ban or mute followed by an online player's exact name or Steam ID. Prefix a question with poll to force a poll." ) );

	public static SuperuserCommandDescriptor Cancel()
		=> new SuperuserCommandDescriptor( "vetovote", Veto, "Cancel the open vote or pending request.", SuperuserExecutionPolicy.ChangesState );

	public static SuperuserCommandDescriptor Confirm()
		=> new SuperuserCommandDescriptor( "confirmvote", Veto, "Approve the passed vote as yourself. Requires permission for the action too.", SuperuserExecutionPolicy.ChangesState )
			.Argument( SuperuserArgumentDescriptor.Choice( "action", "The passed action.", new List<string> { "kick", "ban", "mute", "map" } ) )
			.Argument( SuperuserArgumentDescriptor.Text( "target", "The Steam ID or map ident in the request." ) )
			.Argument( SuperuserArgumentDescriptor.Duration( "length", "Required for ban or mute only: 30m, 2h, 7d or perm." ).Optional() );

	public static string Answer( string choice )
	{
		var answer = (choice ?? "").Trim().ToLowerInvariant();
		return answer == "yes" || answer == "no" ? answer : "";
	}
}
