/// <summary>
/// Every permission key Superuser itself uses, in one place: commands, the menu and the host checks name these
/// constants, never string literals. Modules register their own keys under their module id.
/// </summary>
public static class SuperuserPermissions
{
	public const string Help = "admin.help";
	public const string ResultsOwn = "admin.results.own";

	public const string Kick = "admin.players.kick";
	public const string Spectate = "admin.players.spectate";
	public const string Warn = "admin.players.warn";

	/// <summary>Remove a warning (its points stop counting); the record stays in the player's history.</summary>
	public const string Unwarn = "admin.players.unwarn";
	public const string Note = "admin.players.note";
	public const string Gag = "admin.players.gag";
	public const string Ungag = "admin.players.ungag";
	public const string Ban = "admin.players.ban";
	public const string Unban = "admin.players.unban";

	/// <summary>Lift only bans the caller made themself (<see cref="Unban"/> lifts any).</summary>
	public const string UnbanOwn = "admin.players.unban.own";

	/// <summary>Ban the player's network address too (IP ban, dedicated servers); <see cref="Ban"/> is needed as well.</summary>
	public const string BanIp = "admin.players.banip";

	/// <summary>Change any punishment's length or reason (the kind's own key, e.g. ban, is needed too).</summary>
	public const string Amend = "admin.players.amend";

	/// <summary>Change the length or reason of punishments the caller made themself.</summary>
	public const string AmendOwn = "admin.players.amend.own";

	public const string History = "admin.players.history";

	/// <summary>Undo every moderation action of one staff member over a period; owners only (no group has it by default).</summary>
	public const string Rollback = "admin.staff.rollback";

	/// <summary>Apply a punishment template (its next ladder step); the step's own key (kick, warn, ban, gag) is needed too.</summary>
	public const string Punish = "admin.players.punish";

	/// <summary>Change the punishment rules: rank limits, warning-points expiry and escalation; owners only (no group has it by default).</summary>
	public const string PunishmentManage = "admin.punishment.manage";

	/// <summary>Ask a player's machine for a screenshot of their view, and see and save the kept ones; moderators by default.</summary>
	public const string Screenshot = "admin.players.screenshot";

	/// <summary>
	/// Vanish (hidden from players who don't hold it), and see staff who vanished; moderators by default.
	/// </summary>
	public const string Vanish = "admin.vanish";
	/// <summary>See players' IP addresses (dedicated servers) in their profile.</summary>
	public const string Ip = "admin.players.ip";

	/// <summary>See the players lists and profiles (who is online, recently left, a player's profile); moderators by default.</summary>
	public const string PlayersView = "admin.players.view";

	/// <summary>A player files a report about another player.</summary>
	public const string Report = "admin.players.report";
	public const string ReportsRead = "admin.reports.read";
	public const string ReportsHandle = "admin.reports.handle";

	/// <summary>Use punishment lengths past the caller's rank limits.</summary>
	public const string LimitsBypass = "admin.limits.bypass";
	public const string EvasionReview = "admin.evasion.review";

	/// <summary>Never scored for ban evasion (shared households, staff test accounts); no group has it by default.</summary>
	public const string EvasionBypass = "admin.evasion.bypass";

	public const string ChatRead = "admin.chat.read";
	public const string AuditRead = "admin.audit.read";
	public const string PerformanceView = "admin.performance.view";
	public const string PerformanceAct = "admin.performance.act";
	public const string PerformanceExport = "admin.performance.export";
	public const string PerformanceEmergency = "admin.performance.emergency";
	public const string PermissionsExplain = "admin.permissions.explain";
	public const string SecurityManage = "admin.security.manage";

	/// <summary>Change every setting (the game's and the modules'); one setting alone is <see cref="Setting"/>.</summary>
	public const string SettingsEdit = "admin.settings.edit";

	/// <summary>Save, load and delete modules' setting presets; owners only (no group has it by default).</summary>
	public const string SettingsPresets = "admin.settings.presets";

	const string SettingPrefix = "admin.settings.";

	/// <summary>Set a player's rank (groups); admins by default.</summary>
	public const string RanksManage = "admin.ranks.manage";

	/// <summary>Turn modules on and off; owners only (no group has it by default).</summary>
	public const string ModulesManage = "admin.modules.manage";

	/// <summary>See the installed modules and why any isn't running; admins by default.</summary>
	public const string ModulesView = "admin.modules.view";

	public const string ScriptMap = "admin.world.map";
	public const string ScriptProps = "admin.world.props";
	public const string ScriptBulk = "admin.players.bulk";

	/// <summary>Create, change and delete ranks and direct entries; owners only (no group has it by default).</summary>
	public const string RanksDefine = "admin.ranks.define";
	public const string TestRank = "admin.ranks.test";

	/// <summary>Set how long the audit log is kept and export it; owners only (no group has it by default).</summary>
	public const string AuditManage = "admin.audit.manage";

	/// <summary>Check storage, convert legacy files and save pending changes; owners only (no group has it by default).</summary>
	public const string StorageManage = "admin.storage.manage";

	/// <summary>Connect, change or disconnect the remote database, upload to it and restore from it; owners only (no group has it by default).</summary>
	public const string StorageRemote = "admin.storage.remote";

	/// <summary>Send everyone on the server a message from staff.</summary>
	public const string ServerAnnounce = "admin.server.announce";

	/// <summary>Restart a dedicated server whose host starts it again; owners only until a rank gets it.</summary>
	public const string ServerRestart = "admin.server.restart";

	/// <summary>Ban, gag and warn players on the whole network, not only on this server; owners only until a rank gets it.</summary>
	public const string NetworkBan = "network.ban_global";

	/// <summary>See the Network section, sync now, and give or remove network ranks on the main server; owners only until a rank gets it.</summary>
	public const string NetworkManage = "network.manage";

	/// <summary>Look at other linked servers. What counts is the rank's grant on the main server.</summary>
	public const string RemoteView = "network.remote_view";

	/// <summary>Kick, message, change maps, modules, settings and ranks on other linked servers.</summary>
	public const string RemoteManage = "network.remote_manage";

	/// <summary>Restart other linked servers.</summary>
	public const string RemoteRestart = "network.remote_restart";

	/// <summary>The keys that mean something on the whole network.</summary>
	public static List<string> Network() => new List<string> { NetworkBan, NetworkManage, RemoteView, RemoteManage, RemoteRestart };

	/// <summary>All of the above, for registering them with the resolver.</summary>
	public static List<string> All() => new List<string>
	{
		Help, ResultsOwn, Kick, Spectate, Warn, Unwarn, Note, Gag, Ungag, Ban, Unban, UnbanOwn, BanIp, Amend, AmendOwn, History, Screenshot, Ip, PlayersView, Punish, PunishmentManage,
		Rollback, Report, ReportsRead, ReportsHandle,
		LimitsBypass, EvasionReview, EvasionBypass, ChatRead, AuditRead, PermissionsExplain, SecurityManage, SettingsEdit, SettingsPresets,
		RanksManage, ModulesManage, ModulesView, Vanish, RanksDefine, TestRank, AuditManage, StorageManage, StorageRemote,
		NetworkBan, NetworkManage, RemoteView, RemoteManage, RemoteRestart, ServerAnnounce, ServerRestart,
		PerformanceView, PerformanceAct, PerformanceExport, PerformanceEmergency,
		ScriptMap, ScriptProps, ScriptBulk, "admin.players.goto", "admin.players.bring", "admin.players.hp", "admin.players.freeze", "admin.players.unfreeze",
		"admin.players.slay", "admin.players.respawn", "admin.players.god", "admin.players.armor", "admin.players.movement",
		"admin.players.jail", "admin.players.teleport", "admin.world.lock",
	};

	/// <summary>
	/// The keys that make a player staff (the admin menu is built and fed for them): every key above except what every
	/// player may hold (help, their own results, reporting, the evasion bypass). Module keys count only when a module
	/// uses one for a menu list.
	/// </summary>
	public static List<string> Staff() => new List<string>
	{
		Kick, Spectate, Warn, Unwarn, Note, Gag, Ungag, Ban, Unban, UnbanOwn, BanIp, Amend, AmendOwn, History, Screenshot, Ip, PlayersView,
		Punish, PunishmentManage, Rollback, ReportsRead, ReportsHandle, LimitsBypass, EvasionReview, ChatRead, AuditRead,
		PermissionsExplain, SecurityManage, SettingsEdit, SettingsPresets, RanksManage, ModulesManage, ModulesView, Vanish,
		RanksDefine, AuditManage, StorageManage, StorageRemote, NetworkBan, NetworkManage, RemoteView, RemoteManage, RemoteRestart, ServerAnnounce, ServerRestart,
		PerformanceView, PerformanceAct, PerformanceExport, PerformanceEmergency,
		ScriptMap, ScriptProps, ScriptBulk, "admin.players.goto", "admin.players.bring", "admin.players.hp", "admin.players.freeze", "admin.players.unfreeze",
		"admin.players.slay", "admin.players.respawn", "admin.players.god", "admin.players.armor", "admin.players.movement",
		"admin.players.jail", "admin.players.teleport", "admin.world.lock",
	};

	/// <summary>The keys that open the players lists and profiles: viewing, or any player action.</summary>
	public static List<string> PlayerViewers() => new List<string> { PlayersView, Kick, Spectate, Warn, Unwarn, Note, Gag, Ungag, Ban, Unban, History, Screenshot };

	/// <summary>
	/// The key to change one setting: admin.settings.&lt;setting key&gt; (e.g. admin.settings.sbox.noclip,
	/// admin.settings.canticheat.floods.spawns). Null when the name can't make a key (not a lowercase key, or "edit" or
	/// "presets", which are <see cref="SettingsEdit"/> and <see cref="SettingsPresets"/>). Register one per setting,
	/// alongside <see cref="All"/>.
	/// </summary>
	public static string Setting( string convar )
	{
		if ( convar is null || convar == "edit" || convar == "presets" ) return null;
		var key = SettingPrefix + convar;
		return SuperuserKey.IsValid( key ) ? key : null;
	}

	/// <summary>The keys for these settings (one per name that makes a key), for registering them with the resolver.</summary>
	public static List<string> Settings( List<string> convars )
	{
		var keys = new List<string>();
		foreach ( var convar in convars )
		{
			var key = Setting( convar );
			if ( key is not null && !keys.Contains( key ) ) keys.Add( key );
		}

		return keys;
	}
}
