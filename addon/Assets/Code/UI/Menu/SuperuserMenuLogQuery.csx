/// <summary>
/// Which page of which log the Logs section asks for (<see cref="SuperuserMenuData.Log"/>). Filters are matched by
/// the host; "" matches everything. Plain data.
/// </summary>
public sealed class SuperuserMenuLogQuery
{
	/// <summary>Most characters a text filter keeps.</summary>
	public const int MostFilter = 64;

	/// <summary>"all" combines every permitted stream; single streams come from <see cref="SuperuserMenuData.LogKinds"/>.</summary>
	public string Kind { get; set; } = "audit";

	/// <summary>Free text across identities, commands, details and review metadata.</summary>
	public string Search { get; set; } = "";

	/// <summary>One exact Steam ID as actor or target.</summary>
	public string Player { get; set; } = "";

	/// <summary>"anticheat", "punishments", "admin", "failed", or "" for all.</summary>
	public string Category { get; set; } = "";

	/// <summary>An activity Action narrowed to its stream, without changing tabs or the time window.</summary>
	public string Stream { get; set; } = "";

	/// <summary>Count new events after a snapshot, or fetch a page through that snapshot.</summary>
	public long Since { get; set; }
	public long Through { get; set; }

	/// <summary>With Kind "all", 30 seconds on either side of these UTC ticks. Zero turns the window off.</summary>
	public long AroundTicks { get; set; }

	/// <summary>Open groups change visible page boundaries, so they are part of the page cache key.</summary>
	public List<string> Expanded { get; private set; } = new List<string>();

	/// <summary>A command's key ("ban") or a check id.</summary>
	public string Command { get; set; } = "";

	/// <summary>The actor's Steam ID, or part of their name (any case).</summary>
	public string Actor { get; set; } = "";

	/// <summary>The target's Steam ID, or part of their name (any case).</summary>
	public string Target { get; set; } = "";

	/// <summary>
	/// Audit only: "success", "nochange", "refused" (invalid, denied, notfound, unsupported, cancelled, conflict),
	/// "failed" (failed, storage) or "unknown" (no outcome written).
	/// </summary>
	public string Outcome { get; set; } = "";

	/// <summary>The page, from 0 (newest first, <see cref="SuperuserMenuLogPage.PageSize"/> entries a page).</summary>
	public int Page { get; set; }

	/// <summary>The outcome filter an audit outcome falls under (see <see cref="Outcome"/>): "" (unknown) is "unknown", never "success".</summary>
	public static string OutcomeGroup( string outcome ) => SuperuserLogFilter.OutcomeGroup( outcome );

	public void CopyFrom( SuperuserMenuLogQuery query )
	{
		Kind = query.Kind ?? "";
		Search = query.Search ?? "";
		Player = query.Player ?? "";
		Category = query.Category ?? "";
		Stream = query.Stream ?? "";
		Since = query.Since;
		Through = query.Through;
		AroundTicks = query.AroundTicks;
		Command = query.Command ?? "";
		Actor = query.Actor ?? "";
		Target = query.Target ?? "";
		Outcome = query.Outcome ?? "";
		Page = Math.Max( 0, query.Page );
		Expanded.Clear();
		Expanded.AddRange( query.Expanded );
	}

	/// <summary>Whether <paramref name="other"/> asks for exactly the same page.</summary>
	public bool Same( SuperuserMenuLogQuery other )
		=> other is not null && other.Kind == Kind && other.Command == Command && other.Actor == Actor && other.Target == Target
			&& other.Outcome == Outcome && other.Page == Page && other.Search == Search && other.Player == Player
			&& other.Category == Category && other.Stream == Stream && other.AroundTicks == AroundTicks
			&& other.Since == Since && other.Through == Through && SameGroups( other );

	bool SameGroups( SuperuserMenuLogQuery other )
	{
		if ( Expanded.Count != other.Expanded.Count ) return false;
		foreach ( var key in Expanded ) if ( !other.Expanded.Contains( key ) ) return false;
		return true;
	}
}
