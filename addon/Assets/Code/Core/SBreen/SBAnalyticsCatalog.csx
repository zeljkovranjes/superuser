/// <summary>Stateless analytics. Rows are text.pack strings of 1–32 plain VM decimals; only samples.valid accepts bad or empty rows.</summary>
public static class SBAnalyticsCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 6, "samples.valid", "row:string", "bool", "True for a text.pack row of 1–32 plain VM decimals (up to 32 characters each). Other analytics calls reject empty or malformed rows." );
		SBCatalog.Pure( 6, "samples.sum", "row:string", "number", "Total of a nonempty numeric text.pack row. Rejects out-of-range totals." );
		SBCatalog.Pure( 6, "samples.mean", "row:string", "number", "Arithmetic mean of a nonempty numeric text.pack row." );
		SBCatalog.Pure( 6, "samples.min", "row:string", "number", "Smallest sample in a nonempty numeric text.pack row." );
		SBCatalog.Pure( 6, "samples.max", "row:string", "number", "Largest sample in a nonempty numeric text.pack row." );
		SBCatalog.Pure( 6, "samples.percentile", "row:string percent:number", "number", "Interpolated percentile of a nonempty numeric text.pack row, from 0 (min) through 50 (median) to 100 (max)." );
		SBCatalog.Pure( 6, "samples.percentile_rank", "row:string value:number", "number", "Percentage of a nonempty numeric text.pack row below the value, counting ties as half." );
		SBCatalog.Pure( 6, "samples.trimmed_mean", "row:string trim:int", "number", "Mean after dropping trim samples from each end of a sorted numeric text.pack row. Require trim >= 0 and at least one survivor." );
		SBCatalog.Pure( 6, "samples.weighted_mean", "row:string weights:string", "number", "Weighted mean of two equal nonempty numeric text.pack rows. Weights must be nonnegative with a positive sum." );
		SBCatalog.Pure( 6, "samples.deviation", "row:string", "number", "Sample standard deviation (n-1 denominator). Requires at least two text.pack numbers." );
		SBCatalog.Pure( 6, "samples.mad", "row:string", "number", "Median absolute deviation from the median of a nonempty numeric text.pack row, without scaling." );
		SBCatalog.Pure( 6, "samples.z_score", "row:string value:number", "number", "Signed distance from the mean in sample standard deviations. Requires a nonconstant numeric text.pack row." );
		SBCatalog.Pure( 6, "samples.outlier", "row:string value:number", "bool", "True strictly outside Q1 minus 1.5 IQR to Q3 plus 1.5 IQR. Requires at least four text.pack numbers." );
		SBCatalog.Pure( 6, "samples.rms", "row:string", "number", "Root mean square of a nonempty numeric text.pack row, for signal strength or error magnitude." );
		SBCatalog.Pure( 6, "samples.rmse", "observed:string predicted:string", "number", "Root mean square error between equal nonempty numeric text.pack rows, paired by index." );
		SBCatalog.Pure( 6, "samples.correlation", "first:string second:string", "number", "Pearson correlation from -1 to 1 for equal-length, nonconstant numeric text.pack rows paired by index." );

		SBCatalog.Pure( 6, "series.trailing_mean", "row:string window:int", "number", "Average of the newest window samples in a numeric text.pack row, oldest first. Window must be 1 to row length." );
		SBCatalog.Pure( 6, "series.ema", "row:string alpha:number", "number", "Exponential moving average of a nonempty numeric text.pack row, seeded by the oldest sample. New sample weight in (0,1]." );
		SBCatalog.Pure( 6, "series.slope", "row:string", "number", "Least-squares trend per interval of two or more equally spaced text.pack numbers, oldest first." );
		SBCatalog.Pure( 6, "series.forecast", "row:string steps:int", "number", "Linear trend estimate 1–32 intervals beyond the newest sample. Requires two or more equally spaced text.pack numbers, oldest first." );
		SBCatalog.Pure( 6, "series.jitter", "row:string", "number", "Mean absolute change between consecutive samples, e.g. ping measurements. Requires two or more text.pack numbers." );
		SBCatalog.Pure( 6, "series.drawdown", "row:string", "number", "Largest absolute drop from an earlier peak in a nonempty numeric text.pack row, oldest first. Zero if no drop." );
		SBCatalog.Pure( 6, "series.streak", "row:string minimum:number", "int", "Consecutive most recent samples at or above minimum in a nonempty numeric text.pack row, oldest first. Zero if latest is below." );
		SBCatalog.Pure( 6, "series.longest_streak", "row:string minimum:number", "int", "Longest run at or above minimum in a nonempty numeric text.pack row. Zero if no sample qualifies." );
		SBCatalog.Pure( 6, "series.crossings", "row:string threshold:number", "int", "Count transitions between below threshold and at or above it, either way, in a nonempty numeric text.pack row." );
		SBCatalog.Pure( 6, "series.sessions", "times:string idle:number", "int", "Count sessions in a nonempty text.pack row of nondecreasing timestamps. A gap at least idle starts a new session; idle must be positive." );
		SBCatalog.Pure( 6, "series.integral", "row:string interval:number", "number", "Trapezoidal total from two or more text.pack rate samples at a positive fixed interval in matching units." );

		SBCatalog.Pure( 6, "probability.binomial", "chance:number trials:int hits:int", "number", "Chance of exactly hits successes in 0–32 independent trials. Chance in [0,1], hits in 0 to trials." );
		SBCatalog.Pure( 6, "probability.at_least", "chance:number trials:int hits:int", "number", "Chance of hits or more successes in 0–32 independent trials. Chance in [0,1], hits in 0 to trials." );
		SBCatalog.Pure( 6, "probability.draw_chance", "pool:int targets:int draws:int", "number", "Chance of finding at least one target without replacement. Positive pool, 0 to pool targets and up to 32 draws within the pool." );
		SBCatalog.Pure( 6, "probability.any", "chances:string", "number", "Chance of one or more independent events in a nonempty text.pack row of individual probabilities in [0,1]." );
		SBCatalog.Pure( 6, "probability.bayes", "prior:number sensitivity:number false_positive:number", "number", "Probability given a positive signal. All inputs in [0,1]; rejects an impossible positive signal." );
		SBCatalog.Pure( 6, "probability.poisson", "expected:number events:int", "number", "Chance of exactly 0–32 events in a Poisson interval with nonnegative expected count." );
		SBCatalog.Pure( 6, "probability.wilson_lower", "successes:int total:int", "number", "Lower bound of a 95% Wilson interval (z=1.96) for a success rate. Positive total; successes in 0 to total." );
		SBCatalog.Pure( 6, "probability.entropy", "weights:string", "number", "Shannon diversity in bits for a text.pack row of nonnegative counts or weights. Requires positive total weight." );

		SBCatalog.Pure( 6, "rating.elo_expected", "player:number opponent:number", "number", "Expected match score in [0,1] from two Elo ratings on the 400-point scale. Equal ratings give 0.5." );
		SBCatalog.Pure( 6, "rating.elo_update", "player:number opponent:number score:number k:number", "number", "New 400-scale Elo rating after a score in [0,1] (draw 0.5) with positive K. Does not store ratings." );
		SBCatalog.Pure( 6, "rating.adjusted_mean", "mean:number count:int prior:number strength:number", "number", "Blend an observed mean with a prior worth strength votes. Positive strength; count zero returns the prior, negative counts fail." );
		SBCatalog.Pure( 6, "rating.head_to_head", "first:string second:string", "number", "First side's win fraction across paired scores in equal nonempty numeric text.pack rows. Higher wins; ties count half." );
		SBCatalog.Pure( 6, "rating.retention", "before:string after:string minimum:number", "number", "Fraction meeting minimum again among players who met it before. Pair equal numeric text.pack rows by player; rejects an empty starting cohort." );
		SBCatalog.Pure( 6, "rating.conversion_z", "successes:int total:int control_successes:int control_total:int", "number", "Two-proportion pooled z-score versus control. Positive totals, successes in 0 to total. Zero when all succeed or all fail." );
		SBCatalog.Pure( 6, "rating.effect_size", "first:string second:string", "number", "Cohen's d: first minus second mean in pooled standard deviations. Two or more text.pack numbers per group; rejects zero pooled spread." );
	}
}
