/// <summary>
/// Anti-aim: a player who runs around and shoots while their view stays at the very top or bottom of what the
/// controller allows, or spins without end. A cheat does that to hide the head from other players' shots while it
/// aims by itself (silent aim), so the view everyone else sees has nothing to do with where the shots go. Only
/// stretches with shots from the guns statistics judge and ground covered count: looking at the floor while building
/// is nobody's business. A hint: it adds to the suspicion score.
/// </summary>
public sealed class CAnticheatAntiAimCheck : CAnticheatCheck
{
	const int MostPlayers = 256;
	const int MostTicksALook = 64;
	// Updates a stretch needs before it says anything, and how close to the limit counts as at it (degrees)
	const int LeastSamples = 60;
	const double Edge = 1.5;
	const double LeastMoved = 200;
	// The pitch limit of a controller that names none
	const float StockClamp = 89f;

	Dictionary<Guid, CAnticheatViewHabit> _habits = new Dictionary<Guid, CAnticheatViewHabit>();
	Dictionary<Guid, double> _seenTo = new Dictionary<Guid, double>();
	Dictionary<Guid, Vector3> _lastAt = new Dictionary<Guid, Vector3>();
	int _cursor;

	public override string Id() => "antiaim";
	public override string Title() => "Anti-aim";
	public override string Description() => "Running around and shooting with the view held straight up or down, or spinning without end: the view is not what aims. Counts only stretches with shots from the guns statistics judge.";
	public override string Actions() => "log,kick,ban";
	public override string DefaultAction() => "log";
	public override string Strength() => "hint";

	public override void Define()
	{
		Setting( "share", "integer", "Share of the time at the limit (%)", "The view at the very top or bottom for at least this share of a stretch, while moving and shooting, is flagged (0 off).", 0, 100, "95", "90", "80", false );
		Setting( "turns", "integer", "Full turns of the view (0 off)", "The view turning at least this many full turns in a stretch, while moving and shooting, is flagged.", 0, 500, "60", "40", "25", false );
		Setting( "seconds", "integer", "Length of a stretch (s)", "How long a player's view is watched before it is judged.", 10, 300, "30", "20", "15", true );
		Setting( "shots", "integer", "Least shots in a stretch", "Stretches with fewer shots from a judged gun say nothing.", 1, 100, "5", "3", "2", true );
	}

	public override void OnAttack( Connection player, BaseCombatWeapon weapon )
	{
		if ( player is null || weapon is null || !weapon.UsesAmmo || !WeaponJudged( weapon.GameObject ) ) return;
		if ( _habits.ContainsKey( player.Id ) ) _habits[player.Id].Shot();
	}

	public override void OnTick( int budget )
	{
		var scene = Game.ActiveScene;
		if ( scene is null ) return;
		var now = (double)RealTime.Now;
		var seen = 0;
		var looked = 0;
		foreach ( var controller in scene.GetAllComponents<PlayerController>() )
		{
			if ( ++seen > MostPlayers || looked >= budget ) return;
			if ( seen <= _cursor ) continue;
			_cursor = seen;
			looked++;
			Look( controller, now );
		}

		_cursor = 0;
	}

	void Look( PlayerController controller, double now )
	{
		var owner = controller.GameObject.Network.Owner;
		if ( owner is null ) return;
		var id = owner.Id;
		var history = History( owner ) as CAnticheatHistory;
		// Seated (Sandbox parents a sitting player to the seat), not watched, or the host hitched: the stretch starts again
		if ( history is null || controller.GameObject.Root != controller.GameObject || !Watching( owner ) || HostHitched( 1.0 ) )
		{
			Drop( id );
			return;
		}

		if ( !_habits.ContainsKey( id ) )
		{
			if ( _habits.Count >= MostPlayers ) return;
			_habits[id] = new CAnticheatViewHabit();
		}

		var habit = _habits[id];
		var at = controller.WorldPosition;
		if ( habit.From < 0 || !_seenTo.ContainsKey( id ) )
		{
			habit.Start( now );
			_seenTo[id] = now;
			_lastAt[id] = at;
			return;
		}

		habit.Move( (double)(at - _lastAt[id]).WithZ( 0 ).Length );
		_lastAt[id] = at;
		var clamp = controller.PitchClamp > 0 ? controller.PitchClamp : StockClamp;
		var since = _seenTo[id];
		// Oldest unseen update first, so the turns add up in order
		var count = 0;
		while ( count < history.Ticks && count < MostTicksALook && history.TickTime( count ) > since ) count++;
		for ( int back = count - 1; back >= 0; back-- ) habit.Sample( history.TickPitch( back ), history.TickYaw( back ), clamp, Edge );
		_seenTo[id] = now;
		if ( now - habit.From < Number( "seconds" ) ) return;
		Judge( owner, habit, now );
		habit.Start( now );
	}

	void Judge( Connection player, CAnticheatViewHabit habit, double now )
	{
		var verdict = habit.Verdict( LeastSamples, (int)Number( "shots" ), LeastMoved, Number( "share" ), Number( "turns" ) );
		if ( verdict == CAnticheatViewHabit.None ) return;
		var seconds = Math.Round( now - habit.From );
		var facts = new CAnticheatFacts()
			.Add( "share of the time at the limit (%)", Math.Round( habit.Share ) )
			.Add( "full turns of the view", Math.Round( habit.Turns ) )
			.Add( "shots", (double)habit.Shots )
			.Add( "ground covered (units)", Math.Round( habit.Moved ) )
			.Add( "seconds", seconds );
		var way = habit.Up ? "up" : "down";
		var reason = verdict == CAnticheatViewHabit.Pinned
			? $"looked straight {way} for {Math.Round( habit.Share )} % of {seconds} s while covering {Math.Round( habit.Moved )} units and firing {habit.Shots} shots"
			: $"turned their view {Math.Round( habit.Turns )} full turns in {seconds} s while covering {Math.Round( habit.Moved )} units and firing {habit.Shots} shots";
		FlagWith( player, reason, facts.Json() );
	}

	void Drop( Guid id )
	{
		_habits.Remove( id );
		_seenTo.Remove( id );
		_lastAt.Remove( id );
	}

	public override void OnLeave( Connection player )
	{
		Drop( player.Id );
	}

	public override void OnStop()
	{
		_habits.Clear();
		_seenTo.Clear();
		_lastAt.Clear();
	}
}
