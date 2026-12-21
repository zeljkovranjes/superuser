/// <summary>Stateless round, team balance, ballot and tournament helpers over pure scalars and text.pack rows.</summary>
public static class SBRoundKit
{
	const long Prime = 2147483647L;
	const long MaxWhole = (long)SuperuserArgumentParser.MaximumMagnitude;

	public static SBValue Call( string name, List<SBValue> args )
	{
		if ( args is null ) throw new Exception( "Missing arguments." );
		switch ( name )
		{
			case "round.match_winner": return MatchWinner( args, false );
			case "round.match_point": return MatchWinner( args, true );
			case "round.overtime_period": return Overtime( args, true );
			case "round.overtime_round": return Overtime( args, false );
			case "round.side_swapped": return SideSwapped( args );
			case "round.mercy_triggered": return MercyTriggered( args );
			case "round.role_count": return RoleCount( args );
			case "round.ready_to_start": return ReadyToStart( args );
			case "round.handicap": return Handicap( args );
			case "round.eligible_maps": return EligibleMaps( args );
			case "round.next_rotation": return NextRotation( args );
			case "round.rotate_pick": return RotatePick( args );
			case "round.fair_order": return FairOrder( args );

			case "teams.best_join": return BestJoin( args );
			case "teams.join_allowed": return JoinAllowed( args );
			case "teams.imbalance": return TeamImbalance( args );
			case "teams.needs_balance": return NeedsBalance( args );
			case "teams.swap_count": return SwapCount( args );
			case "teams.balance_move": return BalanceMove( args );
			case "teams.even_sizes": return EvenSizes( args );
			case "teams.snake_draft": return SnakeDraft( args );
			case "teams.greedy_split": return GreedySplit( args );
			case "teams.team_totals": return TeamTotals( args );
			case "teams.team_counts": return TeamCounts( args );
			case "teams.best_swap": return BestSwap( args );
			case "teams.auto_pick": return AutoPick( args );

			case "ballot.quorum_met": return QuorumMet( args );
			case "ballot.passed": return BallotPassed( args );
			case "ballot.rtv_needed": return RtvNeeded( args );
			case "ballot.plurality": return Plurality( args );
			case "ballot.tied_leaders": return TiedLeaders( args );
			case "ballot.break_tie": return BreakTie( args );
			case "ballot.top_k": return TopK( args );
			case "ballot.margin": return BallotMargin( args );
			case "ballot.runoff_needed": return RunoffNeeded( args );
			case "ballot.weighted_tally": return WeightedTally( args );
			case "ballot.borda": return Borda( args );
			case "ballot.irv_winner": return IrvWinner( args );
			case "ballot.approval": return Approval( args );

			case "bracket.size": return SBDataValue.Int( BracketSize( BoundedInt( args, 0, 2, SBVm.MaximumItems ) ) );
			case "bracket.rounds": return SBDataValue.Int( BracketRounds( BoundedInt( args, 0, 2, SBVm.MaximumItems ) ) );
			case "bracket.matches": return BracketMatches( args );
			case "bracket.seed_order": return SeedOrderOp( args );
			case "bracket.seed_matchup": return SeedMatchup( args );
			case "bracket.advance_target": return AdvanceTarget( args );
			case "bracket.double_elim_drop": return DoubleElimDrop( args );
			case "bracket.round_robin_pair": return RoundRobinPair( args );
			case "bracket.swiss_pairings": return SwissPairings( args );
			case "bracket.standings_order": return StandingsOrder( args );
			case "bracket.buchholz": return Buchholz( args );
		}
		throw new Exception( "Unknown RoundKit operation." );
	}

	static SBValue Arg( List<SBValue> args, int index )
	{
		if ( index < 0 || index >= args.Count ) throw new Exception( "Missing argument." );
		return args[index];
	}

	static bool InRange( double value ) => double.IsFinite( value ) && Math.Abs( value ) <= SuperuserArgumentParser.MaximumMagnitude;

	static double Checked( double value )
	{
		if ( !InRange( value ) ) throw new Exception( "RoundKit value out of range." );
		return value;
	}

	static long Whole( List<SBValue> args, int index )
	{
		var v = Arg( args, index );
		if ( v.Kind != "int" || v.Text.Length > 19 || !SuperuserArgumentParser.IsInteger( v.Text ) )
			throw new Exception( "Expected an integer." );
		var n = SuperuserArgumentParser.ReadInteger( v.Text );
		if ( Math.Abs( n ) > MaxWhole ) throw new Exception( "Integer argument out of range." );
		return n;
	}

	static long MinWhole( List<SBValue> args, int index, long min )
	{
		var n = Whole( args, index );
		if ( n < min ) throw new Exception( "Integer argument below minimum." );
		return n;
	}

	static int BoundedInt( List<SBValue> args, int index, int min, int max )
	{
		var n = Whole( args, index );
		if ( n < min || n > max ) throw new Exception( "Integer argument out of range." );
		return (int)n;
	}

	static double Num( List<SBValue> args, int index )
	{
		var v = Arg( args, index );
		if ( !SBChecker.Number( v.Kind ) || !SuperuserArgumentParser.IsNumber( v.Text ) || (v.Kind == "int" && !SuperuserArgumentParser.IsInteger( v.Text )) )
			throw new Exception( "Expected a number." );
		return Checked( SuperuserArgumentParser.ReadNumber( v.Text ) );
	}

	static double NonNegativeNum( List<SBValue> args, int index )
	{
		var n = Num( args, index );
		if ( n < 0 ) throw new Exception( "Expected a nonnegative number." );
		return n;
	}

	static double UnitNum( List<SBValue> args, int index, bool allowZero )
	{
		var n = Num( args, index );
		if ( (allowZero ? n < 0 : n <= 0) || n > 1 ) throw new Exception( "Expected a ratio in range." );
		return n;
	}

	static bool Flag( List<SBValue> args, int index )
	{
		var v = Arg( args, index );
		if ( v.Kind != "bool" || (v.Text != "true" && v.Text != "false") ) throw new Exception( "Expected a boolean." );
		return v.Text == "true";
	}

	static string Text( List<SBValue> args, int index )
	{
		var v = Arg( args, index );
		if ( !SBChecker.Text( v.Kind ) || !SBDatasets.ValidText( v.Text ) ) throw new Exception( "Expected valid text within 4096 characters." );
		return v.Text;
	}

	static List<string> PackText( List<SBValue> args, int index, int minCount )
	{
		var fields = SBDatasets.Unpack( Text( args, index ), SBVm.MaximumText );
		if ( fields is null || fields.Count < minCount ) throw new Exception( "Expected a valid text.pack row." );
		return fields;
	}

	static List<double> PackNumbers( List<SBValue> args, int index, int minCount, bool nonNegative )
	{
		var fields = SBDatasets.Unpack( Text( args, index ), 32 );
		if ( fields is null || fields.Count < minCount ) throw new Exception( "Expected a valid numeric text.pack row." );
		var result = new List<double>( fields.Count );
		for ( var i = 0; i < fields.Count; i++ )
		{
			var field = fields[i];
			if ( !SuperuserArgumentParser.IsNumber( field ) ) throw new Exception( "Expected plain numbers in packed row." );
			var value = Checked( SuperuserArgumentParser.ReadNumber( field ) );
			if ( nonNegative && value < 0 ) throw new Exception( "Expected nonnegative numbers in packed row." );
			result.Add( value );
		}
		return result;
	}

	static List<long> PackInts( List<SBValue> args, int index, int minCount, long minVal, long maxVal )
	{
		var fields = SBDatasets.Unpack( Text( args, index ), 32 );
		if ( fields is null || fields.Count < minCount ) throw new Exception( "Expected a valid integer text.pack row." );
		var result = new List<long>( fields.Count );
		for ( var i = 0; i < fields.Count; i++ )
		{
			var field = fields[i];
			if ( field.Length == 0 || field.Length > 19 || !SuperuserArgumentParser.IsInteger( field ) )
				throw new Exception( "Expected whole integers in packed row." );
			var value = SuperuserArgumentParser.ReadInteger( field );
			if ( Math.Abs( value ) > MaxWhole || value < minVal || value > maxVal )
				throw new Exception( "Packed integer out of range." );
			result.Add( value );
		}
		return result;
	}

	static string PackWholeList( List<long> values )
	{
		var items = new List<string>( values.Count );
		for ( var i = 0; i < values.Count; i++ ) items.Add( SuperuserArgumentParser.Whole( values[i] ) );
		return SBDatasets.Pack( items );
	}

	static string PackIntList( List<int> values )
	{
		var items = new List<string>( values.Count );
		for ( var i = 0; i < values.Count; i++ ) items.Add( SuperuserArgumentParser.Whole( values[i] ) );
		return SBDatasets.Pack( items );
	}

	static string PackNumberList( List<double> values )
	{
		var items = new List<string>( values.Count );
		for ( var i = 0; i < values.Count; i++ ) items.Add( SuperuserArgumentParser.Format( Checked( values[i] ) ) );
		return SBDatasets.Pack( items );
	}

	static long Mix( long key, long n )
	{
		var h = ((key % Prime) * 48271L + (n % Prime) + 19937L) % Prime;
		if ( h < 0 ) h += Prime;
		h = ((h ^ (h >> 16)) * 73244475L) % Prime;
		h = ((h ^ (h >> 16)) * 73244475L) % Prime;
		return (h ^ (h >> 16)) % Prime;
	}

	static long CeilRatio( long count, double ratio )
	{
		if ( count == 0 || ratio == 0 ) return 0;
		var raw = count * ratio;
		var tol = Math.Max( 1e-12, raw * 1e-12 );
		var needed = (long)Math.Ceiling( raw - tol );
		return needed < 0 ? 0 : needed > count ? count : needed;
	}

	static List<int> ParseIndexList( string text, int maxExclusive, int forbidSelf, bool allowDuplicates )
	{
		var result = new List<int>();
		if ( text.Length == 0 ) return result;
		var seen = allowDuplicates ? null : new bool[maxExclusive];
		var cursor = 0;
		while ( cursor < text.Length )
		{
			var start = cursor;
			var value = 0;
			while ( cursor < text.Length && text[cursor] >= '0' && text[cursor] <= '9' )
			{
				if ( cursor - start >= 2 ) throw new Exception( "Invalid candidate index in list." );
				value = value * 10 + (text[cursor] - '0');
				cursor++;
			}
			var len = cursor - start;
			if ( len == 0 || (len > 1 && text[start] == '0') || value < 0 || value >= maxExclusive || value == forbidSelf )
				throw new Exception( "Invalid candidate index in list." );
			if ( seen is not null )
			{
				if ( seen[value] ) throw new Exception( "Duplicate index in list." );
				seen[value] = true;
			}
			result.Add( value );
			if ( cursor == text.Length ) break;
			if ( text[cursor] != ',' || cursor == text.Length - 1 ) throw new Exception( "Malformed comma-separated index list." );
			cursor++;
		}
		return result;
	}

	// ---- round.* ----

	static int ResolveMatchWinner( long a, long b, long target, long winBy )
	{
		if ( a >= target && a - b >= winBy ) return 1;
		if ( b >= target && b - a >= winBy ) return 2;
		return 0;
	}

	static SBValue MatchWinner( List<SBValue> args, bool matchPoint )
	{
		var a = MinWhole( args, 0, 0 );
		var b = MinWhole( args, 1, 0 );
		var target = MinWhole( args, 2, 1 );
		var winBy = args.Count > 3 ? MinWhole( args, 3, 1 ) : 1L;
		var winner = ResolveMatchWinner( a, b, target, winBy );
		if ( !matchPoint ) return SBDataValue.Int( winner );
		if ( winner != 0 ) return SBDataValue.Int( 0 );
		var aNext = a + 1 >= target && (a + 1) - b >= winBy;
		var bNext = b + 1 >= target && (b + 1) - a >= winBy;
		return SBDataValue.Int( aNext && bNext ? 3 : aNext ? 1 : bNext ? 2 : 0 );
	}

	static SBValue Overtime( List<SBValue> args, bool period )
	{
		var round = MinWhole( args, 0, 1 );
		var reg = MinWhole( args, 1, 1 );
		var otLen = MinWhole( args, 2, 1 );
		if ( round <= reg ) return SBDataValue.Int( 0 );
		var offset = round - reg - 1;
		return SBDataValue.Int( period ? 1 + offset / otLen : 1 + offset % otLen );
	}

	static SBValue SideSwapped( List<SBValue> args )
	{
		var round = MinWhole( args, 0, 1 );
		var half = MinWhole( args, 1, 1 );
		var otHalf = args.Count > 2 ? MinWhole( args, 2, 1 ) : half;
		var regTotal = 2 * half;
		if ( round <= half ) return SBDataValue.Bool( false );
		if ( round <= regTotal ) return SBDataValue.Bool( true );
		var otIdx = (round - regTotal - 1) / otHalf;
		return SBDataValue.Bool( (otIdx % 2) == 1 );
	}

	static SBValue MercyTriggered( List<SBValue> args )
	{
		var round = MinWhole( args, 0, 1 );
		var leader = MinWhole( args, 1, 0 );
		var trailer = MinWhole( args, 2, 0 );
		if ( leader < trailer ) throw new Exception( "Leader score cannot be below trailer score." );
		var minRound = MinWhole( args, 3, 1 );
		var lead = MinWhole( args, 4, 1 );
		return SBDataValue.Bool( round >= minRound && leader - trailer >= lead );
	}

	static SBValue RoleCount( List<SBValue> args )
	{
		var players = MinWhole( args, 0, 0 );
		var ratio = UnitNum( args, 1, true );
		var minPlayers = MinWhole( args, 2, 0 );
		var cap = MinWhole( args, 3, 0 );
		if ( players == 0 || players < minPlayers || cap == 0 ) return SBDataValue.Int( 0 );
		var raw = (long)Math.Floor( players * ratio );
		var upper = Math.Min( cap, players );
		return SBDataValue.Int( Math.Clamp( raw, 1L, upper ) );
	}

	static SBValue ReadyToStart( List<SBValue> args )
	{
		var players = MinWhole( args, 0, 0 );
		var minPlayers = MinWhole( args, 1, 1 );
		var ready = MinWhole( args, 2, 0 );
		if ( ready > players ) throw new Exception( "Ready count cannot exceed total players." );
		var quorum = UnitNum( args, 3, true );
		if ( players < minPlayers ) return SBDataValue.Bool( false );
		return SBDataValue.Bool( ready >= CeilRatio( players, quorum ) );
	}

	static SBValue Handicap( List<SBValue> args )
	{
		var leader = Num( args, 0 );
		var trailer = Num( args, 1 );
		var step = NonNegativeNum( args, 2 );
		var maxBonus = NonNegativeNum( args, 3 );
		if ( leader <= trailer || step == 0 || maxBonus == 0 ) return SBDataValue.Number( 0 );
		var raw = (leader - trailer) * step;
		var bonus = !double.IsFinite( raw ) || raw > maxBonus ? maxBonus : raw;
		return SBDataValue.Number( Checked( bonus ) );
	}

	static HashSet<string> CooldownSet( List<string> recent, int cooldown )
	{
		var blocked = new HashSet<string>();
		var start = Math.Max( 0, recent.Count - cooldown );
		for ( var i = start; i < recent.Count; i++ ) blocked.Add( recent[i] );
		return blocked;
	}

	static SBValue EligibleMaps( List<SBValue> args )
	{
		var pool = PackText( args, 0, 0 );
		var recent = PackText( args, 1, 0 );
		var cooldown = BoundedInt( args, 2, 0, SBVm.MaximumItems );
		var blocked = CooldownSet( recent, cooldown );
		var eligible = new List<string>( pool.Count );
		for ( var i = 0; i < pool.Count; i++ )
			if ( !blocked.Contains( pool[i] ) ) eligible.Add( pool[i] );
		return SBDataValue.Text( SBDatasets.Pack( eligible ) );
	}

	static SBValue NextRotation( List<SBValue> args )
	{
		var pool = PackText( args, 0, 1 );
		var current = Text( args, 1 );
		var blocked = new HashSet<string>();
		if ( args.Count > 2 )
		{
			var list = PackText( args, 2, 0 );
			for ( var i = 0; i < list.Count; i++ ) blocked.Add( list[i] );
		}
		var start = 0;
		if ( current != "" )
		{
			var found = pool.IndexOf( current );
			if ( found >= 0 ) start = (found + 1) % pool.Count;
		}
		for ( var step = 0; step < pool.Count; step++ )
		{
			var candidate = pool[(start + step) % pool.Count];
			if ( !blocked.Contains( candidate ) ) return SBDataValue.Text( candidate );
		}
		return SBDataValue.Text( "" );
	}

	static SBValue RotatePick( List<SBValue> args )
	{
		var pool = PackText( args, 0, 1 );
		var recent = PackText( args, 1, 0 );
		var cooldown = BoundedInt( args, 2, 0, SBVm.MaximumItems );
		var seed = Whole( args, 3 );
		var index = Whole( args, 4 );
		var blocked = CooldownSet( recent, cooldown );
		var candidates = new List<string>( pool.Count );
		for ( var i = 0; i < pool.Count; i++ )
			if ( !blocked.Contains( pool[i] ) ) candidates.Add( pool[i] );
		if ( candidates.Count == 0 )
		{
			var oldestAge = recent.Count;
			var ages = new int[pool.Count];
			for ( var i = 0; i < pool.Count; i++ )
			{
				var last = recent.LastIndexOf( pool[i] );
				ages[i] = last;
				if ( last < oldestAge ) oldestAge = last;
			}
			for ( var i = 0; i < pool.Count; i++ )
				if ( ages[i] == oldestAge ) candidates.Add( pool[i] );
		}
		var pick = (int)(Mix( seed, index ) % candidates.Count);
		return SBDataValue.Text( candidates[pick] );
	}

	static SBValue FairOrder( List<SBValue> args )
	{
		var items = PackText( args, 0, 0 );
		var seed = Whole( args, 1 );
		for ( var i = items.Count - 1; i > 0; i-- )
		{
			var j = (int)(Mix( seed, i ) % (i + 1));
			var tmp = items[i];
			items[i] = items[j];
			items[j] = tmp;
		}
		return SBDataValue.Text( SBDatasets.Pack( items ) );
	}

	// ---- teams.* ----

	static SBValue BestJoin( List<SBValue> args )
	{
		var counts = PackInts( args, 0, 1, 0, MaxWhole );
		var hasCap = args.Count > 1;
		var cap = hasCap ? MinWhole( args, 1, 1 ) : 0L;
		var bestIdx = -1;
		var bestCount = 0L;
		for ( var i = 0; i < counts.Count; i++ )
		{
			if ( hasCap && counts[i] >= cap ) continue;
			if ( bestIdx < 0 || counts[i] < bestCount )
			{
				bestIdx = i;
				bestCount = counts[i];
			}
		}
		return SBDataValue.Int( bestIdx );
	}

	static bool CanJoinTeam( List<long> counts, int idx, long maxDiff, bool hasCap, long cap )
	{
		if ( hasCap && counts[idx] >= cap ) return false;
		if ( counts.Count == 1 ) return true;
		var minOther = MaxWhole + 1L;
		for ( var i = 0; i < counts.Count; i++ )
			if ( i != idx && counts[i] < minOther ) minOther = counts[i];
		return (counts[idx] + 1) - minOther <= maxDiff;
	}

	static SBValue JoinAllowed( List<SBValue> args )
	{
		var counts = PackInts( args, 0, 1, 0, MaxWhole );
		var idx = BoundedInt( args, 1, 0, counts.Count - 1 );
		var maxDiff = MinWhole( args, 2, 0 );
		var hasCap = args.Count > 3;
		var cap = hasCap ? MinWhole( args, 3, 1 ) : 0L;
		return SBDataValue.Bool( CanJoinTeam( counts, idx, maxDiff, hasCap, cap ) );
	}

	static SBValue TeamImbalance( List<SBValue> args )
	{
		var counts = PackInts( args, 0, 1, 0, MaxWhole );
		var min = counts[0];
		var max = counts[0];
		for ( var i = 1; i < counts.Count; i++ )
		{
			if ( counts[i] < min ) min = counts[i];
			if ( counts[i] > max ) max = counts[i];
		}
		return SBDataValue.Int( max - min );
	}

	static SBValue NeedsBalance( List<SBValue> args )
	{
		var counts = PackInts( args, 0, 1, 0, MaxWhole );
		var maxDiff = MinWhole( args, 1, 0 );
		var minPlayers = args.Count > 2 ? MinWhole( args, 2, 1 ) : 2L;
		var min = counts[0];
		var max = counts[0];
		var total = 0L;
		for ( var i = 0; i < counts.Count; i++ )
		{
			if ( counts[i] < min ) min = counts[i];
			if ( counts[i] > max ) max = counts[i];
			total += counts[i];
		}
		return SBDataValue.Bool( total >= minPlayers && max - min > maxDiff );
	}

	static long MovesForFloor( List<long> counts, long low, long maxDiff )
	{
		var high = low + maxDiff;
		var deficits = 0L;
		var excess = 0L;
		for ( var i = 0; i < counts.Count; i++ )
		{
			if ( counts[i] < low ) deficits += low - counts[i];
			else if ( counts[i] > high ) excess += counts[i] - high;
		}
		return deficits >= excess ? deficits : excess;
	}

	static SBValue SwapCount( List<SBValue> args )
	{
		var counts = PackInts( args, 0, 1, 0, MaxWhole );
		var maxDiff = MinWhole( args, 1, 0 );
		var k = counts.Count;
		if ( k == 1 ) return SBDataValue.Int( 0 );
		var total = 0L;
		for ( var i = 0; i < k; i++ ) total += counts[i];
		var ceilAvg = (total + k - 1) / k;
		var minL = Math.Max( 0L, ceilAvg - maxDiff );
		var maxL = total / k;
		if ( minL > maxL ) return SBDataValue.Int( -1 );
		var lo = minL;
		var hi = maxL;
		while ( lo < hi )
		{
			var mid = lo + (hi - lo) / 2;
			var high = mid + maxDiff;
			var deficits = 0L;
			var excess = 0L;
			for ( var i = 0; i < k; i++ )
			{
				if ( counts[i] < mid ) deficits += mid - counts[i];
				else if ( counts[i] > high ) excess += counts[i] - high;
			}
			if ( deficits >= excess ) hi = mid;
			else lo = mid + 1;
		}
		var best = MovesForFloor( counts, lo, maxDiff );
		if ( lo > minL )
		{
			var prev = MovesForFloor( counts, lo - 1, maxDiff );
			if ( prev < best ) best = prev;
		}
		return SBDataValue.Int( best );
	}

	static SBValue BalanceMove( List<SBValue> args )
	{
		var counts = PackInts( args, 0, 1, 0, MaxWhole );
		var maxDiff = MinWhole( args, 1, 0 );
		if ( counts.Count < 2 ) return SBDataValue.Text( "" );
		var minIdx = 0;
		var maxIdx = 0;
		for ( var i = 1; i < counts.Count; i++ )
		{
			if ( counts[i] < counts[minIdx] ) minIdx = i;
			if ( counts[i] > counts[maxIdx] ) maxIdx = i;
		}
		if ( counts[maxIdx] - counts[minIdx] <= maxDiff ) return SBDataValue.Text( "" );
		var pair = new List<int>( 2 ) { maxIdx, minIdx };
		return SBDataValue.Text( PackIntList( pair ) );
	}

	static SBValue EvenSizes( List<SBValue> args )
	{
		var players = MinWhole( args, 0, 0 );
		var teamCount = BoundedInt( args, 1, 1, SBVm.MaximumItems );
		var q = players / teamCount;
		var rem = players % teamCount;
		var sizes = new List<long>( teamCount );
		for ( var i = 0; i < teamCount; i++ ) sizes.Add( i < rem ? q + 1 : q );
		return SBDataValue.Text( PackWholeList( sizes ) );
	}

	static List<int> SortedOrderDesc( List<double> values )
	{
		var order = new List<int>( values.Count );
		for ( var i = 0; i < values.Count; i++ ) order.Add( i );
		order.Sort( ( a, b ) =>
		{
			if ( values[a] != values[b] ) return values[b].CompareTo( values[a] );
			return a.CompareTo( b );
		} );
		return order;
	}

	static SBValue SnakeDraft( List<SBValue> args )
	{
		var ratings = PackNumbers( args, 0, 1, false );
		var teamCount = BoundedInt( args, 1, 2, SBVm.MaximumItems );
		var order = SortedOrderDesc( ratings );
		var assignments = new int[ratings.Count];
		for ( var r = 0; r < order.Count; r++ )
		{
			var cycle = r / teamCount;
			var pos = r % teamCount;
			assignments[order[r]] = (cycle % 2 == 0) ? pos : (teamCount - 1 - pos);
		}
		var result = new List<int>( assignments.Length );
		for ( var i = 0; i < assignments.Length; i++ ) result.Add( assignments[i] );
		return SBDataValue.Text( PackIntList( result ) );
	}

	static SBValue GreedySplit( List<SBValue> args )
	{
		var ratings = PackNumbers( args, 0, 1, false );
		var teamCount = BoundedInt( args, 1, 2, SBVm.MaximumItems );
		var n = ratings.Count;
		var q = n / teamCount;
		var rem = n % teamCount;
		var fullExtra = 0;
		var order = SortedOrderDesc( ratings );
		var sums = new double[teamCount];
		var counts = new int[teamCount];
		var assignments = new int[n];
		for ( var r = 0; r < n; r++ )
		{
			var bestTeam = -1;
			for ( var t = 0; t < teamCount; t++ )
			{
				if ( !(counts[t] < q || (counts[t] == q && fullExtra < rem)) ) continue;
				if ( bestTeam < 0 || sums[t] < sums[bestTeam]
					|| (sums[t] == sums[bestTeam] && counts[t] < counts[bestTeam]) )
					bestTeam = t;
			}
			var player = order[r];
			assignments[player] = bestTeam;
			sums[bestTeam] = Checked( sums[bestTeam] + ratings[player] );
			counts[bestTeam]++;
			if ( counts[bestTeam] == q + 1 ) fullExtra++;
		}
		var result = new List<int>( n );
		for ( var i = 0; i < n; i++ ) result.Add( assignments[i] );
		return SBDataValue.Text( PackIntList( result ) );
	}

	static SBValue TeamTotals( List<SBValue> args )
	{
		var ratings = PackNumbers( args, 0, 0, false );
		var teamCount = BoundedInt( args, 2, 1, SBVm.MaximumItems );
		var assignments = PackInts( args, 1, 0, 0, teamCount - 1 );
		if ( ratings.Count != assignments.Count ) throw new Exception( "Ratings and assignments must have the same length." );
		var totals = new List<double>( teamCount );
		for ( var t = 0; t < teamCount; t++ ) totals.Add( 0.0 );
		for ( var i = 0; i < ratings.Count; i++ )
		{
			var team = (int)assignments[i];
			totals[team] = Checked( totals[team] + ratings[i] );
		}
		return SBDataValue.Text( PackNumberList( totals ) );
	}

	static SBValue TeamCounts( List<SBValue> args )
	{
		var teamCount = BoundedInt( args, 1, 1, SBVm.MaximumItems );
		var assignments = PackInts( args, 0, 0, 0, teamCount - 1 );
		var counts = new List<int>( teamCount );
		for ( var t = 0; t < teamCount; t++ ) counts.Add( 0 );
		for ( var i = 0; i < assignments.Count; i++ ) counts[(int)assignments[i]]++;
		return SBDataValue.Text( PackIntList( counts ) );
	}

	static double SpreadOf( double[] totals, bool[] active, int count )
	{
		var min = 0.0;
		var max = 0.0;
		var any = false;
		for ( var t = 0; t < count; t++ )
		{
			if ( !active[t] ) continue;
			if ( !any ) { min = totals[t]; max = totals[t]; any = true; }
			else
			{
				if ( totals[t] < min ) min = totals[t];
				if ( totals[t] > max ) max = totals[t];
			}
		}
		return max - min;
	}

	static SBValue BestSwap( List<SBValue> args )
	{
		var ratings = PackNumbers( args, 0, 2, false );
		var assignments = PackInts( args, 1, 2, 0, SBVm.MaximumItems - 1 );
		if ( ratings.Count != assignments.Count ) throw new Exception( "Ratings and assignments must have the same length." );
		var maxTeam = 0;
		for ( var i = 0; i < assignments.Count; i++ )
			if ( assignments[i] > maxTeam ) maxTeam = (int)assignments[i];
		var teamLen = maxTeam + 1;
		var totals = new double[teamLen];
		var active = new bool[teamLen];
		var activeCount = 0;
		for ( var i = 0; i < ratings.Count; i++ )
		{
			var t = (int)assignments[i];
			if ( !active[t] ) { active[t] = true; activeCount++; }
			totals[t] = Checked( totals[t] + ratings[i] );
		}
		if ( activeCount < 2 ) return SBDataValue.Text( "" );
		var currentSpread = SpreadOf( totals, active, teamLen );
		var bestSpread = currentSpread;
		var bestI = -1;
		var bestJ = -1;
		for ( var i = 0; i < ratings.Count; i++ )
		{
			for ( var j = i + 1; j < ratings.Count; j++ )
			{
				var ti = (int)assignments[i];
				var tj = (int)assignments[j];
				if ( ti == tj ) continue;
				var delta = ratings[j] - ratings[i];
				if ( !InRange( totals[ti] + delta ) || !InRange( totals[tj] - delta ) ) continue;
				totals[ti] += delta;
				totals[tj] -= delta;
				var spread = SpreadOf( totals, active, teamLen );
				totals[ti] -= delta;
				totals[tj] += delta;
				if ( double.IsFinite( spread ) && spread < bestSpread - 1e-12 )
				{
					bestSpread = spread;
					bestI = i;
					bestJ = j;
				}
			}
		}
		if ( bestI < 0 ) return SBDataValue.Text( "" );
		return SBDataValue.Text( PackIntList( new List<int>( 2 ) { bestI, bestJ } ) );
	}

	static SBValue AutoPick( List<SBValue> args )
	{
		var totals = PackNumbers( args, 0, 1, false );
		var counts = PackInts( args, 1, 1, 0, MaxWhole );
		if ( totals.Count != counts.Count ) throw new Exception( "Totals and counts must have the same length." );
		var rating = Num( args, 2 );
		var maxDiff = MinWhole( args, 3, 0 );
		var hasCap = args.Count > 4;
		var cap = hasCap ? MinWhole( args, 4, 1 ) : 0L;
		var bestIdx = -1;
		var bestSpread = 0.0;
		for ( var t = 0; t < totals.Count; t++ )
		{
			if ( !CanJoinTeam( counts, t, maxDiff, hasCap, cap ) ) continue;
			var sim = totals[t] + rating;
			if ( !InRange( sim ) ) continue;
			var min = sim;
			var max = sim;
			for ( var j = 0; j < totals.Count; j++ )
			{
				if ( j == t ) continue;
				if ( totals[j] < min ) min = totals[j];
				if ( totals[j] > max ) max = totals[j];
			}
			var spread = max - min;
			if ( !double.IsFinite( spread ) ) continue;
			if ( bestIdx < 0 || spread < bestSpread - 1e-12
				|| (Math.Abs( spread - bestSpread ) <= 1e-12 && counts[t] < counts[bestIdx]) )
			{
				bestIdx = t;
				bestSpread = spread;
			}
		}
		return SBDataValue.Int( bestIdx );
	}

	// ---- ballot.* ----

	static SBValue QuorumMet( List<SBValue> args )
	{
		var cast = MinWhole( args, 0, 0 );
		var eligible = MinWhole( args, 1, 0 );
		if ( cast > eligible ) throw new Exception( "Cast votes cannot exceed eligible voters." );
		var minRatio = UnitNum( args, 2, true );
		var minVotes = args.Count > 3 ? MinWhole( args, 3, 0 ) : 1L;
		return SBDataValue.Bool( cast >= minVotes && cast >= CeilRatio( eligible, minRatio ) );
	}

	static SBValue BallotPassed( List<SBValue> args )
	{
		var yes = MinWhole( args, 0, 0 );
		var no = MinWhole( args, 1, 0 );
		var threshold = UnitNum( args, 2, false );
		var tiePasses = args.Count > 3 && Flag( args, 3 );
		var total = yes + no;
		if ( total == 0 ) return SBDataValue.Bool( false );
		if ( yes == no ) return SBDataValue.Bool( tiePasses && 0.5 >= threshold );
		return SBDataValue.Bool( (double)yes / total >= threshold );
	}

	static SBValue RtvNeeded( List<SBValue> args )
	{
		var players = MinWhole( args, 0, 0 );
		var ratio = UnitNum( args, 1, false );
		if ( players == 0 ) return SBDataValue.Int( 0 );
		var needed = CeilRatio( players, ratio );
		return SBDataValue.Int( Math.Clamp( needed, 1L, players ) );
	}

	static double MaxPositive( List<double> counts )
	{
		var max = 0.0;
		for ( var i = 0; i < counts.Count; i++ )
			if ( counts[i] > max ) max = counts[i];
		return max;
	}

	static SBValue Plurality( List<SBValue> args )
	{
		var counts = PackNumbers( args, 0, 1, true );
		var max = MaxPositive( counts );
		if ( max == 0 ) return SBDataValue.Int( -1 );
		var winner = -1;
		for ( var i = 0; i < counts.Count; i++ )
		{
			if ( counts[i] != max ) continue;
			if ( winner >= 0 ) return SBDataValue.Int( -1 );
			winner = i;
		}
		return SBDataValue.Int( winner );
	}

	static SBValue TiedLeaders( List<SBValue> args )
	{
		var counts = PackNumbers( args, 0, 1, true );
		var max = MaxPositive( counts );
		if ( max == 0 ) return SBDataValue.Text( "" );
		var leaders = new List<int>();
		for ( var i = 0; i < counts.Count; i++ )
			if ( counts[i] == max ) leaders.Add( i );
		return SBDataValue.Text( PackIntList( leaders ) );
	}

	static SBValue BreakTie( List<SBValue> args )
	{
		var counts = PackNumbers( args, 0, 1, true );
		var seed = Whole( args, 1 );
		var max = MaxPositive( counts );
		if ( max == 0 ) return SBDataValue.Int( -1 );
		var leaders = new List<int>();
		for ( var i = 0; i < counts.Count; i++ )
			if ( counts[i] == max ) leaders.Add( i );
		var pick = (int)(Mix( seed, leaders.Count ) % leaders.Count);
		return SBDataValue.Int( leaders[pick] );
	}

	static SBValue TopK( List<SBValue> args )
	{
		var counts = PackNumbers( args, 0, 1, true );
		var k = BoundedInt( args, 1, 1, counts.Count );
		var order = SortedOrderDesc( counts );
		var top = new List<int>( k );
		for ( var i = 0; i < k; i++ ) top.Add( order[i] );
		return SBDataValue.Text( PackIntList( top ) );
	}

	static SBValue BallotMargin( List<SBValue> args )
	{
		var counts = PackNumbers( args, 0, 1, true );
		if ( counts.Count == 1 ) return SBDataValue.Number( Checked( counts[0] ) );
		var top1 = 0.0;
		var top2 = 0.0;
		for ( var i = 0; i < counts.Count; i++ )
		{
			var v = counts[i];
			if ( v >= top1 ) { top2 = top1; top1 = v; }
			else if ( v > top2 ) top2 = v;
		}
		return SBDataValue.Number( Checked( top1 - top2 ) );
	}

	static SBValue RunoffNeeded( List<SBValue> args )
	{
		var counts = PackNumbers( args, 0, 1, true );
		var minShare = UnitNum( args, 1, false );
		var total = 0.0;
		var max = 0.0;
		var maxCount = 0;
		for ( var i = 0; i < counts.Count; i++ )
		{
			var v = counts[i];
			total = Checked( total + v );
			if ( v > max ) { max = v; maxCount = 1; }
			else if ( v == max ) maxCount++;
		}
		if ( total == 0 ) return SBDataValue.Bool( false );
		return SBDataValue.Bool( maxCount > 1 || (max / total) < minShare );
	}

	static SBValue WeightedTally( List<SBValue> args )
	{
		var optionCount = BoundedInt( args, 2, 1, SBVm.MaximumItems );
		var choices = PackInts( args, 0, 0, -1, optionCount - 1 );
		var weights = PackNumbers( args, 1, 0, true );
		if ( choices.Count != weights.Count ) throw new Exception( "Choices and weights must have the same length." );
		var totals = new List<double>( optionCount );
		for ( var i = 0; i < optionCount; i++ ) totals.Add( 0.0 );
		for ( var i = 0; i < choices.Count; i++ )
		{
			var choice = (int)choices[i];
			if ( choice >= 0 ) totals[choice] = Checked( totals[choice] + weights[i] );
		}
		return SBDataValue.Text( PackNumberList( totals ) );
	}

	static SBValue Borda( List<SBValue> args )
	{
		var optionCount = BoundedInt( args, 1, 2, SBVm.MaximumItems );
		var rawBallots = PackText( args, 0, 0 );
		var scores = new List<int>( optionCount );
		for ( var i = 0; i < optionCount; i++ ) scores.Add( 0 );
		for ( var b = 0; b < rawBallots.Count; b++ )
		{
			var prefs = ParseIndexList( rawBallots[b], optionCount, -1, false );
			for ( var r = 0; r < prefs.Count; r++ ) scores[prefs[r]] += optionCount - 1 - r;
		}
		return SBDataValue.Text( PackIntList( scores ) );
	}

	static SBValue IrvWinner( List<SBValue> args )
	{
		var optionCount = BoundedInt( args, 1, 2, SBVm.MaximumItems );
		var rawBallots = PackText( args, 0, 0 );
		if ( rawBallots.Count == 0 ) return SBDataValue.Int( -1 );
		var ballots = new List<List<int>>( rawBallots.Count );
		for ( var b = 0; b < rawBallots.Count; b++ )
			ballots.Add( ParseIndexList( rawBallots[b], optionCount, -1, false ) );
		var eliminated = new bool[optionCount];
		var votes = new int[optionCount];
		for ( var round = 0; round < optionCount; round++ )
		{
			for ( var c = 0; c < optionCount; c++ ) votes[c] = 0;
			var activeBallots = 0;
			for ( var b = 0; b < ballots.Count; b++ )
			{
				var prefs = ballots[b];
				for ( var r = 0; r < prefs.Count; r++ )
				{
					var cand = prefs[r];
					if ( !eliminated[cand] ) { votes[cand]++; activeBallots++; break; }
				}
			}
			if ( activeBallots == 0 ) return SBDataValue.Int( -1 );
			var maxVotes = -1;
			var leader = -1;
			var leaderCount = 0;
			var minVotes = activeBallots + 1;
			var zeroCount = 0;
			var activeCount = 0;
			for ( var c = 0; c < optionCount; c++ )
			{
				if ( eliminated[c] ) continue;
				activeCount++;
				if ( votes[c] == 0 ) zeroCount++;
				if ( votes[c] > maxVotes ) { maxVotes = votes[c]; leader = c; leaderCount = 1; }
				else if ( votes[c] == maxVotes ) leaderCount++;
				if ( votes[c] < minVotes ) minVotes = votes[c];
			}
			if ( leaderCount == 1 && maxVotes * 2 > activeBallots ) return SBDataValue.Int( leader );
			if ( minVotes == maxVotes || activeCount <= 1 ) return SBDataValue.Int( -1 );
			if ( zeroCount > 0 )
			{
				for ( var c = 0; c < optionCount; c++ )
					if ( !eliminated[c] && votes[c] == 0 ) eliminated[c] = true;
				continue;
			}
			for ( var c = optionCount - 1; c >= 0; c-- )
			{
				if ( !eliminated[c] && votes[c] == minVotes ) { eliminated[c] = true; break; }
			}
		}
		return SBDataValue.Int( -1 );
	}

	static SBValue Approval( List<SBValue> args )
	{
		var optionCount = BoundedInt( args, 1, 1, SBVm.MaximumItems );
		var rawBallots = PackText( args, 0, 0 );
		var counts = new List<int>( optionCount );
		for ( var i = 0; i < optionCount; i++ ) counts.Add( 0 );
		for ( var b = 0; b < rawBallots.Count; b++ )
		{
			var picks = ParseIndexList( rawBallots[b], optionCount, -1, false );
			for ( var p = 0; p < picks.Count; p++ ) counts[picks[p]]++;
		}
		return SBDataValue.Text( PackIntList( counts ) );
	}

	// ---- bracket.* ----

	static int BracketSize( int entrants )
	{
		var size = 2;
		while ( size < entrants ) size *= 2;
		return size;
	}

	static int BracketRounds( int entrants )
	{
		var size = 2;
		var rounds = 1;
		while ( size < entrants ) { size *= 2; rounds++; }
		return rounds;
	}

	static SBValue BracketMatches( List<SBValue> args )
	{
		var entrants = BoundedInt( args, 0, 2, SBVm.MaximumItems );
		var format = Text( args, 1 );
		if ( format == "single" ) return SBDataValue.Int( entrants - 1 );
		if ( format == "double" ) return SBDataValue.Int( 2 * entrants - 2 );
		if ( format == "round_robin" ) return SBDataValue.Int( entrants * (entrants - 1) / 2 );
		throw new Exception( "Format must be single, double or round_robin." );
	}

	static List<int> BuildSeedOrder( int size )
	{
		var seeds = new List<int>( size ) { 1 };
		while ( seeds.Count < size )
		{
			var nextSum = seeds.Count * 2 + 1;
			var expanded = new List<int>( seeds.Count * 2 );
			for ( var i = 0; i < seeds.Count; i++ )
			{
				var s = seeds[i];
				expanded.Add( s );
				expanded.Add( nextSum - s );
			}
			seeds = expanded;
		}
		return seeds;
	}

	static SBValue SeedOrderOp( List<SBValue> args )
	{
		var size = BoundedInt( args, 0, 2, SBVm.MaximumItems );
		if ( (size & (size - 1)) != 0 ) throw new Exception( "Bracket size must be a power of two (2, 4, 8, 16 or 32)." );
		return SBDataValue.Text( PackIntList( BuildSeedOrder( size ) ) );
	}

	static SBValue SeedMatchup( List<SBValue> args )
	{
		var entrants = BoundedInt( args, 0, 2, SBVm.MaximumItems );
		var size = BracketSize( entrants );
		var match = BoundedInt( args, 1, 0, size / 2 - 1 );
		var order = BuildSeedOrder( size );
		var a = order[2 * match];
		var b = order[2 * match + 1];
		var pair = new List<int>( 2 ) { a > entrants ? 0 : a, b > entrants ? 0 : b };
		return SBDataValue.Text( PackIntList( pair ) );
	}

	static SBValue AdvanceTarget( List<SBValue> args )
	{
		var entrants = BoundedInt( args, 0, 2, SBVm.MaximumItems );
		var rounds = BracketRounds( entrants );
		var size = 1 << rounds;
		var round = BoundedInt( args, 1, 0, rounds - 1 );
		var matchesInRound = size >> (round + 1);
		var match = BoundedInt( args, 2, 0, matchesInRound - 1 );
		if ( round == rounds - 1 ) return SBDataValue.Text( "" );
		return SBDataValue.Text( PackIntList( new List<int>( 3 ) { round + 1, match / 2, match % 2 } ) );
	}

	static SBValue DoubleElimDrop( List<SBValue> args )
	{
		var entrants = BoundedInt( args, 0, 2, SBVm.MaximumItems );
		var rounds = BracketRounds( entrants );
		var size = 1 << rounds;
		var round = BoundedInt( args, 1, 0, rounds - 1 );
		var matchesInRound = size >> (round + 1);
		var match = BoundedInt( args, 2, 0, matchesInRound - 1 );
		if ( rounds == 1 ) return SBDataValue.Text( "" );
		if ( round == 0 ) return SBDataValue.Text( PackIntList( new List<int>( 3 ) { 0, match / 2, match % 2 } ) );
		var lbRound = 2 * round - 1;
		var lbMatch = (round % 2 == 1) ? (matchesInRound - 1 - match) : match;
		return SBDataValue.Text( PackIntList( new List<int>( 3 ) { lbRound, lbMatch, 1 } ) );
	}

	static SBValue RoundRobinPair( List<SBValue> args )
	{
		var entrants = BoundedInt( args, 0, 2, SBVm.MaximumItems );
		var virtualN = (entrants % 2 == 0) ? entrants : entrants + 1;
		var totalRounds = virtualN - 1;
		var tables = virtualN / 2;
		var round = BoundedInt( args, 1, 0, totalRounds - 1 );
		var table = BoundedInt( args, 2, 0, tables - 1 );
		int a;
		int b;
		if ( table == 0 )
		{
			a = round;
			b = virtualN - 1;
		}
		else
		{
			a = (table + round) % (virtualN - 1);
			b = (virtualN - 1 - table + round) % (virtualN - 1);
		}
		var oneA = a + 1 > entrants ? 0 : a + 1;
		var oneB = b + 1 > entrants ? 0 : b + 1;
		var pair = oneA == 0 ? new List<int>( 2 ) { oneB, 0 } : new List<int>( 2 ) { oneA, oneB };
		return SBDataValue.Text( PackIntList( pair ) );
	}

	static SBValue SwissPairings( List<SBValue> args )
	{
		var scores = PackNumbers( args, 0, 2, false );
		var n = scores.Count;
		if ( n % 2 != 0 ) throw new Exception( "Swiss pairings require an even number of entrants." );
		var playedRows = PackText( args, 1, 2 );
		if ( playedRows.Count != n ) throw new Exception( "Scores and played histories must have the same length." );
		var hasPlayed = new bool[n * n];
		for ( var i = 0; i < n; i++ )
		{
			var opponents = ParseIndexList( playedRows[i], n, i, true );
			for ( var j = 0; j < opponents.Count; j++ )
			{
				var opp = opponents[j];
				hasPlayed[i * n + opp] = true;
				hasPlayed[opp * n + i] = true;
			}
		}
		var order = SortedOrderDesc( scores );
		var pairTotal = n / 2;
		var pairsA = new int[pairTotal];
		var pairsB = new int[pairTotal];
		var used = new bool[n];
		var firstArr = new int[pairTotal];
		var nextJ = new int[pairTotal];
		var chosenB = new int[pairTotal];
		var depth = 0;
		var budget = 256;
		var matched = false;
		firstArr[0] = 0;
		used[order[0]] = true;
		nextJ[0] = 1;
		chosenB[0] = -1;
		while ( depth >= 0 )
		{
			if ( chosenB[depth] >= 0 )
			{
				used[chosenB[depth]] = false;
				chosenB[depth] = -1;
			}
			var p1 = order[firstArr[depth]];
			var advanced = false;
			while ( nextJ[depth] < n )
			{
				var p2 = order[nextJ[depth]++];
				if ( used[p2] || hasPlayed[p1 * n + p2] ) continue;
				if ( budget <= 0 ) { depth = -1; break; }
				budget--;
				used[p2] = true;
				chosenB[depth] = p2;
				pairsA[depth] = p1;
				pairsB[depth] = p2;
				depth++;
				if ( depth == pairTotal ) { matched = true; depth = -1; advanced = true; break; }
				var nextFirst = -1;
				for ( var i = firstArr[depth - 1] + 1; i < n; i++ )
					if ( !used[order[i]] ) { nextFirst = i; break; }
				firstArr[depth] = nextFirst;
				used[order[nextFirst]] = true;
				nextJ[depth] = nextFirst + 1;
				chosenB[depth] = -1;
				advanced = true;
				break;
			}
			if ( !advanced && depth >= 0 )
			{
				used[p1] = false;
				depth--;
			}
		}
		if ( !matched )
		{
			for ( var i = 0; i < n; i++ ) used[i] = false;
			var idx = 0;
			for ( var i = 0; i < n; i++ )
			{
				var p1 = order[i];
				if ( used[p1] ) continue;
				used[p1] = true;
				var partner = -1;
				for ( var j = i + 1; j < n; j++ )
				{
					var p2 = order[j];
					if ( !used[p2] && !hasPlayed[p1 * n + p2] ) { partner = p2; break; }
				}
				if ( partner < 0 )
				{
					for ( var j = i + 1; j < n; j++ )
					{
						if ( !used[order[j]] ) { partner = order[j]; break; }
					}
				}
				used[partner] = true;
				pairsA[idx] = p1;
				pairsB[idx] = partner;
				idx++;
			}
		}
		var result = new List<string>( pairTotal );
		for ( var i = 0; i < pairTotal; i++ )
			result.Add( SuperuserArgumentParser.Whole( pairsA[i] ) + "," + SuperuserArgumentParser.Whole( pairsB[i] ) );
		return SBDataValue.Text( SBDatasets.Pack( result ) );
	}

	static SBValue StandingsOrder( List<SBValue> args )
	{
		var wins = PackNumbers( args, 0, 1, false );
		var diff = PackNumbers( args, 1, 1, false );
		if ( wins.Count != diff.Count ) throw new Exception( "Wins and diff rows must have the same length." );
		List<double> tiebreak = null;
		if ( args.Count > 2 )
		{
			tiebreak = PackNumbers( args, 2, 1, false );
			if ( tiebreak.Count != wins.Count ) throw new Exception( "Tiebreak row must match entrant count." );
		}
		var order = new List<int>( wins.Count );
		for ( var i = 0; i < wins.Count; i++ ) order.Add( i );
		order.Sort( ( a, b ) =>
		{
			if ( wins[a] != wins[b] ) return wins[b].CompareTo( wins[a] );
			if ( diff[a] != diff[b] ) return diff[b].CompareTo( diff[a] );
			if ( tiebreak is not null && tiebreak[a] != tiebreak[b] ) return tiebreak[b].CompareTo( tiebreak[a] );
			return a.CompareTo( b );
		} );
		return SBDataValue.Text( PackIntList( order ) );
	}

	static SBValue Buchholz( List<SBValue> args )
	{
		var scores = PackNumbers( args, 0, 1, false );
		var opponentsRows = PackText( args, 1, 1 );
		if ( scores.Count != opponentsRows.Count ) throw new Exception( "Scores and opponents rows must have the same length." );
		var totals = new List<double>( scores.Count );
		for ( var i = 0; i < scores.Count; i++ )
		{
			var opponents = ParseIndexList( opponentsRows[i], scores.Count, i, false );
			var sum = 0.0;
			for ( var j = 0; j < opponents.Count; j++ ) sum = Checked( sum + scores[opponents[j]] );
			totals.Add( sum );
		}
		return SBDataValue.Text( PackNumberList( totals ) );
	}
}
