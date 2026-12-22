/// <summary>The projection and wall result belong to one body. Neither survives a lost subject.</summary>
public sealed class SBFollowProjection
{
	public int CheckedFrame, NextValue, Rank;
	public double PendingAt = -1;
	public double NextCheck, MustCheck, RefreshBy;
	public double Expires => RefreshBy + (SBFollowSight.Lifetime - SBFollowSight.Interval);
	public float X, Y, Width, Height, Distance, Scale, Alpha;
	public bool Available, Aimed, Clear, Traced, Fading;
	int _reuses;

	public bool Combat => Aimed || Rank < SBFollowBudget.CloseCount;

	public double ValueBy;

	public void Select( int rank )
	{
		if ( rank < SBFollowBudget.CloseCount && Rank >= SBFollowBudget.CloseCount ) { NextValue = 0; ValueBy = 0; }
		Rank = rank;
	}

	public void Applied( int frame, int period, int cadence, double now )
	{
		PendingAt = -1;
		ValueBy = Combat ? now + 0.1 : double.MaxValue;
		if ( Aimed ) NextValue = 0;
		else if ( Rank < SBFollowBudget.CloseCount )
		{
			// Give each near rank a stable phase. The time deadline still wins on a slower frame.
			NextValue = frame + 1 + (Rank + cadence - (frame + 1) % cadence) % cadence;
		}
		else NextValue = frame + period;
	}

	public bool Keep( bool connected, bool active, bool vanished )
	{
		if ( connected && active && !vanished ) return true;
		Forget();
		return false;
	}

	public void Forget()
	{
		Available = false;
		Traced = false;
		Clear = false;
		CheckedFrame = 0;
		PendingAt = -1;
		NextCheck = MustCheck = RefreshBy = 0;
		Alpha = 0f;
		Fading = false;
	}

	public bool Locate( float x, float y, float width, float height, float distance, bool ahead, bool aimed, SBFollowOptions options )
	{
		var margin = options.Margin == 0f ? 0f : options.Margin * options.Scaling( distance );
		if ( !ahead || !(distance >= options.Near && distance <= options.Far)
			|| !(x >= -margin && x < width + margin && y >= -margin && y < height + margin)
				&& (!options.Offscreen || !float.IsFinite( x ) || !float.IsFinite( y )) )
		{
			Forget();
			return false;
		}
		X = x;
		Y = y;
		Width = width;
		Height = height;
		Distance = distance;
		Scale = options.Scale <= 0f ? 1f : options.Scaling( distance );
		Fading = Alpha != 1f || distance < options.Near + options.FadeIn || distance > options.Far - options.FadeOut;
		if ( aimed && !Aimed ) { NextValue = 0; ValueBy = 0; }
		Aimed = aimed;
		Available = true;
		return true;
	}

	public bool Wants( bool turn, bool still, double now )
	{
		if ( !Available ) return false;
		if ( now >= MustCheck ) return true;
		if ( !turn || now < NextCheck || still && ++_reuses <= 10 ) return false;
		MustCheck = now;
		return true;
	}

	public void Sight( bool clear, double now, int frame )
	{
		// A fresh result must not take every grant from new entrants at high FPS. Preserve
		// the early staggered turn for movement, but promote every result before expiry.
		NextCheck = now + 0.075;
		MustCheck = now + 0.125;
		RefreshBy = now + SBFollowSight.Interval;
		CheckedFrame = frame;
		Traced = true;
		Clear = clear;
		_reuses = 0;
	}

	public bool Expire( double now, bool walls )
	{
		if ( !Traced || now <= Expires ) return false;
		Traced = Clear = false;
		if ( !walls ) Alpha = 0f;
		return true;
	}

	public bool Step( SBFollowOptions options, bool allowed, float delta )
	{
		if ( !Available || !allowed || !options.Walls && !Clear )
		{
			Alpha = 0f;
			Fading = false;
			return false;
		}
		var target = Distance >= options.Near + options.FadeIn && Distance <= options.Far - options.FadeOut ? 1f : options.Opacity( Distance );
		if ( target != Alpha ) Alpha = options.Advance( Alpha, target, delta );
		Fading = Alpha != target;
		return Alpha >= 0.01f;
	}

	public bool Placed( SBGuiRun run ) => Available && X >= 0f && X < Width && Y >= 0f && Y < Height && Alpha >= 0.01f
		&& !run.Closed && !run.Revoked && run.Tree.Ordered.Count != 0;

	// Only passive templated surfaces may transfer a retained control tree between subjects.
	public void Bind( SBGuiRun run, string subject )
	{
		run.Subject = subject;
		run.Projected = this;
		run.Projection = null;
		run.Follow = null;
		run.Focus = null;
		run.Effects.Clear();
		run.Revoke();
	}

	public string Read( string key )
	{
		if ( !Available ) return "";
		switch ( key )
		{
			case "x": return SuperuserArgumentParser.Format( X );
			case "y": return SuperuserArgumentParser.Format( Y );
			case "width": return SuperuserArgumentParser.Format( Width );
			case "height": return SuperuserArgumentParser.Format( Height );
			case "distance": return SuperuserArgumentParser.Format( Distance );
			case "scale": return SuperuserArgumentParser.Format( Scale );
			case "aimed": return Aimed ? "true" : "false";
			case "clear": return !Traced ? "" : Clear ? "true" : "false";
		}
		return "";
	}
}
