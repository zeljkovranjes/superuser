/// <summary>
/// Addon API. A ban, gag, warning, note or kick, as it was when you asked. Changing it changes nothing on the server.
/// </summary>
public sealed class SuperuserPunishment
{
	/// <summary>The punishment ID shown on the ban screen and in the logs.</summary>
	public string Id { get; private set; }

	/// <summary>ban, gag, warn, note or kick.</summary>
	public string Kind { get; private set; }

	/// <summary>The Steam ID of the player it is about.</summary>
	public string SteamId { get; private set; }

	/// <summary>The Steam ID of the staff member, or "console" for the server itself.</summary>
	public string Actor { get; private set; }
	public string Reason { get; private set; }

	/// <summary>When it was made (UTC Unix seconds).</summary>
	public long Created { get; private set; }

	/// <summary>When it ends (UTC Unix seconds); 0 for a permanent one, and for warnings, notes and kicks.</summary>
	public long Expires { get; private set; }

	/// <summary>Whether a ban or gag was in force when you asked.</summary>
	public bool Active { get; private set; }

	/// <summary>Whether staff lifted or removed it.</summary>
	public bool Lifted { get; private set; }

	/// <summary>Who lifted it: a Steam ID, "console", or "" when nobody did.</summary>
	public string LiftedBy { get; private set; }

	/// <summary>A warning's points; 0 for the rest.</summary>
	public int Points { get; private set; }

	internal SuperuserPunishment( SuperuserModerationRecord record, long now )
	{
		Id = record.Id;
		Kind = Name( record.Kind );
		SteamId = record.Target;
		Actor = record.Actor;
		Reason = record.Reason;
		Created = record.Created;
		Expires = record.Expires;
		Active = record.IsActive( now );
		Lifted = record.IsRevoked;
		LiftedBy = record.RevokedBy ?? "";
		Points = record.Points;
	}

	internal static string Name( SuperuserModerationKind kind )
	{
		switch ( kind )
		{
			case SuperuserModerationKind.Ban: return "ban";
			case SuperuserModerationKind.VoiceGag: return "gag";
			case SuperuserModerationKind.Warn: return "warn";
			case SuperuserModerationKind.Note: return "note";
		}
		return "kick";
	}
}
