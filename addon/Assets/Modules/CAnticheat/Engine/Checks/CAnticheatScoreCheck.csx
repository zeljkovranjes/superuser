/// <summary>
/// The suspicion score as a check, so it has its own switch, action, exemptions, sensitivity and flags like any
/// other: CAnticheat adds up each player's hints and proofs (<see cref="CAnticheatScore"/>) and raises this check's
/// flag when the total reaches a stage: watch (staff are told and a screenshot is taken), kick, ban. The work is
/// CAnticheat's (<see cref="CAnticheatModule"/>); this class holds the settings.
/// </summary>
public sealed class CAnticheatScoreCheck : CAnticheatCheck
{
	public const string Key = "score";

	public override string Id() => Key;
	public override string Title() => "Suspicion score";
	public override string Description() => "Adds up everything the other checks notice about a player in the last minutes, compared with everyone else online. One odd moment does nothing; many different ones get the player watched, then removed.";
	public override string Actions() => "log,kick,ban";
	// Kick out of the box: the strongest thing the score may do. Ban needs the owner's choice and a ban score
	public override string DefaultAction() => "kick";

	public override void Define()
	{
		Setting( "window", "integer", "Minutes counted", "Flags older than this no longer count towards a player's score.", 2, 120, "10", "10", "15", true );
		Setting( "watch", "number", "Score to watch (0 off)", "At this score staff are told the player looks suspicious and a screenshot is taken. A hint adds 1, a proof adds 4; one check counts at most three times.", 0, 200, "12", "8", "6", false );
		// Live server, 2026-12-16 (165 players, 3.5 h, replayed): the 125 honest players who were flagged at all peaked at
		// 11 (9 in 10 under 7); the two cheaters reached 27 (with proof) and 17 (hints from six kinds of check)
		Setting( "kick", "number", "Score to kick (0 off)", "At this score the player is kicked, when the action allows it.", 0, 200, "20", "15", "12", false );
		Setting( "ban", "number", "Score to ban (0 off)", "At this score the player is banned, when the action is ban.", 0, 200, "0", "0", "30", false );
		Setting( "hints", "integer", "Kinds of hint that remove without proof (0 never)", "Hints alone remove a player only when this many different kinds of check gave them. With 0 a kick or ban always needs at least one proof.", 0, 20, "0", "5", "4", true );
	}
}
