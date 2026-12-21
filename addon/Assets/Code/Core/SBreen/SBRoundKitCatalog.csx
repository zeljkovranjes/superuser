/// <summary>Stateless round, team balance, ballot and tournament helpers over scalars and text.pack rows. No economy, rank or timers.</summary>
public static class SBRoundKitCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 12, "round.match_winner", "score_a:int score_b:int target:int win_by?:int", "int", "Return 1 if A won, 2 if B won, or 0 if live. Requires nonnegative scores, positive target and win_by (default 1)." );
		SBCatalog.Pure( 12, "round.match_point", "score_a:int score_b:int target:int win_by?:int", "int", "Return 1 if A wins on the next point, 2 if B does, 3 if both do (decider), or 0 if neither or already decided." );
		SBCatalog.Pure( 12, "round.overtime_period", "round:int regulation:int ot_length:int", "int", "One-based overtime period for a one-based round, or 0 during regulation. Positive regulation and overtime lengths." );
		SBCatalog.Pure( 12, "round.overtime_round", "round:int regulation:int ot_length:int", "int", "One-based round within the current overtime period, or 0 during regulation. Positive regulation and overtime lengths." );
		SBCatalog.Pure( 12, "round.side_swapped", "round:int half_rounds:int ot_half?:int", "bool", "True when starting sides are swapped for a one-based round. Regulation swaps after half_rounds; overtime alternates every ot_half (default half_rounds)." );
		SBCatalog.Pure( 12, "round.mercy_triggered", "round:int leader:int trailer:int min_round:int lead:int", "bool", "True when a one-based round reaches min_round and leader minus trailer is at least positive lead." );
		SBCatalog.Pure( 12, "round.role_count", "players:int ratio:number min_players:int cap:int", "int", "Special-role slots for players: 0 below min_players or zero cap, else floor(players * ratio) clamped to 1..min(cap, players)." );
		SBCatalog.Pure( 12, "round.ready_to_start", "players:int min_players:int ready:int quorum:number", "bool", "True when players >= positive min_players and ready meets ceil(players * quorum). Quorum in 0..1." );
		SBCatalog.Pure( 12, "round.handicap", "leader_score:number trailer_score:number step:number max_bonus:number", "number", "Nonnegative catch-up bonus from score deficit times step, capped at max_bonus. Zero when not trailing." );
		SBCatalog.Pure( 12, "round.eligible_maps", "pool:string recent:string cooldown:int", "string", "Filter a text.pack map pool excluding maps in the last cooldown (0..32) entries of recent (oldest first)." );
		SBCatalog.Pure( 12, "round.next_rotation", "pool:string current:string blocked?:string", "string", "Next map after current in a nonempty text.pack pool, skipping optional packed blocked maps. Empty if all blocked." );
		SBCatalog.Pure( 12, "round.rotate_pick", "pool:string recent:string cooldown:int seed:int index:int", "string", "Deterministically pick a map from nonempty pool avoiding the last cooldown (0..32) of recent, falling back to oldest played." );
		SBCatalog.Pure( 12, "round.fair_order", "items:string seed:int", "string", "Deterministically shuffle up to 32 text.pack items from seed, preserving every item." );

		SBCatalog.Pure( 12, "teams.best_join", "counts:string cap?:int", "int", "Zero-based index of the smallest team in a nonempty packed count row below optional positive cap, or -1 if all are full." );
		SBCatalog.Pure( 12, "teams.join_allowed", "counts:string team_index:int max_diff:int cap?:int", "bool", "True if joining team_index stays within optional positive cap and at most max_diff ahead of the smallest other team." );
		SBCatalog.Pure( 12, "teams.imbalance", "counts:string", "int", "Player count spread (max minus min) across a nonempty text.pack row of nonnegative team counts." );
		SBCatalog.Pure( 12, "teams.needs_balance", "counts:string max_diff:int min_players?:int", "bool", "True when total players reaches min_players (default 2) and team spread exceeds nonnegative max_diff." );
		SBCatalog.Pure( 12, "teams.swap_count", "counts:string max_diff:int", "int", "Minimum single-player moves to bring every team in counts within max_diff of the smallest team." );
		SBCatalog.Pure( 12, "teams.balance_move", "counts:string max_diff:int", "string", "Packed [from, to] zero-based team indices when spread exceeds max_diff, or empty text when balanced." );
		SBCatalog.Pure( 12, "teams.even_sizes", "players:int team_count:int", "string", "Packed target sizes splitting nonnegative players across 1..32 teams, giving remainder slots to front teams." );
		SBCatalog.Pure( 12, "teams.snake_draft", "ratings:string team_count:int", "string", "Assign 1..32 rated players to 2..32 teams by descending snake draft, returning packed zero-based team indices." );
		SBCatalog.Pure( 12, "teams.greedy_split", "ratings:string team_count:int", "string", "Size-balanced greedy skill split of 1..32 ratings across 2..32 teams, returning packed zero-based team indices." );
		SBCatalog.Pure( 12, "teams.team_totals", "ratings:string assignments:string team_count:int", "string", "Sum packed ratings into 1..32 teams by equal-length packed team assignments, returning packed team totals." );
		SBCatalog.Pure( 12, "teams.team_counts", "assignments:string team_count:int", "string", "Count members in each of 1..32 teams from packed zero-based assignments." );
		SBCatalog.Pure( 12, "teams.best_swap", "ratings:string assignments:string", "string", "Packed [i, j] player indices whose cross-team swap strictly minimizes populated team rating spread, or empty if none improves it." );
		SBCatalog.Pure( 12, "teams.auto_pick", "totals:string counts:string rating:number max_diff:int cap?:int", "int", "Zero-based team for a joining player of rating that obeys join_allowed and minimizes resulting rating spread, or -1." );

		SBCatalog.Pure( 12, "ballot.quorum_met", "cast:int eligible:int min_ratio:number min_votes?:int", "bool", "True when cast <= eligible meets min_votes (default 1) and ceil(eligible * min_ratio) for min_ratio in 0..1." );
		SBCatalog.Pure( 12, "ballot.passed", "yes:int no:int threshold:number tie_passes?:bool", "bool", "True when yes+no > 0 and yes fraction reaches threshold in (0,1]. Exact ties fail unless tie_passes is true." );
		SBCatalog.Pure( 12, "ballot.rtv_needed", "players:int ratio:number", "int", "Votes needed to trigger Rock the Vote: 0 for zero players, else ceil(players * ratio) clamped to 1..players for ratio in (0,1]." );
		SBCatalog.Pure( 12, "ballot.plurality", "counts:string", "int", "Zero-based index of the unique positive leader in packed vote counts, or -1 on a tie or zero votes." );
		SBCatalog.Pure( 12, "ballot.tied_leaders", "counts:string", "string", "Packed zero-based indices tied at the positive maximum in vote counts, or empty text if no votes." );
		SBCatalog.Pure( 12, "ballot.break_tie", "counts:string seed:int", "int", "Deterministically pick one zero-based index from positive maximum leaders in counts using seed, or -1 if no votes." );
		SBCatalog.Pure( 12, "ballot.top_k", "counts:string k:int", "string", "Packed zero-based indices of the top 1..N options sorted by count descending (ties: lower index)." );
		SBCatalog.Pure( 12, "ballot.margin", "counts:string", "number", "Lead of highest over second-highest vote count in a nonempty packed row (returns top count for one option, 0 on tie)." );
		SBCatalog.Pure( 12, "ballot.runoff_needed", "counts:string min_share:number", "bool", "True when total votes > 0 and the leader is tied or below min_share in (0,1] of cast votes." );
		SBCatalog.Pure( 12, "ballot.weighted_tally", "choices:string weights:string option_count:int", "string", "Sum nonnegative weights per option (0..option_count-1, -1 abstain) across equal-length packed rows into 1..32 totals." );
		SBCatalog.Pure( 12, "ballot.borda", "ballots:string option_count:int", "string", "Borda scores over packed comma-separated ranked ballots for 2..32 options. Rank r awards option_count - 1 - r points." );
		SBCatalog.Pure( 12, "ballot.irv_winner", "ballots:string option_count:int", "int", "Instant-runoff winner across packed comma-separated ranked ballots for 2..32 options, or -1 if empty or unbreakable tie." );
		SBCatalog.Pure( 12, "ballot.approval", "ballots:string option_count:int", "string", "Approval counts over packed comma-separated distinct option sets for 1..32 options." );

		SBCatalog.Pure( 12, "bracket.size", "entrants:int", "int", "Smallest power of two at least entrants for 2..32 entrants." );
		SBCatalog.Pure( 12, "bracket.rounds", "entrants:int", "int", "Single-elimination round count (1..5) for 2..32 entrants." );
		SBCatalog.Pure( 12, "bracket.matches", "entrants:int format:string", "int", "Match count for 2..32 entrants: single (N-1), double (2N-2 without reset), or round_robin (N*(N-1)/2)." );
		SBCatalog.Pure( 12, "bracket.seed_order", "size:int", "string", "Standard folded one-based bracket seed order as a packed row for power-of-two size 2, 4, 8, 16 or 32." );
		SBCatalog.Pure( 12, "bracket.seed_matchup", "entrants:int match:int", "string", "Packed [seed_a, seed_b] one-based seeds (0 for bye) for zero-based round-one match of 2..32 entrants." );
		SBCatalog.Pure( 12, "bracket.advance_target", "entrants:int round:int match:int", "string", "Packed [next_round, next_match, slot] for a single-elimination match winner, or empty text from the final." );
		SBCatalog.Pure( 12, "bracket.double_elim_drop", "entrants:int round:int match:int", "string", "Packed [lb_round, lb_match, slot] in the lower bracket for a winners-bracket loser, or empty text for 2 entrants." );
		SBCatalog.Pure( 12, "bracket.round_robin_pair", "entrants:int round:int table:int", "string", "Berger circle-method packed [a, b] one-based entrants (0 for bye) at zero-based round and table for 2..32 entrants." );
		SBCatalog.Pure( 12, "bracket.swiss_pairings", "scores:string played:string", "string", "Deterministic Swiss pairings for 2..32 even entrants from packed scores and comma-separated opponent histories, returning packed 'a,b' pairs." );
		SBCatalog.Pure( 12, "bracket.standings_order", "wins:string diff:string tiebreak?:string", "string", "Packed zero-based entrant indices sorted by wins, diff and optional tiebreak descending (ties: lower index)." );
		SBCatalog.Pure( 12, "bracket.buchholz", "scores:string opponents:string", "string", "Sum each entrant's opponents' scores from packed scores and packed comma-separated opponent lists (1..32 entrants)." );
	}
}
