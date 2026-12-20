/// <summary>One ticket. Wait stops at first staff response; claiming never closes the report.</summary>
public sealed class SuperuserMenuReport
{
	public string Id { get; set; } = "";
	public string ShortId { get; set; } = "";
	public string ReporterSteamId { get; set; } = "";
	public string ReporterName { get; set; } = "";
	public string TargetSteamId { get; set; } = "";
	public string TargetName { get; set; } = "";
	public bool StaffTarget { get; set; }
	public bool CanHandle { get; set; }
	public bool ReadOnlyStaff => StaffTarget && !CanHandle;
	public string Text { get; set; } = "";
	public long CreatedTicks { get; set; }
	public string Category { get; set; } = "";
	public long ClaimedTicks { get; set; }
	public string ClaimedBy { get; set; } = "";
	public long ClosedTicks { get; set; }
	public string ClosedBy { get; set; } = "";
	public bool Dismissed { get; set; }
	public string Resolution { get; set; } = "";

	public bool Open => ClosedTicks == 0;
	public bool Waiting => Open && ClaimedTicks == 0;
	public string Target => TargetName == "" ? TargetSteamId : TargetName;
	public string Reporter => ReporterName == "" ? ReporterSteamId : ReporterName;
	public string Status => SuperuserLocale.Text( Waiting ? "Open" : Open ? "Claimed" : Dismissed ? "Dismissed" : "Resolved" );
	public string Tone => Waiting ? "warn" : Open ? "info" : Dismissed ? "muted" : "ok";
	public string TagTone => Category == "Cheating" || Category == "RDM" ? "moderation" : Category == "Harassment" ? "permissions" : Category == "Prop Abuse" ? "config" : "";

	public long WaitSeconds( long now )
	{
		var end = ClaimedTicks > 0 ? ClaimedTicks : Open ? now : ClosedTicks;
		return Math.Max( 0L, (end - CreatedTicks) / 10000000L );
	}

	public string Urgency( long seconds )
	{
		if ( !Open ) return "";
		if ( Category == "Cheating" || (Waiting && seconds > 600) ) return "error";
		return Waiting && seconds > 300 ? "warn" : "info";
	}
}
