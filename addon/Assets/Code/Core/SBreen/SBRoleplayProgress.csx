/// <summary>Pure XP curves, ranks, skill points, prestige and daily streak progression helpers.</summary>
public static class SBRoleplayProgress
{
	const long MaxLevel = 10000;

	public static SBValue Call( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "progress.exp_xp_for_level":
				return SBDataValue.Int( ExpThreshold( (int)SBRoleplay.BoundedInt( args, 0, 1, MaxLevel ), SBRoleplay.BoundedNumber( args, 1, 1.0, SuperuserArgumentParser.MaximumMagnitude ), SBRoleplay.BoundedNumber( args, 2, 1.0, 10.0 ) ) );
			case "progress.exp_level_for_xp":
				return SBDataValue.Int( ExpLevel( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.BoundedNumber( args, 1, 1.0, SuperuserArgumentParser.MaximumMagnitude ), SBRoleplay.BoundedNumber( args, 2, 1.0, 10.0 ), (int)SBRoleplay.OptInt( args, 3, 1000, 1, MaxLevel ) ) );
			case "progress.exp_progress":
				return SBDataValue.Number( ExpProgress( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.BoundedNumber( args, 1, 1.0, SuperuserArgumentParser.MaximumMagnitude ), SBRoleplay.BoundedNumber( args, 2, 1.0, 10.0 ), (int)SBRoleplay.OptInt( args, 3, 1000, 1, MaxLevel ) ) );
			case "progress.xp_to_next":
				return SBDataValue.Int( XpToNext( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.BoundedNumber( args, 1, 1.0, SuperuserArgumentParser.MaximumMagnitude ), SBRoleplay.BoundedNumber( args, 2, 1.0, 10.0 ), (int)SBRoleplay.OptInt( args, 3, 1000, 1, MaxLevel ) ) );
			case "progress.poly_xp_for_level":
				return SBDataValue.Int( PolyThreshold( SBRoleplay.BoundedInt( args, 0, 1, MaxLevel ), SBRoleplay.BoundedNumber( args, 1, 1.0, SuperuserArgumentParser.MaximumMagnitude ), SBRoleplay.BoundedNumber( args, 2, 1.0, 6.0 ) ) );
			case "progress.poly_level_for_xp":
				return SBDataValue.Int( PolyLevel( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.BoundedNumber( args, 1, 1.0, SuperuserArgumentParser.MaximumMagnitude ), SBRoleplay.BoundedNumber( args, 2, 1.0, 6.0 ), SBRoleplay.OptInt( args, 3, 1000, 1, MaxLevel ) ) );
			case "progress.tier_for_points":
				return SBDataValue.Int( TierForPoints( SBRoleplay.ReadInt( args, 0 ), SBRoleplay.ReadText( args, 1 ) ) );
			case "progress.tier_progress":
				return SBDataValue.Number( TierProgress( SBRoleplay.ReadInt( args, 0 ), SBRoleplay.ReadText( args, 1 ) ) );
			case "progress.unlock_level":
				var level = SBRoleplay.PosInt( args, 0 );
				var prestige = SBRoleplay.NonnegInt( args, 1 );
				var reqLevel = SBRoleplay.PosInt( args, 2 );
				var reqPrestige = SBRoleplay.OptInt( args, 3, 0, 0, SBRoleplay.Limit );
				return SBDataValue.Bool( prestige >= reqPrestige && level >= reqLevel );
			case "progress.skill_points":
				return SBDataValue.Int( SkillPoints( SBRoleplay.PosInt( args, 0 ), SBRoleplay.NonnegInt( args, 1 ), SBRoleplay.NonnegInt( args, 2 ), SBRoleplay.OptInt( args, 3, 0, 0, SBRoleplay.Limit ) ) );
			case "progress.respec_cost":
				return SBDataValue.Int( RespecCost( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.NonnegInt( args, 1 ), SBRoleplay.NonnegInt( args, 2 ), (int)SBRoleplay.OptInt( args, 3, 0, 0, 32 ), SBRoleplay.OptInt( args, 4, 0, 0, 10000 ) ) );
			case "progress.prestige_bonus":
				return SBDataValue.Number( PrestigeBonus( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.NonnegInt( args, 1 ), SBRoleplay.OptInt( args, 2, 100000, 0, SBRoleplay.Limit ) ) );
			case "progress.prestige_keep":
				var curLevel = SBRoleplay.PosInt( args, 0 );
				var resetLevel = SBRoleplay.PosInt( args, 1 );
				var rewardPer = SBRoleplay.OptInt( args, 2, 1, 1, SBRoleplay.Limit );
				if ( curLevel < resetLevel ) throw new Exception( "Level is below prestige requirement." );
				var span = curLevel - resetLevel + 1;
				if ( span > SBRoleplay.Limit / rewardPer ) throw new Exception( "Prestige reward out of range." );
				return SBDataValue.Int( span * rewardPer );
			case "progress.daily_streak":
				var streak = SBRoleplay.NonnegInt( args, 0 );
				var days = SBRoleplay.NonnegInt( args, 1 );
				var maxStreak = SBRoleplay.OptInt( args, 2, SBRoleplay.Limit, 1, SBRoleplay.Limit );
				if ( days == 0 ) return SBDataValue.Int( Math.Min( streak, maxStreak ) );
				if ( days == 1 ) return SBDataValue.Int( streak >= maxStreak ? maxStreak : streak + 1 );
				return SBDataValue.Int( 1 );
			case "progress.xp_rate_eta":
				var remaining = SBRoleplay.NonnegInt( args, 0 );
				var earned = SBRoleplay.NonnegInt( args, 1 );
				var seconds = SBRoleplay.PosNumber( args, 2 );
				if ( remaining == 0 ) return SBDataValue.Number( 0 );
				if ( earned == 0 ) return SBDataValue.Number( -1 );
				return SBRoleplay.CheckedNumber( (double)remaining * seconds / earned, "ETA out of range." );
		}
		throw new Exception( "Unknown progression operation." );
	}

	static double ExpRaw( int level, double baseXp, double growth )
	{
		if ( level <= 1 ) return 0.0;
		var n = level - 1;
		if ( growth == 1.0 ) return baseXp * n;
		if ( Math.Abs( growth - 1.0 ) < 1e-6 )
		{
			var x = n * Math.Log( growth );
			var expm1 = Math.Abs( x ) < 1e-4 ? x * (1.0 + x * (0.5 + x * (1.0 / 6.0 + x / 24.0))) : Math.Exp( x ) - 1.0;
			return baseXp * (expm1 / (growth - 1.0));
		}
		return baseXp * ((Math.Pow( growth, n ) - 1.0) / (growth - 1.0));
	}

	static long ExpThreshold( int level, double baseXp, double growth )
	{
		var raw = ExpRaw( level, baseXp, growth );
		if ( !double.IsFinite( raw ) || raw > SuperuserArgumentParser.MaximumMagnitude )
			throw new Exception( "XP threshold out of range." );
		var whole = (long)Math.Floor( raw + 1e-9 );
		if ( whole > SBRoleplay.Limit ) throw new Exception( "XP threshold out of range." );
		return whole;
	}

	static bool ExpFits( int level, double baseXp, double growth, long xp )
	{
		var raw = ExpRaw( level, baseXp, growth );
		if ( !double.IsFinite( raw ) || raw > SuperuserArgumentParser.MaximumMagnitude + 1 ) return false;
		return (long)Math.Floor( raw + 1e-9 ) <= xp;
	}

	static int ExpLevel( long xp, double baseXp, double growth, int maxLevel )
	{
		var low = 1;
		var high = maxLevel;
		while ( low < high )
		{
			var mid = (low + high + 1) / 2;
			if ( ExpFits( mid, baseXp, growth, xp ) ) low = mid;
			else high = mid - 1;
		}
		return low;
	}

	static double ExpProgress( long xp, double baseXp, double growth, int maxLevel )
	{
		var level = ExpLevel( xp, baseXp, growth, maxLevel );
		if ( level >= maxLevel ) return 1.0;
		var cur = ExpThreshold( level, baseXp, growth );
		var nextRaw = Math.Floor( ExpRaw( level + 1, baseXp, growth ) + 1e-9 );
		if ( !double.IsFinite( nextRaw ) || nextRaw <= cur ) return 0.0;
		return Math.Clamp( (xp - cur) / (nextRaw - cur), 0.0, 1.0 );
	}

	static long XpToNext( long xp, double baseXp, double growth, int maxLevel )
	{
		var level = ExpLevel( xp, baseXp, growth, maxLevel );
		if ( level >= maxLevel ) return 0;
		return ExpThreshold( level + 1, baseXp, growth ) - xp;
	}

	static long PolyThreshold( long level, double baseXp, double power )
	{
		if ( level <= 1 ) return 0;
		var raw = baseXp * Math.Pow( level - 1, power );
		if ( !double.IsFinite( raw ) || raw > SuperuserArgumentParser.MaximumMagnitude )
			throw new Exception( "XP threshold out of range." );
		var whole = (long)Math.Floor( raw + 1e-9 );
		if ( whole > SBRoleplay.Limit ) throw new Exception( "XP threshold out of range." );
		return whole;
	}

	static bool PolyFits( long level, double baseXp, double power, long xp )
	{
		if ( level <= 1 ) return true;
		var raw = baseXp * Math.Pow( level - 1, power );
		if ( !double.IsFinite( raw ) || raw > SuperuserArgumentParser.MaximumMagnitude + 1 ) return false;
		return (long)Math.Floor( raw + 1e-9 ) <= xp;
	}

	static long PolyLevel( long xp, double baseXp, double power, long maxLevel )
	{
		var est = 1L + (long)Math.Min( maxLevel - 1, Math.Floor( Math.Pow( xp / baseXp, 1.0 / power ) ) );
		while ( est > 1 && !PolyFits( est, baseXp, power, xp ) ) est--;
		while ( est < maxLevel && PolyFits( est + 1, baseXp, power, xp ) ) est++;
		return est;
	}

	static long TierForPoints( long points, string row )
	{
		var thresholds = SBRoleplay.PackedInts( row, true, false, -SBRoleplay.Limit, SBRoleplay.Limit );
		long met = 0;
		for ( var i = 0; i < thresholds.Count; i++ )
			if ( points >= thresholds[i] ) met++;
		return met;
	}

	static double TierProgress( long points, string row )
	{
		var thresholds = SBRoleplay.PackedInts( row, false, true, -SBRoleplay.Limit, SBRoleplay.Limit );
		var last = thresholds.Count - 1;
		if ( points >= thresholds[last] ) return 1.0;
		if ( points < thresholds[0] )
			return thresholds[0] > 0 && points > 0 ? (double)points / thresholds[0] : 0.0;
		for ( var i = 0; i < last; i++ )
		{
			if ( points < thresholds[i + 1] )
				return (double)(points - thresholds[i]) / (thresholds[i + 1] - thresholds[i]);
		}
		return 1.0;
	}

	static long SkillPoints( long level, long perLevel, long spent, long bonus )
	{
		var gained = level - 1;
		if ( perLevel > 0 && gained > (SBRoleplay.Limit - bonus) / perLevel )
			throw new Exception( "Skill points out of range." );
		var earned = gained * perLevel + bonus;
		if ( spent > earned ) throw new Exception( "Spent skill points exceed earned points." );
		return earned - spent;
	}

	static long RespecCost( long spentPoints, long baseCost, long perPoint, int respecs, long growthBps )
	{
		if ( perPoint > 0 && spentPoints > (SBRoleplay.Limit - baseCost) / perPoint )
			throw new Exception( "Respec cost out of range." );
		var cost = baseCost + spentPoints * perPoint;
		for ( var i = 0; i < respecs; i++ )
		{
			var add = SBRoleplay.BasisPoints( cost, growthBps, true );
			if ( add > SBRoleplay.Limit - cost ) throw new Exception( "Respec cost out of range." );
			cost += add;
		}
		return cost;
	}

	static double PrestigeBonus( long prestige, long perPrestigeBps, long maxBps )
	{
		if ( prestige == 0 || perPrestigeBps == 0 ) return 1.0;
		var bps = prestige > maxBps / perPrestigeBps ? maxBps : prestige * perPrestigeBps;
		var mult = 1.0 + bps / 10000.0;
		if ( !double.IsFinite( mult ) || mult > SuperuserArgumentParser.MaximumMagnitude )
			throw new Exception( "Prestige multiplier out of range." );
		return mult;
	}
}
