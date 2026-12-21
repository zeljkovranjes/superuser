/// <summary>Server prop budget, rate-limit, and cleanup calculations.</summary>
public static class SBBuildKitQuota
{
	public static SBValue Call( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "quota.remaining":
			{
				var used = SBBuildKit.ReadRangeInt( args, 0, 0, SBBuildKit.MaxInteger );
				var limit = SBBuildKit.ReadRangeInt( args, 1, 0, SBBuildKit.MaxInteger );
				return SBBuildKit.IntVal( used >= limit ? 0L : limit - used );
			}
			case "quota.can_spawn":
			{
				var used = SBBuildKit.ReadRangeInt( args, 0, 0, SBBuildKit.MaxInteger );
				var limit = SBBuildKit.ReadRangeInt( args, 1, 0, SBBuildKit.MaxInteger );
				var adding = args.Count > 2 ? SBBuildKit.ReadRangeInt( args, 2, 0, SBBuildKit.MaxInteger ) : 1L;
				return SBDataValue.Bool( used <= limit && adding <= limit - used );
			}
			case "quota.over_limit":
			{
				var used = SBBuildKit.ReadRangeInt( args, 0, 0, SBBuildKit.MaxInteger );
				var limit = SBBuildKit.ReadRangeInt( args, 1, 0, SBBuildKit.MaxInteger );
				return SBBuildKit.IntVal( used > limit ? used - limit : 0L );
			}
			case "quota.utilization":
			{
				var used = SBBuildKit.ReadRangeInt( args, 0, 0, SBBuildKit.MaxInteger );
				var limit = SBBuildKit.ReadRangeInt( args, 1, 0, SBBuildKit.MaxInteger );
				if ( limit == 0 ) return SBBuildKit.NumVal( used == 0 ? 0.0 : 1.0 );
				return SBBuildKit.NumVal( Math.Clamp( (double)used / limit, 0.0, 1.0 ) );
			}
			case "quota.tier_limit":
			{
				var baseLimit = SBBuildKit.ReadRangeInt( args, 0, 0, SBBuildKit.MaxInteger );
				var multiplier = SBBuildKit.ReadNonnegNum( args, 1 );
				var bonus = args.Count > 2 ? SBBuildKit.ReadInt( args, 2 ) : 0L;
				var maxCap = args.Count > 3 ? SBBuildKit.ReadRangeInt( args, 3, 0, SBBuildKit.MaxInteger ) : SBBuildKit.MaxInteger;
				var scaled = baseLimit * multiplier;
				if ( !double.IsFinite( scaled ) || scaled >= (double)maxCap - bonus ) return SBBuildKit.IntVal( maxCap );
				if ( scaled + bonus <= 0.0 ) return SBBuildKit.IntVal( 0L );
				var total = (long)Math.Floor( scaled + 1e-9 ) + bonus;
				return SBBuildKit.IntVal( Math.Clamp( total, 0L, maxCap ) );
			}
			case "quota.fair_share":
			{
				var budget = SBBuildKit.ReadRangeInt( args, 0, 0, SBBuildKit.MaxInteger );
				var players = SBBuildKit.ReadRangeInt( args, 1, 1, SBBuildKit.MaxInteger );
				var minCap = args.Count > 2 ? SBBuildKit.ReadRangeInt( args, 2, 0, SBBuildKit.MaxInteger ) : 0L;
				var maxCap = args.Count > 3 ? SBBuildKit.ReadRangeInt( args, 3, 0, SBBuildKit.MaxInteger ) : budget;
				if ( minCap > maxCap ) throw new Exception( "Minimum cap cannot exceed maximum cap." );
				return SBBuildKit.IntVal( Math.Clamp( budget / players, minCap, maxCap ) );
			}
			case "quota.server_headroom":
			{
				var globalUsed = SBBuildKit.ReadRangeInt( args, 0, 0, SBBuildKit.MaxInteger );
				var globalLimit = SBBuildKit.ReadRangeInt( args, 1, 0, SBBuildKit.MaxInteger );
				var reserved = args.Count > 2 ? SBBuildKit.ReadRangeInt( args, 2, 0, SBBuildKit.MaxInteger ) : 0L;
				if ( reserved >= globalLimit ) return SBBuildKit.IntVal( 0L );
				var available = globalLimit - reserved;
				return SBBuildKit.IntVal( globalUsed >= available ? 0L : available - globalUsed );
			}
			case "quota.size_cost":
			{
				SBBuildKit.ReadBox( args[0], out var min, out var max );
				var unitVol = SBBuildKit.ReadPosNum( args, 1 );
				var minCost = args.Count > 2 ? SBBuildKit.ReadRangeInt( args, 2, 1, SBBuildKit.MaxInteger ) : 1L;
				var maxCost = args.Count > 3 ? SBBuildKit.ReadRangeInt( args, 3, 1, SBBuildKit.MaxInteger ) : 32L;
				if ( minCost > maxCost ) throw new Exception( "Minimum cost cannot exceed maximum cost." );
				var vol = (max.X - min.X) * (max.Y - min.Y) * (max.Z - min.Z);
				var ratio = vol / unitVol;
				if ( !double.IsFinite( ratio ) || ratio >= maxCost ) return SBBuildKit.IntVal( maxCost );
				var cost = (long)Math.Ceiling( ratio - 1e-9 );
				return SBBuildKit.IntVal( Math.Clamp( cost, minCost, maxCost ) );
			}
			case "quota.stack_budget":
			{
				var used = SBBuildKit.ReadRangeInt( args, 0, 0, SBBuildKit.MaxInteger );
				var limit = SBBuildKit.ReadRangeInt( args, 1, 0, SBBuildKit.MaxInteger );
				var requested = SBBuildKit.ReadRangeInt( args, 2, 0, SBBuildKit.MaxInteger );
				var cost = args.Count > 3 ? SBBuildKit.ReadRangeInt( args, 3, 1, SBBuildKit.MaxInteger ) : 1L;
				if ( used >= limit ) return SBBuildKit.IntVal( 0L );
				var affordable = (limit - used) / cost;
				return SBBuildKit.IntVal( Math.Min( requested, affordable ) );
			}
			case "quota.cooldown_wait":
			{
				var lastTime = SBBuildKit.ReadNum( args, 0 );
				var now = SBBuildKit.ReadNum( args, 1 );
				var interval = SBBuildKit.ReadNonnegNum( args, 2 );
				if ( now < lastTime ) return SBBuildKit.NumVal( interval );
				var elapsed = now - lastTime;
				return SBBuildKit.NumVal( elapsed >= interval ? 0.0 : interval - elapsed );
			}
			case "quota.burst_tokens":
			{
				var tokens = SBBuildKit.ReadNonnegNum( args, 0 );
				var lastTime = SBBuildKit.ReadNum( args, 1 );
				var now = SBBuildKit.ReadNum( args, 2 );
				var rate = SBBuildKit.ReadNonnegNum( args, 3 );
				var capacity = SBBuildKit.ReadNonnegNum( args, 4 );
				var clamped = Math.Min( tokens, capacity );
				var dt = now > lastTime ? now - lastTime : 0.0;
				var added = dt * rate;
				if ( !double.IsFinite( added ) || clamped + added >= capacity ) return SBBuildKit.NumVal( capacity );
				return SBBuildKit.NumVal( clamped + added );
			}
			case "quota.evict_count":
			{
				var globalUsed = SBBuildKit.ReadRangeInt( args, 0, 0, SBBuildKit.MaxInteger );
				var targetUsed = SBBuildKit.ReadRangeInt( args, 1, 0, SBBuildKit.MaxInteger );
				var batchLimit = args.Count > 2 ? SBBuildKit.ReadRangeInt( args, 2, 0, SBBuildKit.MaxInteger ) : SBBuildKit.MaxInteger;
				var excess = globalUsed > targetUsed ? globalUsed - targetUsed : 0L;
				return SBBuildKit.IntVal( Math.Min( excess, batchLimit ) );
			}
		}
		throw new Exception( "Unknown quota operation." );
	}
}
