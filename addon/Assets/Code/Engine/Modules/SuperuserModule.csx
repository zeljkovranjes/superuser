/// <summary>
/// Addon API. The base class of an addon that works with Superuser. Derive one sealed class from it in your own Workshop
/// addon and Superuser finds it by itself, whatever the load order. It stays off until an owner turns it on in Modules.
/// Everything here runs on the server. What <see cref="Start"/> registers is removed when the addon stops, and the
/// events are only sent while it runs. Superuser's own sBreen modules use the same class.
/// The author guide, docs/addon-api.md, lists what is the contract.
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
	public virtual string Version() => "1.0.0";

	/// <summary>IDs of the modules this one needs, comma separated; they start first.</summary>
	public virtual string Requires() => "";

	/// <summary>The addon API you wrote it for: return the number itself, such as 1. An older Superuser says it must be updated.</summary>
	public virtual int ApiVersion() => 1;

	/// <summary>
	/// The permissions the addon uses, comma separated: its own (dailyspin.use) and those of Superuser it needs for
	/// <see cref="AsServer"/> (admin.players.ban). The owner sees and approves this list; a change needs approval again.
	/// </summary>
	public virtual string Permissions() => "";

	/// <summary>
	/// The permissions of Superuser the addon needs only for <see cref="AsCaller"/>, comma separated. The owner reads them
	/// as things it can do when a staff member uses it. What is in <see cref="Permissions"/> counts for both.
	/// </summary>
	public virtual string CallerPermissions() => "";

	// ---- Lifecycle

	/// <summary>Register commands, permissions, settings and UI here. Throwing stops the addon and removes what it registered.</summary>
	public virtual void Start()
	{
	}

	/// <summary>
	/// Turned off, a script reload, or a map change. Save what isn't saved yet with <see cref="WriteFile"/>, and remove
	/// what you made outside Superuser. On a map change Superuser is already going away: reading settings, ranks and
	/// files and writing files still work then, but no action or notice reaches anyone.
	/// </summary>
	public virtual void Stop()
	{
	}

	/// <summary>Every frame while the addon runs. Keep it cheap: Superuser stops an addon whose OnTick takes too much time or keeps failing.</summary>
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
	/// Nobody may have clicked anything, so <see cref="AsCaller"/> doesn't work here: act on a command instead.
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

	/// <summary>
	/// That player left, was kicked or timed out. For someone who left while hidden <see cref="Superuser.IsHidden"/> is
	/// still true here: say nothing to those they were hidden from.
	/// </summary>
	public virtual void OnLeave( Connection player )
	{
	}

	/// <summary>A public chat message, before anyone sees it. Superuser.Cancel() drops it. Commands and private messages aren't sent here.</summary>
	public virtual void OnChat( Connection player, string text )
	{
	}

	/// <summary>
	/// A player became hidden, or can be seen again. This names someone players may not know is online: tell only those
	/// for whom <see cref="Superuser.IsHidden"/> answers false. Not sent when they leave.
	/// </summary>
	public virtual void OnVanish( string steamId, bool hidden )
	{
	}

	/// <summary>An addon or module moved this player on purpose and said so with <see cref="Superuser.Moved"/>.</summary>
	public virtual void OnMoved( Connection player )
	{
	}

	/// <summary>
	/// A command from this player's chat or menu reached the server, also one that comes too fast to be run. Only for
	/// watching how often: nothing here can stop it. Keep it cheap.
	/// </summary>
	public virtual void OnRequest( Connection player )
	{
	}

	// ---- Moderation. Sent just after the change is in force, whatever made it

	/// <summary>
	/// A ban, gag, warning, note or kick was recorded, except one this addon made itself. Notes are for staff only. To
	/// stop one, cancel its command in <see cref="OnCommandRunning"/>.
	/// </summary>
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

	/// <summary>
	/// A player was given another rank, or a temporary one ended. Read it with <see cref="Superuser.RankOf"/>. Not sent for
	/// /testrank, for changes to a rank itself, or for those the game makes an owner while they play.
	/// </summary>
	public virtual void OnRankChanged( string steamId )
	{
	}

	// ---- The game

	/// <summary>Something is about to damage <c>victim</c>; <c>attacker</c> may be null. Superuser.Cancel() stops the damage.</summary>
	public virtual void OnDamage( GameObject victim, GameObject attacker )
	{
	}

	/// <summary>The same with the amount, the weapon and the place. Both are called; override one.</summary>
	public virtual void OnDamageEvent( SuperuserDamageEvent damage )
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

	/// <summary>Both of these with every detail, and picking up or drawing a weapon. Called before them. Superuser.Cancel() stops it.</summary>
	public virtual void OnPlayerEvent( SuperuserPlayerEvent action )
	{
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
	/// Acts as the player whose command you are handling: their permissions, their rank, their name in the audit log.
	/// Never above their rank, and only with the Superuser permissions the addon declared in
	/// <see cref="CallerPermissions"/> and the owner approved. Use it inside <see cref="OnCommand"/> only.
	/// </summary>
	public SuperuserActor AsCaller()
	{
		var state = Superuser.State();
		if ( _key == "" || state.Modules.Acting != _key || state.Modules.ActingCaller is null )
			throw new Exception( "AsCaller() works only inside OnCommand, for a player. The console has no player: use AsServer()." );
		return new SuperuserActor( _key, Label(), state.Modules.ActingCaller );
	}

	/// <summary>
	/// Acts as the server, with nobody asking. It holds only the Superuser permissions the addon declared in
	/// <see cref="Permissions"/> and the owner approved, and never works against an owner. The audit log names the addon.
	/// </summary>
	public SuperuserActor AsServer() => new SuperuserActor( Key(), Label(), null );

	/// <summary>One of the addon's saved files, or null when it was never written.</summary>
	public string ReadFile( string name )
	{
		var id = Key();
		return Superuser.State().ReadModuleData( id, name );
	}

	/// <summary>
	/// Saves a file of the addon on the server: a JSON object of at most 512 KB, at most 256 files. It is written safely
	/// and kept in backups. Works from Start() to Stop(). Null when saved, else why not in plain words.
	/// </summary>
	public string WriteFile( string name, string json )
	{
		return json is null ? "Nothing to write: use DeleteFile to remove a file." : Save( name, json );
	}

	/// <summary>Removes a file. Null when it is gone, else why not.</summary>
	public string DeleteFile( string name ) => Save( name, null );

	string Save( string name, string json )
	{
		var id = Key();
		return Works() ? Superuser.State().WriteModuleData( id, name, json ) : "The addon isn't running.";
	}

	/// <summary>The names of the addon's files, sorted.</summary>
	public List<string> ListFiles()
	{
		var id = Key();
		var state = Superuser.State();
		return state.Data.ModuleData.Names( state.Store, id );
	}

	// ---- Notices, with the addon's name in front. While the addon is off they do nothing

	/// <summary>
	/// A line in the chat of every online staff member who reads the audit log, also kept for those who join later. All
	/// addons together may send 10 at once and then one a second; more are dropped.
	/// </summary>
	public void NotifyStaff( string text )
	{
		var state = Noticing();
		if ( state is null || !state.Modules.Addons.MayNotify() ) return;
		state.InformStaff( SuperuserHost.Find( Game.ActiveScene ), Label() + ": " + SBChatText.Clean( text ?? "", 256 ) );
	}

	/// <summary>
	/// Adds a line about a player who is online to the alert staff get when they joined, for staff who hold
	/// <paramref name="permission"/>. Null when kept (or join alerts are off), else why not.
	/// </summary>
	public string JoinAlert( Connection player, string text, string permission )
	{
		var state = Noticing();
		if ( state is null ) return "The addon isn't running.";
		var id = SuperuserHostState.PlayerId( player );
		if ( id is null ) return "That connection isn't a player.";
		if ( !state.IsPermission( permission ) ) return $"There is no permission '{permission}'.";
		return state.JoinWatch.Flag( state, id, Label() + ": " + SBChatText.Clean( text ?? "", 256 ), permission, true );
	}

	/// <summary>
	/// Puts a problem on Home for staff who hold <paramref name="permission"/> ("" any staff member), until you clear it or
	/// the addon stops. <paramref name="name"/> is one lowercase word; the same one replaces it. At most 15. Null when
	/// shown, else why not.
	/// </summary>
	public string ShowProblem( string name, string permission, bool urgent, string title, string detail )
	{
		var state = Noticing();
		if ( state is null ) return "The addon isn't running.";
		if ( !SuperuserKey.IsValid( name ) ) return $"'{name}' must be one lowercase word.";
		if ( (permission ?? "") != "" && !state.IsPermission( permission ) ) return $"There is no permission '{permission}'.";
		var id = _key + "." + name;
		// One place is Superuser's, to say that the addon is slow
		var most = SuperuserMenuHost.KeptModuleProblems - 1;
		if ( state.Menu.ModuleProblems().Count( shown => shown.Owner == _key && shown.Id != id && shown.Id != SuperuserAddons.SlowProblem( _key ) ) >= most ) return $"At most {most} problems.";
		var problem = new SuperuserMenuModuleProblem();
		problem.Id = id;
		problem.Owner = _key;
		problem.Permission = permission ?? "";
		problem.Severity = urgent ? "red" : "amber";
		problem.Title = SBChatText.Clean( title ?? "", 200 );
		problem.Detail = SBChatText.Clean( detail ?? "", 256 );
		problem.Section = "modules";
		problem.Key = _key;
		return state.Menu.Problem( problem );
	}

	/// <summary>Takes one of the addon's problems off Home.</summary>
	public void ClearProblem( string name ) => Noticing()?.Menu.ClearProblem( _key + "." + name );

	SuperuserHostState Noticing() => _key != "" && Superuser.IsReady() && Works() ? Superuser.State() : null;

	// From Start() to Stop()
	bool Works()
	{
		var modules = Superuser.State().Modules;
		return modules.Registering == _key || modules.Entry( _key ) is SuperuserModuleEntry entry && entry.IsRunning;
	}

	/// <summary>
	/// Tells the sBreen modules that listen to one of the addon's events (<see cref="Superuser.Event"/>). <c>data</c> is
	/// at most 1024 characters. False when the event wasn't registered or too many are waiting.
	/// </summary>
	public bool Raise( string name, string data )
	{
		var id = Key();
		var modules = Superuser.State().Modules;
		var program = modules.Addons.Program( id );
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

	string Label()
	{
		var entry = Superuser.State().Modules.Entry( _key );
		return SuperuserAddonRules.Label( entry?.Title, _key, entry?.Package );
	}
}
