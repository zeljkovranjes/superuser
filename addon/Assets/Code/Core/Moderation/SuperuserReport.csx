/// <summary>A player's report about another player, for staff. Times are UTC Unix seconds.</summary>
public sealed class SuperuserReport
{
	public string Id { get; private set; }
	public string Reporter { get; private set; }
	public string Target { get; private set; }
	public string Text { get; private set; }
	public long Created { get; private set; }
	public SuperuserReportState State { get; private set; }
	public string Category { get; private set; }
	public string ClaimedBy { get; private set; } = "";
	public long Claimed { get; private set; }
	public string Resolution { get; private set; } = "";

	/// <summary>Staff Steam ID (or the console) that closed it; empty while open.</summary>
	public string ClosedBy { get; private set; }
	public long Closed { get; private set; }

	public SuperuserReport( string id, string reporter, string target, string text, long created )
	{
		Id = id;
		Reporter = reporter;
		Target = target;
		Text = text;
		Category = CategoryFor( text );
		Created = created;
		State = SuperuserReportState.Open;
		ClosedBy = "";
	}

	public bool IsOpen => State == SuperuserReportState.Open;

	// /report takes free text. Categories are search hints only, never evidence or grounds for a punishment.
	static string CategoryFor( string text )
	{
		var words = (text ?? "").ToLowerInvariant();
		if ( words.Contains( "cheat" ) || words.Contains( "aimbot" ) || words.Contains( "wallhack" ) || words.Contains( "hacking" ) ) return "Cheating";
		if ( words.Contains( "rdm" ) || words.Contains( "random deathmatch" ) || words.Contains( "random kill" ) ) return "RDM";
		if ( words.Contains( "harass" ) || words.Contains( "slur" ) || words.Contains( "racis" ) || words.Contains( "threat" ) || words.Contains( "mic spam" ) ) return "Harassment";
		if ( words.Contains( "prop " ) || words.Contains( "props" ) || words.Contains( "propkill" ) || words.Contains( "propblock" ) || words.Contains( "propspam" ) ) return "Prop Abuse";
		return "Other";
	}

	public bool Matches( string view, string category )
	{
		if ( category != "" && Category != category ) return false;
		if ( view == "resolved" ) return !IsOpen;
		if ( view == "claimed" ) return IsOpen && ClaimedBy != "";
		if ( view == "unclaimed" ) return IsOpen && ClaimedBy == "";
		return (view == "" || view == "open") && IsOpen;
	}

	public void Claim( string staff, long now )
	{
		if ( !IsOpen || ClaimedBy != "" ) throw new Exception( "Only unclaimed, open reports can be claimed." );
		if ( staff != SuperuserRankResolver.Console && !SuperuserSteamId.IsValid( staff ) ) throw new Exception( "Invalid staff member." );
		if ( now <= 0 || now > SuperuserUtc.MaximumSeconds ) throw new Exception( "The claim time is out of range." );
		ClaimedBy = staff;
		Claimed = Math.Max( Created, now );
	}

	/// <summary>The first characters of the id, shown to players and staff.</summary>
	public string ShortId => Id.Length > SuperuserModerationRecord.ShortIdLength ? Id.Substring( 0, SuperuserModerationRecord.ShortIdLength ) : Id;

	/// <summary>Null when well formed, else what is wrong.</summary>
	public string Problem()
	{
		if ( !SuperuserModerationRecord.IsId( Id ) ) return "The report id is missing or malformed.";
		if ( !SuperuserSteamId.IsValid( Reporter ) || !SuperuserSteamId.IsValid( Target ) ) return "Reporter and target must be valid Steam IDs.";
		if ( Reporter == Target ) return "Players can't report themselves.";
		if ( !SuperuserModerationRecord.IsReason( Text ) ) return $"Say what happened in 1-{SuperuserModerationRecord.MaximumReasonLength} characters.";
		if ( Created <= 0 || Created > SuperuserUtc.MaximumSeconds ) return "The report time is out of range.";
		if ( IsOpen ) return Closed == 0 && ClosedBy == "" ? null : "An open report can't have been closed by anyone.";
		if ( ClosedBy != SuperuserRankResolver.Console && !SuperuserSteamId.IsValid( ClosedBy ) ) return "Whoever closed it isn't a valid Steam ID.";
		return Closed >= Created && Closed <= SuperuserUtc.MaximumSeconds ? null : "The closing time is out of range.";
	}

	/// <summary>
	/// Marks it handled or dismissed; a clock that stepped back can't put the close before the report. Throws when it
	/// is already closed, the state is Open, or the staff member is invalid.
	/// </summary>
	public void Close( string staff, SuperuserReportState state, long now, string resolution )
	{
		if ( !IsOpen || state == SuperuserReportState.Open ) throw new Exception( "Only an open report can be closed, as handled or dismissed." );
		if ( staff != SuperuserRankResolver.Console && !SuperuserSteamId.IsValid( staff ) ) throw new Exception( "Whoever closes it must be a valid Steam ID or the console." );
		if ( resolution != "" && !SuperuserModerationRecord.IsReason( resolution ) ) throw new Exception( "Invalid resolution note." );
		State = state;
		Resolution = resolution;
		ClosedBy = staff;
		Closed = Math.Max( now, Math.Max( Created, Claimed ) );
	}
}
