/// <summary>
/// Teams or jobs for area rules, for a game that has them. Area rules name ranks (admin) and teams (team:police); a
/// team entry matches a player when the game puts them in that team. Superuser itself knows no teams: a game or addon
/// that does derives a class from this one (a public parameterless constructor), found among the loaded scripts, and
/// says what each player's team is. The first one found is used. With none, the Area Manager offers no teams and team
/// entries match nobody.
/// <code>
/// public sealed class MyGameAreaTeams : SuperuserAreaTeams
/// {
///     public override string Title() => "Job";
///     public override List&lt;string&gt; Teams() => new List&lt;string&gt; { "police", "medic" };
///     public override string TeamOf( Connection player ) => MyJobs.Of( player );
/// }
/// </code>
/// Members name only engine types; keep <see cref="TeamOf"/> cheap (it runs for several players each frame).
/// </summary>
public class SuperuserAreaTeams
{
	/// <summary>What the game calls them ("Team", "Job").</summary>
	public virtual string Title() => "Team";

	/// <summary>Every team, as lowercase keys (police, medic), for the menu to offer.</summary>
	public virtual List<string> Teams() => new List<string>();

	/// <summary>On the host: the team of this player, as a lowercase key; "" for none.</summary>
	public virtual string TeamOf( Connection player ) => "";
}
