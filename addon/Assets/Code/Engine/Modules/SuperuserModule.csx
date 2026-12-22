/// <summary>
/// Addon API. The base class of an addon that works with Superuser. Derive one sealed class from it in your own Workshop
/// addon and Superuser finds it by itself, whatever the load order. It stays off until an owner turns it on in Modules.
/// Everything here runs on the server. What <see cref="Start"/> registers is removed when the addon stops, and the
/// events are only sent while it runs. Superuser's own sBreen modules use the same class.
/// The author guide is docs/addon-api.md.
/// </summary>
public class SuperuserModule
{
	// The ID Superuser listed the addon under. Id() may answer differently later; its files and actions may not move.
	string _key = "";
	internal void Attach( string id ) => _key = id;

	// ---- Who it is. Asked once, before the addon is listed

	/// <summary>A unique lowercase word of at most 48 characters (dailyspin). Your permissions, settings and routes start with it and a dot.</summary>
	public virtual string Id() => "";

	/// <summary>The name staff read. It can't look like Superuser's own.</summary>
	public virtual string Title() => Id();
	public virtual string Description() => "";
	public virtual string Author() => "";

	/// <summary>Your version. Use three numbers (1.2.0) if sBreen modules should use your addon.</summary>
	public virtual string Version() => "1.0";

	/// <summary>The Workshop page of an addon is read from s&amp;box, so this isn't used for one.</summary>
	public virtual string PackageIdent() => "";

	/// <summary>Only for Superuser's own modules. Another addon always starts off: an owner has to turn it on.</summary>
	public virtual bool EnabledByDefault() => true;

	/// <summary>IDs of the modules this one needs, comma separated; they start first.</summary>
	public virtual string Requires() => "";

	/// <summary>The addon API you wrote it for: return the number itself, such as 1. An older Superuser says it must be updated.</summary>
	public virtual int ApiVersion() => 1;

	/// <summary>
	/// The permissions the addon uses, comma separated: its own (dailyspin.use) and those of Superuser it needs for
	/// <see cref="AsServer"/> (admin.players.ban). The owner sees and approves this list; a change needs approval again.
	/// </summary>
	public virtual string Permissions() => "";

	// ---- Lifecycle

	/// <summary>Register commands, permissions, settings and UI here. Throwing stops the addon and removes what it registered.</summary>
	public virtual void Start()
	{
	}

	/// <summary>Turned off, a script reload, or a map change. Clean up only what you made outside Superuser.</summary>
	public virtual void Stop()
	{
	}

	/// <summary>Every frame while the addon runs. Keep it cheap: Superuser stops an addon that takes too much time.</summary>
	public virtual void OnTick()
	{
	}

	// ---- Commands and requests

	/// <summary>One of the addon's commands ran: arguments with Superuser.Arg*( name ), answer with Superuser.Reply( text ). <c>caller</c> is null for the console.</summary>
	public virtual void OnCommand( string command, Connection caller )
	{
	}

	/// <summary>
	/// A player's machine asked one of the addon's routes (<see cref="Superuser.Route"/>). The permission, the length and the rate are
	/// already checked and <c>caller</c> comes from the connection. <c>body</c> is whatever that machine sent: check it.
	/// Return the answer (at most 49152 characters).
	/// </summary>
	public virtual string OnAsk( string route, Connection caller, string body ) => "";

	/// <summary>
	/// An sBreen module called one of the addon's functions (<see cref="Superuser.Function"/>). <c>steamId</c> is the player it
	/// asks about, or "". <c>data</c> and the answer are at most 1024 characters.
	/// </summary>
	public virtual string OnFunction( string name, string steamId, string data ) => "";

	/// <summary>
	/// A player is about to run a command of Superuser or of a module, after its checks and before it does anything.
	/// Superuser.Cancel() stops it. <c>targets</c> holds the Steam IDs it is aimed at. The console, /claim, /module,
	/// /storage and /testrank are never sent here, so no addon can lock an owner out.
	/// </summary>
	public virtual void OnCommandRunning( string command, Connection caller, List<string> targets )
	{
	}

	/// <summary>A player's command ended. <c>outcome</c> is success, denied, invalid, failed and so on.</summary>
	public virtual void OnCommandRan( string command, Connection caller, List<string> targets, string outcome )
	{
	}

	// ---- Players

	/// <summary>A player finished joining (banned players never get here). An addon that starts later hears of everyone online first; <see cref="Superuser.JoinRepeats"/> is true then.</summary>
	public virtual void OnJoin( Connection player )
	{
	}

	/// <summary>That player left, was kicked or timed out. <c>player</c> still has its Steam ID.</summary>
	public virtual void OnLeave( Connection player )
	{
	}

	/// <summary>A public chat message, before anyone sees it. Superuser.Cancel() drops it. Commands and private messages aren't sent here.</summary>
	public virtual void OnChat( Connection player, string text )
	{
	}

	/// <summary>
	/// A player became hidden, or can be seen again. This names someone players may not know is online: tell only those
	/// for whom <see cref="Superuser.IsHidden"/> answers false.
	/// </summary>
	public virtual void OnVanish( string steamId, bool hidden )
	{
	}

	/// <summary>An addon or module moved this player on purpose and said so with <see cref="Superuser.Moved"/>.</summary>
	public virtual void OnMoved( Connection player )
	{
	}

	/// <summary>
	/// A command from this player's chat or menu reached the server, before it is limited or read. Only for watching how
	/// often: nothing here can stop it. Keep it cheap.
	/// </summary>
	public virtual void OnRequest( Connection player )
	{
	}

	// ---- Moderation. Sent just after the change is in force, whatever made it

	/// <summary>A ban, gag, warning, note or kick was recorded. To stop one, cancel its command in <see cref="OnCommandRunning"/>.</summary>
	public virtual void OnPunished( SuperuserPunishment punishment )
	{
	}

	/// <summary>Staff lifted a ban or gag, or removed a warning or note. One that runs out on its own isn't sent.</summary>
	public virtual void OnPunishmentLifted( SuperuserPunishment punishment )
	{
	}

	/// <summary>A player sent a report, or staff closed one (see <c>report.State</c>).</summary>
	public virtual void OnReport( SuperuserReportInfo report )
	{
	}

	/// <summary>A player's rank changed, or a temporary one ended. Read it with <see cref="Superuser.RankOf"/>.</summary>
	public virtual void OnRankChanged( string steamId )
	{
	}

	// ---- The game

	/// <summary>Something is about to damage <c>victim</c>; <c>attacker</c> may be null. Superuser.Cancel() stops the damage.</summary>
	public virtual void OnDamage( GameObject victim, GameObject attacker )
	{
	}

	/// <summary>A player is about to spawn something. Superuser.Cancel() stops it.</summary>
	public virtual void OnSpawn( Connection player )
	{
	}

	/// <summary>A player's tool is about to act on <c>target</c>, which may be null. Superuser.Cancel() stops it.</summary>
	public virtual void OnTool( Connection player, GameObject target )
	{
	}

	/// <summary>
	/// The same with every detail, and more: in Sandbox <c>name</c> is prop_spawn, tool, weapon.pickup or weapon.equip,
	/// and Superuser.Cancel() stops it. Values that don't apply are null or "". An addon that overrides this gets no
	/// <see cref="OnSpawn"/> and <see cref="OnTool"/>.
	/// </summary>
	public virtual void PlayerEvent( string name, Connection player, GameObject subject, string tool, string asset, string point )
	{
		if ( name == "prop_spawn" ) OnSpawn( player );
		else if ( name == "tool" ) OnTool( player, subject );
	}

	/// <summary>
	/// A player is about to grab <c>target</c> with the physgun (objects you gave <see cref="Superuser.Watch"/>, and every player).
	/// Superuser.Cancel() stops it. For players it is asked ahead of time, about once a second for every pair: only decide here.
	/// </summary>
	public virtual void OnPhysgunGrab( Connection grabber, GameObject target )
	{
	}

	/// <summary>A player is about to pick up <c>target</c> by hand (objects you gave <see cref="Superuser.Watch"/>). Superuser.Cancel() stops it.</summary>
	public virtual void OnCarry( Connection player, GameObject target )
	{
	}

	/// <summary>The server's frame took far longer than usual, in milliseconds. Sent while Performance is recording.</summary>
	public virtual void OnSpike( double milliseconds )
	{
	}

	// ---- Settings

	/// <summary>One of the addon's own settings changed (a value, a rank's value, a reset or a preset). Read it again with Superuser.Setting*.</summary>
	public virtual void OnSettingChanged( string key )
	{
	}

	/// <summary>Any setting changed, also Superuser's and other modules'.</summary>
	public virtual void OnAnySettingChanged( string key )
	{
	}

	// ---- What an addon can do

	/// <summary>
	/// Acts as the player whose command or request you are handling: their permissions, their rank, their name in the
	/// audit log. Never above their rank. Use it inside <see cref="OnCommand"/> and <see cref="OnAsk"/> only.
	/// </summary>
	public SuperuserActor AsCaller()
	{
		var state = Superuser.State();
		if ( _key == "" || state.Modules.Acting != _key || state.Modules.ActingCaller is null )
			throw new Exception( "AsCaller() works only inside OnCommand or OnAsk, for a player. The console has no player: use AsServer()." );
		return new SuperuserActor( _key, Label(), state.Modules.ActingCaller );
	}

	/// <summary>
	/// Acts as the server, with nobody asking. It holds only the Superuser permissions the addon declared in
	/// <see cref="Permissions"/> and the owner approved, and never works against an owner. The audit log names the addon.
	/// </summary>
	public SuperuserActor AsServer() => new SuperuserActor( Key(), Label(), null );

	/// <summary>One of the addon's saved files, or null when it was never written.</summary>
	public string ReadFile( string name ) => Superuser.State().ReadModuleData( Key(), name );

	/// <summary>
	/// Saves a file of the addon on the server: a JSON object of at most 512 KB, at most 256 files. It is written safely
	/// and kept in backups. Null when saved, else why not in plain words.
	/// </summary>
	public string WriteFile( string name, string json )
	{
		return json is null ? "Nothing to write: use DeleteFile to remove a file." : Superuser.State().WriteModuleData( Key(), name, json );
	}

	/// <summary>Removes a file. Null when it is gone, else why not.</summary>
	public string DeleteFile( string name ) => Superuser.State().WriteModuleData( Key(), name, null );

	/// <summary>The names of the addon's files, sorted.</summary>
	public List<string> ListFiles()
	{
		var state = Superuser.State();
		return state.Data.ModuleData.Names( state.Store, Key() );
	}

	/// <summary>
	/// Tells the sBreen modules that listen to one of the addon's events (<see cref="Superuser.Event"/>). <c>data</c> is
	/// at most 1024 characters. False when the event wasn't registered or too many are waiting.
	/// </summary>
	public bool Raise( string name, string data )
	{
		var modules = Superuser.State().Modules;
		var program = modules.Addons.Program( Key() );
		if ( program is null || !program.Exports.Contains( name ) || modules.Addons.HasFunction( _key, name ) ) return false;
		if ( !modules.Scripts.Signals.Raise( program, name, data ?? "" ) ) return false;
		modules.Addons.Share( _key, name, data ?? "" );
		return true;
	}

	string Key()
	{
		if ( _key == "" ) throw new Exception( "Superuser hasn't listed this addon yet. Use this from Start() on." );
		return _key;
	}

	string Label() => SuperuserAddonRules.Label( Superuser.State().Modules.Entry( _key )?.Title, _key );

	// ---- Not part of the addon API: Superuser's own modules use these and they can change with any version

	/// <summary>Internal. One page of a menu list (see Superuser.MenuList).</summary>
	public virtual string MenuPage( Connection caller, string list, string key, string search, int page ) => null;

	/// <summary>Internal. A badge on a player's profile. Addons register a profile tab instead.</summary>
	public virtual string PlayerProfile( Connection caller, string steamId, bool online, object badge ) => null;

	/// <summary>Internal. Log rows added by CAnticheat.</summary>
	public virtual void InvestigationLogs( object rows )
	{
	}
}

/// <summary>Internal: host-only context for one module's profile contribution. Only the text and recognized flags go on the wire.</summary>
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
