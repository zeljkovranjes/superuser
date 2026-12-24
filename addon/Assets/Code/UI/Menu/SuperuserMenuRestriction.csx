/// <summary>
/// One visible ban or gag. Edit history, revocation details and evidence identifiers are fetched on inspection only.
/// </summary>
public sealed class SuperuserMenuRestriction
{
	/// <summary>The moderation record's id: unique and stable while it lasts.</summary>
	public string Id { get; set; } = "";

	/// <summary>The short punishment ID shown to staff and players (first 8 characters of Id).</summary>
	public string ShortId { get; set; } = "";

	/// <summary>"ban" or "gag".</summary>
	public string Kind { get; set; } = "ban";

	/// <summary>The restricted player's Steam ID and last known name ("" when never seen).</summary>
	public string SteamId { get; set; } = "";
	public string Name { get; set; } = "";

	/// <summary>Why, as the player was told.</summary>
	public string Reason { get; set; } = "";

	/// <summary>Who issued it: their Steam ID ("" for the server console) and name ("Server" for the console).</summary>
	public string ActorSteamId { get; set; } = "";
	public string ActorName { get; set; } = "";

	/// <summary>When it was made, and when it ends (UTC ticks; 0: permanent).</summary>
	public long CreatedTicks { get; set; }
	public long ExpiresTicks { get; set; }

	/// <summary>Whether the ban also bans the player's network address.</summary>
	public bool Ip { get; set; }

	/// <summary>Whether it was made by the warning policy (not owned by any one staff member).</summary>
	public bool Policy { get; set; }

	public string State { get; set; } = "";
	public bool CanLift { get; set; }
	public bool CanEdit { get; set; }
	public long RevokedTicks { get; set; }
	public string RevokedBy { get; set; } = "";
	public string RevokeReason { get; set; } = "";
	/// <summary>The linked server it came from, "" for this server's own.</summary>
	public string Origin { get; set; } = "";
	public bool Anticheat { get; set; }
	public string ClipId { get; set; } = "";
	public long BlockedTicks { get; set; }
	public string BlockedId { get; set; } = "";

	public string Player => Name == "" ? SuperuserLocale.Text( "Unknown player" ) : Name;
	public string Issuer => ActorName != "" ? ActorName : ActorSteamId != "" ? ActorSteamId : SuperuserLocale.Text( "Server" );
	public string TypeName => SuperuserLocale.Text( Kind == "gag" ? "Gag" : Ip ? "IP ban" : "Ban" );
	public string Source => Origin != "" ? Origin : Anticheat ? "CAnticheat" : SuperuserLocale.Text( Policy ? "Warning policy" : ActorSteamId == "" ? "Server" : "Manual" );
	public string Tone => State == "revoked" ? "ok" : State == "expired" ? "muted" : ExpiresTicks == 0 ? "error" : "warn";

	public string Status( long now )
	{
		if ( State == "revoked" ) return SuperuserLocale.Text( Kind == "gag" ? "Ungagged" : "Unbanned" );
		if ( State == "expired" || (ExpiresTicks > 0 && ExpiresTicks <= now) ) return SuperuserLocale.Text( "Expired" );
		if ( ExpiresTicks == 0 ) return SuperuserLocale.Text( "Permanent" );
		return SuperuserPlayersText.Left( ExpiresTicks, now ).Substring( 3 );
	}

	/// <summary>Changes made to this restriction after it was issued, oldest first.</summary>
	public List<SuperuserMenuEdit> Edits { get; set; } = new List<SuperuserMenuEdit>();
}
