/// <summary>
/// How much an addon may do to players. Each addon has its own budget for every staff member it acts for, and one for
/// itself; bans, kicks and gags have a separate one, so nothing else an addon does can hold them up. The same player
/// can't be noted or warned without end, and what keeps failing on a player is tried less often.
/// </summary>
public sealed class SuperuserAddonBudget
{
	/// <summary>Actions at once, then this many a second: a full server can be muted in one go.</summary>
	public const int AtOnce = 64;
	public const double PerSecond = 1.0;

	/// <summary>Notes, warnings or failed tries on one player at once, then one every ten seconds.</summary>
	public const int RepeatsAtOnce = 5;
	public const double RepeatsPerSecond = 0.1;

	SuperuserRateLimiter _actions = new SuperuserRateLimiter( AtOnce, PerSecond );
	SuperuserRateLimiter _repeats = new SuperuserRateLimiter( RepeatsAtOnce, RepeatsPerSecond );

	/// <summary><paramref name="who"/> names the addon and the staff member it acts for; <paramref name="action"/> is the command.</summary>
	public bool Allows( string who, string action, string target, double now ) =>
		_actions.Has( Group( who, action ), now, 1 ) && _repeats.Has( who + "|failed|" + action + "|" + target, now, 1 ) && (!Repeats( action ) || _repeats.Has( who + "|" + action + "|" + target, now, 1 ));

	/// <summary>After the action: one that did nothing only counts against trying the same on that player again.</summary>
	public void Spend( string who, string action, string target, bool done, double now )
	{
		if ( !done )
		{
			_repeats.Allow( who + "|failed|" + action + "|" + target, now, 1 );
			return;
		}
		_actions.Allow( Group( who, action ), now, 1 );
		if ( Repeats( action ) ) _repeats.Allow( who + "|" + action + "|" + target, now, 1 );
	}

	static string Group( string who, string action ) => who + (action == "ban" || action == "kick" || action == "gag" ? "|stop" : "|other");
	static bool Repeats( string action ) => action == "note" || action == "warn";
}
