/// <summary>The audit log as stored on the host, for the Logs section's retention and export controls (owners). Plain data.</summary>
public sealed class SuperuserMenuAuditStore
{
	/// <summary>Days of logs kept, including public chat.</summary>
	public int RetentionDays { get; set; } = SuperuserAuditFormat.KeptDays;

	/// <summary>The range the host accepts.</summary>
	public int MinimumDays { get; set; } = SuperuserAuditFormat.MinimumKeptDays;
	public int MaximumDays { get; set; } = SuperuserAuditFormat.MaximumKeptDays;

	/// <summary>The oldest entry kept (UTC ticks; 0: none).</summary>
	public long OldestTicks { get; set; }

	/// <summary>Size of the kept audit files, in bytes.</summary>
	public long Bytes { get; set; }

	/// <summary>Folder of the last successful export on the host; "" for none yet.</summary>
	public string LastExport { get; set; } = "";

	/// <summary>When that export completed (UTC ticks; 0 if unknown).</summary>
	public long LastExportTicks { get; set; }

	/// <summary>Files written by that export; 0 if unknown.</summary>
	public int LastExportFiles { get; set; }

	/// <summary>Whether the host is currently writing an export.</summary>
	public bool Exporting { get; set; }
}
