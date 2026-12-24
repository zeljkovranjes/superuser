/// <summary>
/// One command, activity event or anticheat finding. Evidence is fetched separately, never carried by a log page.
/// </summary>
// Named differently from its file on purpose. Superuser 1.x had the class SuperuserMenuLogEntry in UI/Menu, and some
// installs still have that old file. The same class name in two files keeps every addon on that machine from loading, so no
// class may keep its name when it moves to another file.
public sealed class SuperuserLogLine
{
	public string Kind { get; set; } = "";

	/// <summary>Unique within its log (an audit entry's request id).</summary>
	public string Id { get; set; } = "";

	/// <summary>When it happened (UTC ticks).</summary>
	public long AtTicks { get; set; }

	/// <summary>Host only. First snapshot containing this event, or zero for loaded history.</summary>
	public long Arrival { get; set; }

	/// <summary>Who did it: Steam ID ("" for the server console) and name.</summary>
	public string ActorSteamId { get; set; } = "";
	public string ActorName { get; set; } = "";

	/// <summary>Who or what it was done to: a player's Steam ID and name, or only a name for a thing ("models/crate.vmdl").</summary>
	public string TargetSteamId { get; set; } = "";
	public string TargetName { get; set; } = "";

	/// <summary>Current rank titles at page load, not historical claims. Empty without profile access.</summary>
	public string ActorRank { get; set; } = "";
	public string TargetRank { get; set; } = "";

	/// <summary>The network's log: the name of the server it happened on; "" for this server's own logs.</summary>
	public string Origin { get; set; } = "";

	/// <summary>Audit: the command's key ("ban"); events: "".</summary>
	public string Command { get; set; } = "";

	/// <summary>Audit: the command's arguments as logged ("1d ban evasion"); events: what happened ("killed with the pistol").</summary>
	public string Text { get; set; } = "";

	/// <summary>
	/// Audit: how it ended, one of success, nochange, invalid, denied, notfound, unsupported, cancelled, failed,
	/// conflict, storage; "" while unknown (only the intent was written: it may or may not have happened). Events: "".
	/// </summary>
	public string Outcome { get; set; } = "";

	/// <summary>Audit: the reply its caller got; may be "".</summary>
	public string Message { get; set; } = "";

	public string ClipId { get; set; } = "";
	public string ArchiveId { get; set; } = "";
	public string ArchiveCommand { get; set; } = "";
	/// <summary>Host-only join key for a successful automated ban. Not a time or reason match.</summary>
	public string BanId { get; set; } = "";
	public string Review { get; set; } = "";
	public string Note { get; set; } = "";
	public string Reviewer { get; set; } = "";

	/// <summary>For repeats: the newest row's id, total across pages, and this row's zero-based position.</summary>
	public string GroupId { get; set; } = "";
	public int GroupCount { get; set; } = 1;
	public int GroupIndex { get; set; }

	/// <summary>Host only. Keep the original for matching secondary targets, never sent to the client.</summary>
	public SuperuserAuditEntry MultiTarget { get; private set; }

	/// <summary>A line of the network's log.</summary>
	public static SuperuserLogLine Network( SUNetEntry entry, string origin )
	{
		var row = new SuperuserLogLine();
		row.Kind = "network";
		row.Id = entry.Id;
		row.AtTicks = SuperuserUtc.ToDateTime( entry.Created ).Ticks;
		row.ActorSteamId = SuperuserSteamId.IsValid( entry.Actor ) ? entry.Actor : "";
		row.ActorName = entry.ActorName;
		row.TargetSteamId = entry.SteamId;
		row.Command = entry.Action;
		row.Text = entry.Summary;
		row.Outcome = "success";
		row.Origin = origin;
		return row;
	}

	/// <summary>Project an audit once as it enters the retained index. Target names stay live.</summary>
	public static SuperuserLogLine Audit( SuperuserAuditEntry entry, int target )
	{
		var row = new SuperuserLogLine();
		row.Kind = "audit";
		row.Id = entry.Id;
		row.AtTicks = SuperuserUtc.ToDateTime( entry.Time ).Ticks;
		row.ActorSteamId = entry.Actor == SuperuserRankResolver.Console ? "" : entry.Actor;
		row.ActorName = entry.ActorName;
		row.TargetSteamId = entry.TargetCount == 0 ? "" : entry.TargetAt( target );
		row.Command = entry.Command;
		row.Text = entry.Arguments;
		row.Outcome = entry.Outcome;
		row.Message = entry.Message;
		if ( entry.TargetCount > 1 ) row.MultiTarget = entry;
		return row;
	}
}
