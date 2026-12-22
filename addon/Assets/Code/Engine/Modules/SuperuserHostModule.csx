/// <summary>
/// What Superuser's own modules have beyond an addon's <see cref="SuperuserModule"/>: a switch that may start on, menu
/// lists of their own and lines on native pages. Not part of the addon API; an addon derived from it is refused.
/// </summary>
public class SuperuserHostModule : SuperuserModule
{
	/// <summary>The registry package, or "".</summary>
	public virtual string PackageIdent() => "";
	public virtual bool EnabledByDefault() => true;

	/// <summary>One page of a menu list (see Superuser.MenuList).</summary>
	public virtual string MenuPage( Connection caller, string list, string key, string search, int page ) => null;

	/// <summary>A badge on a player's profile.</summary>
	public virtual string PlayerProfile( Connection caller, string steamId, bool online, SuperuserProfileBadge badge ) => null;

	/// <summary>Rows an anticheat adds to the investigation logs.</summary>
	public virtual void InvestigationLogs( List<SuperuserMenuLogEntry> rows )
	{
	}

	/// <summary>A player is about to do something in the game (see <see cref="SuperuserPlayerEvent"/>). Superuser.Cancel() stops it.</summary>
	public virtual void PlayerEvent( string name, Connection player, GameObject subject, string tool, string asset, string point )
	{
	}
}

/// <summary>Host-only context for one module's profile contribution. Only the text and recognized flags go on the wire.</summary>
public sealed class SuperuserProfileBadge
{
	/// <summary>Same priority as Superuser.RanksOf, including offline players. Shared: don't change or retain it.</summary>
	public List<string> Ranks { get; private set; }
	public string Text { get; set; } = "";
	public bool Editable { get; set; }
	public bool Active { get; set; }

	public SuperuserProfileBadge( List<string> ranks )
	{
		Ranks = ranks;
	}
}
