/// <summary>The command lines the Bans section asks the host to run: lifting a restriction, and issuing again what was left of it (Undo).</summary>
public static class SuperuserBansLines
{
	/// <summary>"unban &lt;steamid&gt; [reason]" or "ungag …".</summary>
	public static string Lift( SuperuserMenuRestriction restriction, string reason )
	{
		var line = (restriction.Kind == "ban" ? "unban " : "ungag ") + restriction.SteamId;
		var clean = Clean( reason );
		return clean == "" ? line : line + " " + SuperuserMenuLines.Quote( clean );
	}

	/// <summary>
	/// The restriction again for the time it had left (whole minutes, rounded up; "perm" for a permanent one) with its
	/// reason: "ban &lt;steamid&gt; 1381m ban evasion". "" when it had run out.
	/// </summary>
	public static string Restore( SuperuserMenuRestriction restriction, long nowTicks )
	{
		var seconds = SuperuserLogsTime.SecondsUntil( restriction.ExpiresTicks, nowTicks );
		if ( restriction.ExpiresTicks != 0 && seconds <= 0 ) return "";
		var length = restriction.ExpiresTicks == 0 ? "perm" : SuperuserLogsTime.Length( seconds );
		var line = (restriction.Kind == "ban" ? "ban " : "gag ") + restriction.SteamId + " " + length;
		var clean = Clean( restriction.Reason );
		return clean == "" ? line : line + " " + SuperuserMenuLines.Quote( clean );
	}

	/// <summary>Use the full record ID to avoid an ambiguous prefix, and preserve quotes in the new reason.</summary>
	public static string Amend( SuperuserMenuRestriction restriction, string field, string value )
	{
		if ( restriction is null ) return "";
		var line = SuperuserModerationMenu.AmendLine( restriction.Id, field, value );
		if ( line == "" || field != "reason" ) return line;
		return "amend " + restriction.Id + " reason " + SuperuserMenuLines.Quote( Clean( value ) );
	}

	// A reason on one line (SuperuserMenuLines.Clean), trimmed, at most a moderation record's reason length
	static string Clean( string text )
	{
		var clean = SuperuserMenuLines.Clean( text ).Trim();
		return clean.Length > SuperuserModerationRecord.MaximumReasonLength ? clean.Substring( 0, SuperuserModerationRecord.MaximumReasonLength ).Trim() : clean;
	}
}
