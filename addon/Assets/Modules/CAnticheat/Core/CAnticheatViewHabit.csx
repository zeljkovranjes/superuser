/// <summary>
/// How one player held their view over a stretch of play, for the anti-aim check: the share of it spent at the very
/// top or bottom of what the controller allows, how far the view turned in all, the ground covered and the shots
/// fired. Someone who runs around and shoots while looking straight up or down the whole time, or while spinning, is
/// not aiming with their view (live server, 2026-12-16: the two cheaters held the limit in 96 to 99 % of their
/// samples, the honest players in 5 % at most).
/// </summary>
public sealed class CAnticheatViewHabit
{
	public const int None = 0;
	public const int Pinned = 1;
	public const int Spinning = 2;

	bool _hasYaw;
	float _lastYaw;
	double _pitchSum;

	/// <summary>When the stretch began (host seconds; -1 before <see cref="Start"/>).</summary>
	public double From { get; private set; } = -1.0;
	public int Samples { get; private set; }
	public int AtLimit { get; private set; }
	public int Shots { get; private set; }
	/// <summary>Degrees the view turned sideways in all.</summary>
	public double Turned { get; private set; }
	/// <summary>Units covered across the ground.</summary>
	public double Moved { get; private set; }

	/// <summary>Starts a new stretch.</summary>
	public void Start( double now )
	{
		From = now;
		Samples = 0;
		AtLimit = 0;
		Shots = 0;
		Turned = 0.0;
		Moved = 0.0;
		_pitchSum = 0.0;
		_hasYaw = false;
	}

	/// <summary>
	/// One view update: at the limit when the pitch is within <paramref name="edge"/> degrees of
	/// <paramref name="clamp"/> (the controller's pitch limit) or past it. Angles that aren't numbers are left out.
	/// </summary>
	public void Sample( float pitch, float yaw, float clamp, double edge )
	{
		if ( !float.IsFinite( pitch ) || !float.IsFinite( yaw ) || clamp <= 0 ) return;
		Samples++;
		if ( Math.Abs( pitch ) >= clamp - edge )
		{
			AtLimit++;
			_pitchSum += pitch;
		}

		if ( _hasYaw )
		{
			var turn = (double)Math.Abs( yaw - _lastYaw ) % 360.0;
			Turned += turn > 180.0 ? 360.0 - turn : turn;
		}

		_hasYaw = true;
		_lastYaw = yaw;
	}

	public void Move( double units )
	{
		if ( units > 0 ) Moved += units;
	}

	public void Shot()
	{
		Shots++;
	}

	/// <summary>The share of the updates spent at the limit (0 to 100).</summary>
	public double Share => Samples == 0 ? 0.0 : (double)AtLimit * 100.0 / (double)Samples;

	/// <summary>Full turns of the view.</summary>
	public double Turns => Turned / 360.0;

	/// <summary>Whether the limit held was the upper one (pitch below zero looks up).</summary>
	public bool Up => _pitchSum < 0;

	/// <summary>
	/// What the stretch shows: <see cref="Pinned"/> when at least <paramref name="share"/> % of it was at the limit,
	/// <see cref="Spinning"/> when the view made at least <paramref name="turns"/> full turns (0: not looked at),
	/// each only for someone who was playing: enough updates, shots and ground covered. Else <see cref="None"/>.
	/// </summary>
	public int Verdict( int leastSamples, int leastShots, double leastMoved, double share, double turns )
	{
		if ( Samples < leastSamples || Shots < leastShots || Moved < leastMoved ) return None;
		if ( share > 0 && Share >= share ) return Pinned;
		if ( turns > 0 && Turns >= turns ) return Spinning;
		return None;
	}
}
