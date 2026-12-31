/// <summary>
/// Superuser's own settings, declared at start like a module's: the audit log's under superuser/modules/audit/settings,
/// ban evasion's under superuser/modules/evasion/settings, moderation's under superuser/modules/moderation/settings and
/// staff alerts' under superuser/modules/alerts/settings. Only owners change definitions marked ForOwners.
/// </summary>
public static class SuperuserCoreSettings
{
	/// <summary>The id their settings file goes under (reserved: no module may use it).</summary>
	public const string Module = "audit";

	/// <summary>Ban evasion's settings file id (reserved like <see cref="Module"/>).</summary>
	public const string EvasionModule = "evasion";

	/// <summary>Moderation's settings file id (reserved like <see cref="Module"/>).</summary>
	public const string ModerationModule = "moderation";

	/// <summary>How banned players appeal: a link or a sentence shown on the ban screen under the punishment ID; empty for none.</summary>
	public const string Appeal = "moderation.appeal";

	/// <summary>Optional ban screen. Tokens: {reason} {until} {id} {appeal}. Empty uses the built-in sentences.</summary>
	public const string BanJoin = "moderation.ban_join";

	/// <summary>off, anonymous or named. Live chat line after a successful staff command.</summary>
	public const string StaffEcho = "moderation.staff_echo";
	public const string CommandBar = "moderation.command_bar";
	public const string InstantBulk = "moderation.instant_bulk";

	/// <summary>Whether a kick or ban also removes what the player spawned.</summary>
	public const string RemoveProps = "moderation.remove_props";

	/// <summary>Whether removing the props of someone kicked, banned or gone includes cars and seats other players are in.</summary>
	public const string RemoveOccupied = "moderation.remove_occupied";

	/// <summary>Days of audit and activity history kept, including public chat.</summary>
	public const string AuditRetention = "audit.retention_days";

	/// <summary>The ban-evasion score from which staff are alerted.</summary>
	public const string EvasionThreshold = "evasion.threshold";

	/// <summary>What happens at <see cref="EvasionKickThreshold"/>: "alert" (staff decide) or "kick".</summary>
	public const string EvasionAction = "evasion.action";

	/// <summary>The score from which the player is kicked when <see cref="EvasionAction"/> is kick.</summary>
	public const string EvasionKickThreshold = "evasion.kick_threshold";

	/// <summary>Days an account's names and hashes are kept after it was last seen (banned accounts and staff decisions stay).</summary>
	public const string EvasionRetention = "evasion.retention_days";

	public const string EvasionAlert = "alert";
	public const string EvasionKick = "kick";

	/// <summary>Join alerts' settings file id (reserved like <see cref="Module"/>).</summary>
	public const string AlertsModule = "alerts";

	/// <summary>Whether staff hear when a returning offender or a flagged account joins.</summary>
	public const string AlertsJoin = "alerts.join";
	public const string Spike = "alerts.spike_ms";
	public const string Load = "alerts.load_percent";
	public const string Performance = "alerts.performance";
	public const string AlertPeriod = "alerts.performance_cooldown";

	/// <summary>Whether Superuser posts alerts and status notices (CAnticheat alerts, join alerts, save notices) to staff chat.</summary>
	public const string AlertsChat = "alerts.chat";

	/// <summary>One server-wide handoff on Home. Empty removes the pin.</summary>
	public const string StaffHandoff = "alerts.handoff";

	/// <summary>How far back a join alert looks for an ended ban and kicks, in days.</summary>
	public const string AlertsDays = "alerts.days";

	public static void Declare( SuperuserHostState state )
	{
		var retention = new SuperuserSettingDefinition( Module, AuditRetention, "integer", SuperuserArgumentParser.Whole( SuperuserAuditFormat.KeptDays ),
			SuperuserAuditFormat.MinimumKeptDays, SuperuserAuditFormat.MaximumKeptDays, "", "Audit", SuperuserSettingDefinition.SharedSection,
			"Days of logs kept", "Automatically removes older audit logs and activity, including public chat.", false ).ForOwners();
		state.Settings.Registry.Declare( retention, state.Data.Settings );
		DeclareEvasion( state );
		var scope = SuperuserSettingDefinition.SharedSection;
		var registry = state.Settings.Registry;
		registry.Declare( new SuperuserSettingDefinition( AlertsModule, Spike, "integer", "-1", -1, 60000, "", "Performance", scope,
			"Spike threshold (ms)", "Capture the busiest frame each second above this value. -1 uses 150% of the tick budget, at least 25 ms. Zero disables captures.", false ).ForOwners(), state.Data.Settings );
		registry.Declare( new SuperuserSettingDefinition( AlertsModule, Load, "integer", "100", 0, 1000, "", "Performance", scope,
			"Load warning (%)", "Show Degraded above this share of the tick budget. Zero disables warnings.", false ).ForOwners(), state.Data.Settings );
		registry.Declare( new SuperuserSettingDefinition( AlertsModule, Performance, "bool", "true", 0, 0, "", "Performance", scope,
			"Performance alerts", "Notify staff after five overloaded seconds or a spike over 100 ms.", false ).ForOwners(), state.Data.Settings );
		registry.Declare( new SuperuserSettingDefinition( AlertsModule, AlertPeriod, "integer", "60", 5, 3600, "", "Performance", scope,
			"Seconds between alerts", "Minimum time between performance alerts.", false ).ForOwners(), state.Data.Settings );
		state.RegisterPermission( "chatbox", "chatbox.color", "Color chat text", "Start a message with #RRGGBB and a space to color it in rich chat.", "" );
		var appeal = new SuperuserSettingDefinition( ModerationModule, Appeal, "text", "", 0, 0, "", "Moderation", SuperuserSettingDefinition.SharedSection,
			"How to appeal a ban", "Shown to banned players under their punishment ID: a link (a Discord invite, a forum) or a sentence. Empty: they are told to quote the ID if they contact staff.", false ).ForOwners();
		state.Settings.Registry.Declare( appeal, state.Data.Settings );
		var join = new SuperuserSettingDefinition( ModerationModule, BanJoin, "text", "", 0, 0, "", "Moderation", SuperuserSettingDefinition.SharedSection,
			"Ban join message", "Shown when a banned player is refused. Tokens: {reason} {until} {id} {appeal}. Empty uses the built-in sentences.", false ).ForOwners();
		state.Settings.Registry.Declare( join, state.Data.Settings );
		var echo = new SuperuserSettingDefinition( ModerationModule, StaffEcho, "choice", "off", 0, 0, "off,anonymous,named", "Moderation", SuperuserSettingDefinition.SharedSection,
			"Staff action echo", "Show successful staff actions to audit readers in staff chat. Anonymous shows the command only; named adds who ran it. Arguments and replies stay out of chat.", false ).ForOwners();
		state.Settings.Registry.Declare( echo, state.Data.Settings );
		var bar = new SuperuserSettingDefinition( ModerationModule, CommandBar, "bool", "true", 0, 0, "", "Moderation", SuperuserSettingDefinition.SharedSection,
			"Command bar for players", "Allow the command bar shortcut on this server. Chat commands and the admin menu still work when turned off.", false ).ForOwners();
		state.Settings.Registry.Declare( bar, state.Data.Settings );
		var instant = new SuperuserSettingDefinition( ModerationModule, InstantBulk, "bool", "false", 0, 0, "", "Moderation", SuperuserSettingDefinition.SharedSection,
			"Run bulk commands immediately", "Skip the preview and code for authorized staff, including for kicks and prop cleanup. Use a rank override to limit this to trusted ranks. Permissions and immunity still apply.", false ).ForOwners();
		state.Settings.Registry.Declare( instant, state.Data.Settings );
		var props = new SuperuserSettingDefinition( ModerationModule, RemoveProps, "bool", "false", 0, 0, "", "Moderation", SuperuserSettingDefinition.SharedSection,
			"Remove props on kick or ban", "Remove everything a player spawned as soon as they are kicked or banned. When off, their props stay until the usual cleanup for players who left.", false ).ForOwners();
		state.Settings.Registry.Declare( props, state.Data.Settings );
		var occupied = new SuperuserSettingDefinition( ModerationModule, RemoveOccupied, "bool", "false", 0, 0, "", "Moderation", SuperuserSettingDefinition.SharedSection,
			"Also remove cars with people inside", "Applies when the props of a kicked, banned or departed player are removed. Anyone inside is put out first. When off, a car stays while somebody else is in it.", false ).ForOwners();
		state.Settings.Registry.Declare( occupied, state.Data.Settings );
		state.Settings.Registry.Declare( SBTrustedList.Definition(), state.Data.Settings );
		SBOverrides.Declare( state );
		var chat = new SuperuserSettingDefinition( AlertsModule, AlertsChat, "bool", "true", 0, 0, "", "Alerts", SuperuserSettingDefinition.SharedSection,
			"Staff chat alerts", "Send Superuser alerts and status notices (CAnticheat alerts, join alerts, save confirmations) to staff chat. Turn off to keep chat quiet and check them in the menu and logs instead.", false );
		state.Settings.Registry.Declare( chat, state.Data.Settings );
		var handoff = new SuperuserSettingDefinition( AlertsModule, StaffHandoff, "text", "", 0, 0, "", "Alerts", SuperuserSettingDefinition.SharedSection,
			"Staff handoff", "Shown on Home to audit readers and note editors.", false );
		state.Settings.Registry.Declare( handoff, state.Data.Settings );
		var alerts = new List<SuperuserSettingDefinition>
		{
			new SuperuserSettingDefinition( AlertsModule, AlertsJoin, "bool", "true", 0, 0, "", "Alerts", SuperuserSettingDefinition.SharedSection,
				"Alert staff about returning offenders", "When a player joins whose ban ended lately, who has active warning points or recent kicks, whom staff linked to a banned account, or whom ban evasion or a module (such as CAnticheat) flags, staff who can read player history hear it and see it on Home.", false ),
			new SuperuserSettingDefinition( AlertsModule, AlertsDays, "integer", "30", SuperuserReturningOffender.MinimumDays, SuperuserReturningOffender.MaximumDays, "",
				"Alerts", SuperuserSettingDefinition.SharedSection, "Look back days", "A ban that ended, or kicks, within this many days make a joining player a returning offender.", true ),
		};
		foreach ( var definition in alerts ) state.Settings.Registry.Declare( definition.ForOwners(), state.Data.Settings );
	}

	static void DeclareEvasion( SuperuserHostState state )
	{
		const string group = "Ban evasion";
		var shared = SuperuserSettingDefinition.SharedSection;
		var most = SuperuserEvasionSettings.MaximumThreshold;
		var definitions = new List<SuperuserSettingDefinition>
		{
			new SuperuserSettingDefinition( EvasionModule, EvasionThreshold, "integer", "50", 1, most - 1, "", group, shared, "Alert staff from score",
				"A joining player whose signals (family-share owner, client token, IP address, names, timing) add up to this many points against a banned account is reported to staff with the evidence. A shared IP address, a name or a network alone never alerts: it takes a strong link (family share, client token, staff link) or two different ones.", false ),
			new SuperuserSettingDefinition( EvasionModule, EvasionAction, "choice", EvasionAlert, 0, 0, EvasionAlert + "," + EvasionKick, group, shared, "Action",
				"alert: staff decide. kick: players scoring the kick threshold or more are also kicked, only when the host saw a link itself (family share, IP address or network, a staff link), at most once an hour per account (alerts after that). Staff need admin.evasion.bypass not to be scored (moderators and admins have it on new servers).", false ),
			new SuperuserSettingDefinition( EvasionModule, EvasionKickThreshold, "integer", "100", 2, most, "", group, shared, "Kick from score",
				"With the kick action, the score from which the player is kicked (at least one above the alert score).", false ),
			new SuperuserSettingDefinition( EvasionModule, EvasionRetention, "integer", "180", 1, 3650, "", group, shared, "Days identities are kept",
				"Names, client tokens and hashed addresses of accounts not seen for this long are forgotten; banned accounts stay whole, and accounts with a staff decision keep only the decision. The hashes are pseudonymous: the salt that makes them is on the same server.", true ),
		};
		foreach ( var definition in definitions ) state.Settings.Registry.Declare( definition.ForOwners(), state.Data.Settings );
	}
}
