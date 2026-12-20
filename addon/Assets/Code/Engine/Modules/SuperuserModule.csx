/// <summary>
/// Host lifecycle for approved sBreen instances. No Breen subclass discovery. Registration ends on stop;
/// persisted settings remain. The script VM dispatches only declared and validated events.
/// Call Superuser.Own( go ) on every game object a module creates for itself (holders, helpers), each time it is
/// created: the game's map cleanup then leaves it, and everything under it, alone.
/// Superuser.HasPlayer( steamId, permission ) checks an offline player's permission from the saved ranks.
/// </summary>
public class SuperuserModule
{
	/// <summary>A unique lowercase key (canticheat, propprotection); the prefix of the module's permission keys.</summary>
	public virtual string Id() => "";

	public virtual string Title() => Id();
	public virtual string Description() => "";
	public virtual string Author() => "";
	public virtual string Version() => "1.0";

	/// <summary>Optional public Workshop ID or package ident to copy from this module's inspector.</summary>
	public virtual string PackageIdent() => "";

	/// <summary>Return false to require an owner to enable this module on first discovery. Saved switches take precedence.</summary>
	public virtual bool EnabledByDefault() => true;

	/// <summary>Ids of the modules this one needs, comma separated; they start first.</summary>
	public virtual string Requires() => "";

	/// <summary>The module API it was written for; a module asking for a newer one than Superuser offers is skipped.</summary>
	public virtual int ApiVersion() => 1;

	/// <summary>Registers commands, permissions and settings. Throwing here stops the module and undoes what it registered.</summary>
	public virtual void Start()
	{
	}

	public virtual void Stop()
	{
	}

	/// <summary>One of the module's commands ran: arguments with Superuser.Arg*( name ), answer with Superuser.Reply( text ).</summary>
	public virtual void OnCommand( string command, Connection caller )
	{
	}

	/// <summary>Something is about to damage <c>victim</c>; <c>attacker</c> may be null.</summary>
	public virtual void OnDamage( GameObject victim, GameObject attacker )
	{
	}

	public virtual void PlayerEvent( string name, Connection player, GameObject subject, string tool, string asset, string point )
	{
	}

	/// <summary>
	/// A player is about to grab <c>target</c> with the physgun (objects watched with Superuser.Watch, and every player).
	/// Grabs of players are decided on the players' own machines, so for them this is also asked ahead of time, about
	/// once a second for every pair of players: keep it a decision, free of side effects.
	/// </summary>
	public virtual void OnPhysgunGrab( Connection grabber, GameObject target )
	{
	}

	/// <summary>A player is about to pick up <c>target</c> by hand (objects watched with Superuser.Watch), decided on the host.</summary>
	public virtual void OnCarry( Connection player, GameObject target )
	{
	}

	/// <summary>
	/// A player's request reached the host (a command from the command bar or the menu), before it is rate limited or
	/// read: for watching request rates only; nothing here can stop or change the request. Keep it cheap.
	/// </summary>
	public virtual void OnRequest( Connection player )
	{
	}


	/// <summary>On the host: a player finished joining (banned players never get here). A module that starts while players are online gets this for each of them first.</summary>
	public virtual void OnJoin( Connection player )
	{
	}

	/// <summary>On the host, once per <see cref="OnJoin"/>: that player left, was kicked or timed out. <c>player</c> still has its Steam ID.</summary>
	public virtual void OnLeave( Connection player )
	{
	}

	/// <summary>
	/// On the host: a module moved this player on purpose (a teleport, a push) and said so with Superuser.Moved, so what
	/// their movement does next is that module's doing (an anticheat forgives it).
	/// </summary>
	public virtual void OnMoved( Connection player )
	{
	}

	/// <summary>
	/// One of the module's settings changed (a value, a rank's own value, a reset or a preset load), on the host, after
	/// it was saved in memory: read it again with Superuser.SettingValue / SettingFor.
	/// </summary>
	public virtual void OnSettingChanged( string key )
	{
	}

	/// <summary>
	/// One page of one of the module's menu lists (registered in Start with Superuser.MenuList), for a staff member the
	/// host already checked holds the list's permission: compact JSON {"count":N,"items":[{…},…]} with at most 20 items
	/// (page from 0), at most 48 KB; null for a list it doesn't know. Call Superuser.MenuChanged( list ) when the list
	/// changes: the staff showing it fetch their page again.
	/// </summary>
	public virtual string MenuPage( Connection caller, string list, string key, string search, int page ) => null;

	/// <summary>
	/// A staff member opened a visible player profile on the host. Return one short, plain text badge under this
	/// module's id, or null for no contribution. Only return information the caller may see; a hidden player is
	/// offline here. Cast badge to SuperuserProfileBadge for the target's ranks. Call Superuser.PlayerProfileChanged()
	/// when the result changes. Keep this read-only and cheap; it never runs for roster rows.
	/// </summary>
	public virtual string PlayerProfile( Connection caller, string steamId, bool online, object badge ) => null;

	/// <summary>CAnticheat appends log metadata to the host's list after authorization. Keep the virtual signature engine-only.</summary>
	public virtual void InvestigationLogs( object rows )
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
