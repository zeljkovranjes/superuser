/// <summary>
/// Addon API. What an addon asks Superuser for. On the server: register commands, permissions, settings, UI and routes
/// (in Start), read a command's arguments and reply (in OnCommand), read settings, ranks and punishments, cancel the
/// event being handled, and message players. On a player's machine only <see cref="Run"/> and <see cref="Ask"/> work:
/// they ask the server, which checks everything again. The public members are the contract and change only with
/// <see cref="ApiVersion"/>; internal ones belong to Superuser and can change with any version.
/// </summary>
public static class Superuser
{
	/// <summary>The version of the addon API this Superuser has.</summary>
	public const int ApiVersion = SuperuserModulePlan.CurrentApi;

	/// <summary>
	/// On a player's machine: sends a command line for that player, as if they typed it, and shows them the answer
	/// (<c>caller</c> is ignored). On the server: runs it for the player whose command or request you are handling, and
	/// for nobody else. To act on your own there, use <see cref="SuperuserModule.AsServer"/>.
	/// </summary>
	public static void Run( Connection caller, string line )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null ) throw new Exception( "Superuser isn't running in this scene." );
		if ( host.State is null )
		{
			host.Ask( SuperuserRequest.Write( Guid.NewGuid().ToString(), line ?? "" ) );
			return;
		}
		if ( caller is null || caller != host.State.Modules.ActingCaller )
			throw new Exception( "On the server, Run works only for the player whose command or request you are handling. Use AsServer() to act on your own." );
		var addons = host.State.Modules.Addons;
		if ( addons.TooDeep ) throw new Exception( "Too many commands started one another." );
		addons.Depth++;
		try
		{
			var result = SuperuserCommandRunner.Run( host.State, host, caller, line );
			host.SendAnswer( caller, SuperuserCommandRunner.ResultJson( "", result ) );
		}
		finally { addons.Depth--; }
	}

	/// <summary>
	/// Runs a command line as <paramref name="caller"/> on the host, as <see cref="Run"/> does, and returns its answer
	/// as JSON: {"id","outcome","text"} plus "undo" (lines, '\n' between them) when it can be undone. For a module page
	/// that answers its own staff with the real reason, also when the command was refused before the module ran.
	/// </summary>
	internal static string RunAnswer( Connection caller, string line )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || host.State is null ) throw new Exception( "Superuser isn't running on this machine." );
		var result = SuperuserCommandRunner.Run( host.State, host, caller, line );
		return SuperuserCommandRunner.ResultJson( "", result );
	}

	const int MostReason = 256;
	const int MostLabel = 32;

	/// <summary>
	/// Kicks an online player as the server (host only): /kick's checks (the target's rank), journal, audit and
	/// moderation history, as if the console typed it, with <c>actorLabel</c> (e.g. your module's title) as the actor in
	/// the audit. The reason may hold any text; control characters become spaces. Null when they were kicked, else why
	/// not in plain words.
	/// </summary>
	internal static string Kick( Connection player, string reason, string actorLabel )
	{
		var id = SuperuserHostState.PlayerId( player );
		if ( id is null ) return "There is no player to kick, or their Steam ID couldn't be read.";
		return RunAs( actorLabel, Tokens( "kick", id, "", reason ) );
	}

	/// <summary>
	/// Bans a player by Steam ID, online or not, for <c>seconds</c> (0 for good), as the server (host only), the same
	/// way as <see cref="Kick"/>: /ban's checks, journal, audit, moderation history and ban screen. Null when banned,
	/// else why not in plain words.
	/// </summary>
	internal static string Ban( string steamId, long seconds, string reason, string actorLabel )
	{
		if ( !SuperuserSteamId.IsValid( steamId ) ) return $"'{steamId}' isn't a Steam ID.";
		if ( seconds < 0 ) return "A ban can't last less than nothing.";
		var length = seconds == 0 ? SuperuserDuration.Permanent() : SuperuserDuration.OfSeconds( seconds );
		return RunAs( actorLabel, Tokens( "ban", steamId, length.Text(), reason ) );
	}

	static List<string> Tokens( string command, string target, string length, string reason )
	{
		var tokens = new List<string> { command, target };
		if ( length != "" ) tokens.Add( length );
		var text = Plain( reason, MostReason );
		if ( text != "" ) tokens.Add( text );
		return tokens;
	}

	static string RunAs( string actorLabel, List<string> tokens )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || host.State is null ) throw new Exception( "This part of Superuser runs on the host only." );
		var label = Plain( actorLabel, MostLabel );
		var result = SuperuserCommandRunner.RunAs( host.State, host, label == "" ? "Console" : label, tokens );
		Log.Info( "Superuser: " + result.Message );
		return result.Outcome == "success" ? null : result.Message;
	}

	// Control characters become spaces; trimmed and cut to fit
	static string Plain( string text, int most )
	{
		var plain = new StringBuilder();
		foreach ( var character in text ?? "" )
		{
			if ( plain.Length >= most ) break;
			plain.Append( char.IsControl( character ) ? ' ' : character );
		}

		return plain.ToString().Trim();
	}

	/// <summary>Registers a command of the module being started; its permission must be Superuser's or the module's own.</summary>
	public static void Command( SuperuserCommandDescriptor command )
	{
		var state = State();
		var owner = state.Modules.Registering;
		if ( owner == "" ) throw new Exception( "Register commands in your module's Start()." );
		if ( command is null || !state.IsPermission( command.Permission ) )
			throw new Exception( $"/{command?.Name}: register its permission '{command?.Permission}' first with Superuser.Permission." );
		var problem = state.Dispatcher.Register( command, owner, false );
		if ( problem is not null ) throw new Exception( problem );
	}

	/// <summary>
	/// Registers a permission key of the module being started: &lt;module id&gt;.&lt;name&gt;, with a title and one line
	/// of help for the permissions page. <c>defaultRank</c> ("" for nobody, "player", "moderator" or "admin") is granted
	/// the key the first time this server ever sees it, and never again: owners change it like any grant afterwards.
	/// </summary>
	public static void Permission( string key, string title, string description, string defaultRank ) => Permission( key, title, description, defaultRank, "" );

	/// <summary>As <see cref="Permission(string, string, string, string)"/> with a category label for the ranks page.</summary>
	public static void Permission( string key, string title, string description, string defaultRank, string category )
	{
		var state = State();
		var owner = state.Modules.Registering;
		if ( owner == "" ) throw new Exception( "Register permissions in your module's Start()." );
		var addon = state.Modules.Entry( owner );
		if ( addon.External && addon.Declared != "" && !SuperuserAddonRules.List( addon.Declared ).Contains( key ) )
			throw new Exception( $"Add '{key}' to Permissions(): the owner approves that list." );
		var problem = state.RegisterPermission( owner, key, title, description, defaultRank );
		if ( problem is not null ) throw new Exception( problem );
		state.SetPermissionCategory( key, category );
	}

	// ---- UI, routes and sBreen: registered in Start, gone when the addon stops. Panels are named by their class

	/// <summary>
	/// A page in the menu's sidebar for staff holding <paramref name="permission"/> ("" any staff member).
	/// <paramref name="panel"/> names your class derived from <see cref="SuperuserPanel"/>; <paramref name="icon"/> is one of
	/// Superuser's icons ("" for the default). <paramref name="name"/> is one lowercase word, unique in your addon.
	/// </summary>
	public static void Page( string name, string title, string icon, string panel, string permission ) => View( SuperuserAddonView.Page, name, title, icon, panel, "", permission );

	/// <summary>A tab on every player's profile. The panel's <see cref="SuperuserPanel.SteamId"/> is that player.</summary>
	public static void ProfileTab( string name, string title, string panel, string permission ) => View( SuperuserAddonView.Profile, name, title, "", panel, "", permission );

	/// <summary>A card on the menu's Home page.</summary>
	public static void HomeCard( string name, string title, string panel, string permission ) => View( SuperuserAddonView.Home, name, title, "", panel, "", permission );

	/// <summary>Your own panel above the addon's settings, for staff who may see them. One for each addon.</summary>
	public static void SettingsPanel( string panel, string permission ) => View( SuperuserAddonView.Settings, "settings", "", "", panel, "", permission );

	/// <summary>A panel over the game for every player holding <paramref name="permission"/> ("" everyone), menu open or not. It lets the mouse through.</summary>
	public static void Hud( string name, string panel, string permission ) => View( SuperuserAddonView.Hud, name, "", "", panel, "", permission );

	/// <summary>
	/// An action on a player: a button on their profile and in their right-click menu. It opens the form of
	/// <paramref name="command"/>, one of your commands whose first argument is a player. Staff see it only when they
	/// may run the command on that player. Register the command first.
	/// </summary>
	public static void PlayerAction( string name, string title, string icon, string command )
	{
		var state = State();
		var descriptor = state.Dispatcher.Find( command );
		if ( descriptor is null || descriptor.Name != command || state.Dispatcher.OwnerOf( command ) != state.Modules.Registering )
			throw new Exception( $"Player action '{name}': register your command '{command}' first." );
		if ( descriptor.Arguments.Count == 0 || descriptor.Arguments[0].Kind != SuperuserArgumentKind.Player )
			throw new Exception( $"Player action '{name}': the first argument of /{command} must be a player." );
		View( SuperuserAddonView.Action, name, title, icon, "", command, "" );
	}

	static void View( string kind, string name, string title, string icon, string panel, string command, string permission )
	{
		var state = State();
		var owner = Registering( state, "UI" );
		if ( (permission ?? "") != "" && !state.IsPermission( permission ) ) throw new Exception( $"'{name}': register its permission '{permission}' first." );
		if ( kind != SuperuserAddonView.Action && (string.IsNullOrEmpty( panel ) || TypeLibrary.GetType( panel ) is null) )
			throw new Exception( $"'{name}': there is no class '{panel}'. Give the name of your class derived from SuperuserPanel." );
		var view = new SuperuserAddonView
		{
			Owner = owner, Kind = kind, Name = name ?? "", Title = SBChatText.Clean( title ?? "", 256 ), Icon = SuperuserIconGlyphs.Of( icon ?? "" ) == "" ? "module" : icon,
			Panel = panel ?? "", Command = command ?? "", Permission = permission ?? ""
		};
		var problem = state.Modules.Addons.Views.Register( view );
		if ( problem is not null ) throw new Exception( problem );
	}

	/// <summary>
	/// A request players' machines may send, answered by <see cref="SuperuserModule.OnAsk"/>. Superuser refuses a sender without
	/// <paramref name="permission"/> ("" lets every player ask), a body longer than <paramref name="maximumLength"/>
	/// (0 to 16384 characters), and one who asks more often than <paramref name="perMinute"/> (1 to 600).
	/// </summary>
	public static void Route( string name, string permission, int maximumLength, int perMinute )
	{
		var state = State();
		var owner = Registering( state, "routes" );
		if ( (permission ?? "") != "" && !state.IsPermission( permission ) ) throw new Exception( $"Route '{name}': register its permission '{permission}' first." );
		var problem = state.Modules.Addons.Routes.Register( owner, owner + "." + name, permission, maximumLength, perMinute );
		if ( problem is not null ) throw new Exception( problem );
	}

	/// <summary>
	/// On a player's machine: asks an addon's route on the server. <paramref name="route"/> is &lt;addon id&gt;.&lt;name&gt;.
	/// <paramref name="answered"/> gets true and the answer, or false and why not. It is called once, also when the server never answers.
	/// </summary>
	public static void Ask( string route, string body, System.Action<bool, string> answered )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null ) throw new Exception( "Superuser isn't running in this scene." );
		host.Addons.Ask( host, route, body, answered );
	}

	/// <summary>
	/// A function sBreen modules can call: exports.call( "id@1.0.0+/name", data ). <see cref="SuperuserModule.OnFunction"/>
	/// answers it. Your Version() must be three numbers.
	/// </summary>
	public static void Function( string name ) => Offer( name, true );

	/// <summary>An event sBreen modules can listen to: on( "hook:id@1.0.0+/name" ). Send it with <see cref="SuperuserModule.Raise"/>.</summary>
	public static void Event( string name ) => Offer( name, false );

	static void Offer( string name, bool function )
	{
		var state = State();
		var problem = state.Modules.Addons.Offer( state.Modules.Entry( Registering( state, "functions and events" ) ), name, function );
		if ( problem is not null ) throw new Exception( problem );
	}

	static string Registering( SuperuserHostState state, string what )
	{
		var owner = state.Modules.Registering;
		if ( owner == "" || !state.Modules.Entry( owner ).External ) throw new Exception( $"Register {what} in your addon's Start()." );
		return owner;
	}

	// ---- Settings: declared in Start, changed only by staff (set, reset, preset), read here

	/// <summary>
	/// Declares a setting of the module being started. <c>key</c>: &lt;module id&gt;.&lt;name&gt;. <c>kind</c>: bool,
	/// number, integer, choice (<c>choices</c> comma separated), text (at most 256 characters) or list (comma separated,
	/// at most 64 items). <c>min</c>/<c>max</c> bound numbers and integers. <c>group</c> heads it on the settings page;
	/// <c>section</c> "" shows it in the module's own section, "settings" on the shared page. Advanced ones are folded.
	/// Staff may change it with admin.settings.edit or admin.settings.&lt;key&gt;; saved values outlive restarts.
	/// </summary>
	public static void Setting( string key, string kind, string defaultValue, double min, double max, string choices, string group, string section,
		string title, string description, bool advanced )
	{
		var state = State();
		var owner = state.Modules.Registering;
		if ( owner == "" ) throw new Exception( "Declare settings in your module's Start()." );
		state.Settings.Registry.Declare( new SuperuserSettingDefinition( owner, key, kind, defaultValue, min, max, choices, group, section, title, description, advanced ),
			state.Data.Settings );
	}

	/// <summary>
	/// Drops a saved server value or rank override that is still the old stand-in (such as "0" or "-1"), so the
	/// setting's declared default is what gets saved and shown. Call it in Start, immediately after <see cref="Setting"/>.
	/// </summary>
	internal static void ReplaceSentinel( string key, string sentinel )
	{
		var state = State();
		var owner = state.Modules.Registering;
		if ( owner == "" || string.IsNullOrEmpty( sentinel ) ) return;
		var saved = state.Data.Settings.Find( owner );
		if ( saved is null ) return;
		var changed = false;
		if ( saved.Value( key ) == sentinel )
		{
			saved.Set( key, "", null );
			changed = true;
		}

		foreach ( var rank in saved.OverrideRanks( key ) )
		{
			if ( saved.Override( key, rank ) != sentinel ) continue;
			saved.Set( key, rank, null );
			changed = true;
		}

		if ( !changed ) return;
		state.Data.Settings.Mark( owner );
		state.Settings.Registry.Refresh( state.Data.Settings, key );
		state.Settings.Changed();
	}

	/// <summary>The module's saved value for <paramref name="key"/>, or null when that key was never written.</summary>
	internal static string SavedValue( string key )
	{
		var state = State();
		var saved = state.Data.Settings.Find( state.Modules.Registering );
		return saved is null ? null : saved.Value( key );
	}

	/// <summary>Writes <paramref name="value"/> as the module's saved server value and refreshes that key when it is declared.</summary>
	internal static void KeepSaved( string key, string value )
	{
		var state = State();
		var owner = state.Modules.Registering;
		if ( owner == "" ) return;
		var saved = state.Data.Settings.Module( owner );
		saved.Set( key, "", value );
		state.Data.Settings.Mark( owner );
		if ( state.Settings.Registry.Definition( key ) is not null ) state.Settings.Registry.Refresh( state.Data.Settings, key );
		state.Settings.Changed();
	}

	/// <summary>A value of one of the module's settings in a built-in preset (lenient, standard, strict...), in Start after the setting.</summary>
	public static void SettingPreset( string preset, string key, string value )
	{
		var state = State();
		var owner = state.Modules.Registering;
		if ( owner == "" ) throw new Exception( "Declare presets in your module's Start()." );
		state.Settings.Registry.DeclarePreset( owner, preset, key, value );
	}

	/// <summary>The server's value of a setting as text ("true"/"false", a plain decimal, a choice, text, a comma-separated list).</summary>
	public static string SettingValue( string key ) => State().Settings.Registry.Value( key );

	public static bool SettingBool( string key ) => State().Settings.Registry.Value( key ) == "true";

	/// <summary>A number or integer setting (a bool reads 1 or 0).</summary>
	public static double SettingNumber( string key ) => State().Settings.Registry.Number( key );

	/// <summary>
	/// The value for this player: "owner" for owners, then the groups they are in (highest immunity first), then the
	/// ranks those groups inherit, then "player" for someone in no group. The first rank with a value of its own wins;
	/// otherwise the server's saved default.
	/// </summary>
	public static string SettingFor( string key, Connection player )
	{
		var state = State();
		return state.Settings.Registry.ValueFor( key, state.Settings.Ranks( state, player ) );
	}

	public static bool SettingBoolFor( string key, Connection player ) => SettingFor( key, player ) == "true";

	public static double SettingNumberFor( string key, Connection player )
	{
		var state = State();
		return state.Settings.Registry.NumberFor( key, state.Settings.Ranks( state, player ) );
	}

	/// <summary>Every rank id, highest immunity first (ties by id): "owner" first, then the groups.</summary>
	public static List<string> Ranks()
	{
		var groups = State().Data.Ranks.Groups();
		groups.Sort( ( a, b ) => a.Immunity != b.Immunity ? b.Immunity.CompareTo( a.Immunity ) : string.CompareOrdinal( a.Id, b.Id ) );
		var ids = new List<string> { SuperuserGroup.OwnerId };
		foreach ( var group in groups ) ids.Add( group.Id );
		return ids;
	}

	/// <summary>The ranks with a value of their own for this setting (rank id to value); the rest follow the server's.</summary>
	public static Dictionary<string, string> SettingOverrides( string key ) => State().Settings.Registry.Overrides( key );

	// ---- Players seen: what the host keeps of everyone who joined (name, sessions, playtime), host only

	/// <summary>Every player the server has seen (at most 1,500, the most recent kept): Steam ID to seconds played, the session under way included.</summary>
	public static Dictionary<string, long> Playtimes()
	{
		var all = State().Menu.Seen.All();
		var now = SuperuserHostState.Now();
		var times = new Dictionary<string, long>();
		for ( int i = 0; i < all.Count && i < SuperuserSeenBook.MaximumPlayers; i++ )
		{
			var player = all[i];
			times[player.SteamId] = player.Playtime + (player.Since > 0L && now > player.Since ? now - player.Since : 0L);
		}

		return times;
	}

	/// <summary>A seen player's last name ("" when never seen).</summary>
	public static string SeenName( string steamId )
	{
		var player = State().Menu.Seen.Player( steamId );
		return player is null ? "" : player.Name;
	}

	/// <summary>Seconds played here in total, the session under way included; -1 when never seen.</summary>
	public static long Playtime( string steamId )
	{
		var player = State().Menu.Seen.Player( steamId );
		if ( player is null ) return -1L;
		var now = SuperuserHostState.Now();
		return player.Playtime + (player.Since > 0L && now > player.Since ? now - player.Since : 0L);
	}

	/// <summary>Seconds of the session under way; 0 when they aren't playing now.</summary>
	public static long SessionTime( string steamId )
	{
		var player = State().Menu.Seen.Player( steamId );
		if ( player is null || player.Since <= 0L ) return 0L;
		return Math.Max( 0L, SuperuserHostState.Now() - player.Since );
	}

	/// <summary>Whether the player holds a rank for a length of time now (it ends on its own and puts their old rank back).</summary>
	public static bool HasTemporaryRank( string steamId )
	{
		var user = State().Data.Ranks.User( steamId );
		return user is not null && user.IsTemporary;
	}

	/// <summary>How many times they joined; 0 when never seen.</summary>
	public static int Sessions( string steamId )
	{
		var player = State().Menu.Seen.Player( steamId );
		return player is null ? 0 : player.Sessions;
	}

	/// <summary>When they were last seen (UTC Unix seconds, now while they play); 0 when never seen.</summary>
	public static long LastSeen( string steamId )
	{
		var player = State().Menu.Seen.Player( steamId );
		if ( player is null ) return 0L;
		return player.Since > 0L ? SuperuserHostState.Now() : player.Last;
	}

	/// <summary>
	/// The module's first preset (built-in, then saved) that the current values in <c>group</c> ("" for all) match, or
	/// "" when none does (custom). Settings a preset leaves out don't count.
	/// </summary>
	internal static string SettingPresetOf( string module, string group )
	{
		var state = State();
		return state.Settings.Registry.PresetOf( module, group, state.Data.Settings );
	}

	// ---- Tables: typed rows in store.db. Not JSON. columns and kinds are text, int, or bool.

	/// <summary>Writes one row. Null when saved, else why not. The first write defines the columns.</summary>
	internal static string RowPut( string table, string id, List<string> columns, List<string> kinds, List<string> cells )
	{
		if ( !SuperuserKey.IsValid( table ) || !SuperuserKey.IsValid( id ) ) return "The table and the row must be lowercase keys.";
		string schema;
		string row;
		try
		{
			schema = SuperuserRows.Schema( columns, kinds );
			row = SuperuserRows.Row( columns, kinds, cells );
		}
		catch ( Exception e )
		{
			return e.Message;
		}

		var state = State();
		var schemaPath = "superuser/tables/" + table + "/_schema.row";
		var have = state.Store.Read( schemaPath );
		if ( have != null && have != schema ) return "That table's columns don't match the ones already saved.";
		if ( have == null )
		{
			var problem = state.Store.Write( schemaPath, schema );
			if ( problem != null ) return problem;
		}
		return state.Store.Write( "superuser/tables/" + table + "/" + id + ".row", row );
	}

	/// <summary>One row's cells, or null when the table or the row is missing.</summary>
	internal static List<string> RowGet( string table, string id )
	{
		if ( !SuperuserKey.IsValid( table ) || !SuperuserKey.IsValid( id ) ) return null;
		var state = State();
		var schema = state.Store.Read( "superuser/tables/" + table + "/_schema.row" );
		if ( schema == null ) return null;
		var columns = new List<string>();
		var kinds = new List<string>();
		SuperuserRows.Columns( schema, columns, kinds );
		var row = state.Store.Read( "superuser/tables/" + table + "/" + id + ".row" );
		return row == null ? null : SuperuserRows.Cells( row, columns.Count );
	}

	/// <summary>The row ids in a table, not including its column list.</summary>
	internal static List<string> RowIds( string table )
	{
		var ids = new List<string>();
		if ( !SuperuserKey.IsValid( table ) ) return ids;
		foreach ( var name in State().Store.Files( "superuser/tables/" + table ) )
		{
			if ( name == "_schema.row" || !name.EndsWith( ".row" ) ) continue;
			ids.Add( name.Substring( 0, name.Length - 4 ) );
		}
		return ids;
	}

	// ---- Module files: "<module id>.<name>", a JSON object of at most 512 KB, at most 256 files a module

	/// <summary>A module file's JSON object, or null when it was never written. Throws in plain words when it can't be read.</summary>
	internal static string ModuleRead( string name )
	{
		var state = State();
		var parts = ModuleFile( state, name );
		return state.ReadModuleData( parts[0], parts[1] );
	}

	/// <summary>
	/// Whether the OnJoin a module is hearing repeats an earlier one: the modules restarted (one was turned on or off,
	/// scripts were republished) and hear every player who is already online again. What a player should get once per
	/// visit (a welcome, a join announcement) skips these.
	/// </summary>
	public static bool JoinRepeats() => State().Rejoining;

	/// <summary>Saves a module file (journaled, A/B copies, read back). Null when saved, else why not in plain words.</summary>
	internal static string ModuleWrite( string name, string json )
	{
		if ( json is null ) return "Nothing to write: use ModuleDelete to remove a file.";
		var state = State();
		var parts = SuperuserModuleData.Split( name );
		if ( parts is null || !state.Modules.Has( parts[0] ) ) return $"'{name}' must be <module id>.<file name> of an installed module.";
		return state.WriteModuleData( parts[0], parts[1], json );
	}

	/// <summary>Removes a module file. Null when it is gone, else why not.</summary>
	internal static string ModuleDelete( string name )
	{
		var state = State();
		var parts = SuperuserModuleData.Split( name );
		if ( parts is null || !state.Modules.Has( parts[0] ) ) return $"'{name}' must be <module id>.<file name> of an installed module.";
		return state.WriteModuleData( parts[0], parts[1], null );
	}

	/// <summary>
	/// Keeps the text of a module file the module can't read in superuser/damaged/modules/&lt;module&gt;/ (the newest
	/// <see cref="SuperuserBackups.KeptModuleDamaged"/> per module are kept), so the module may then remove the file
	/// without losing it. Null when kept, else why not.
	/// </summary>
	internal static string ModuleKeepDamaged( string name, string text )
	{
		var state = State();
		var parts = SuperuserModuleData.Split( name );
		if ( parts is null || !state.Modules.Has( parts[0] ) ) return $"'{name}' must be <module id>.<file name> of an installed module.";
		var problem = SuperuserModuleData.NameProblem( parts[0], parts[1] );
		if ( problem is not null ) return problem;
		if ( string.IsNullOrEmpty( text ) || text.Length > SuperuserModuleData.MaximumLength ) return "Nothing to keep, or too large to keep.";
		return SuperuserBackups.KeepModuleDamaged( state.Store, parts[0], parts[1], text, SuperuserHostState.Now() );
	}

	/// <summary>The names of a module's files (without the module id), sorted.</summary>
	internal static List<string> ModuleFiles( string module )
	{
		var state = State();
		if ( !state.Modules.Has( module ) ) throw new Exception( $"There is no module '{module}'." );
		return state.Data.ModuleData.Names( state.Store, module );
	}

	static List<string> ModuleFile( SuperuserHostState state, string name )
	{
		var parts = SuperuserModuleData.Split( name );
		if ( parts is null || !state.Modules.Has( parts[0] ) ) throw new Exception( $"'{name}' must be <module id>.<file name> of an installed module." );
		return parts;
	}

	/// <summary>
	/// Registers a menu list of the module being started (&lt;module id&gt;.&lt;name&gt;): staff holding
	/// <paramref name="permission"/> ("" any staff member) can page it in the menu, answered by the module's MenuPage.
	/// </summary>
	internal static void MenuList( string list, string permission )
	{
		var state = State();
		var owner = state.Modules.Registering;
		if ( owner == "" ) throw new Exception( "Register menu lists in your module's Start()." );
		if ( (permission ?? "") != "" && !state.IsPermission( permission ) ) throw new Exception( $"Menu list '{list}': register its permission '{permission}' first." );
		var problem = state.Menu.RegisterList( owner, list, permission );
		if ( problem is not null ) throw new Exception( problem );
		state.StaffKeysChanged();
	}

	/// <summary>Stamp a new investigation event once, not when loading history or reviewing an existing event.</summary>
	internal static long LogArrival() => State().Menu.Audit.NextArrival;

	/// <summary>One of the module's menu lists changed (host only, any time): staff showing it fetch their page again.</summary>
	internal static void MenuChanged( string list )
	{
		var state = State();
		if ( state.Menu.ListOwner( list ) is not null ) state.Menu.Bump( list );
	}

	/// <summary>A module's player badge or profile controls changed. Refresh open profiles, not the roster.</summary>
	internal static void PlayerProfileChanged() => State().Menu.Bump( "profile" );

	/// <summary>
	/// Puts a problem on Home for staff holding <paramref name="permission"/> ("" any staff member), until cleared or the
	/// module stops (host only, any time): an id starting with the module's id and a dot (the same id replaces), "red"
	/// or "amber", one line of title and one of detail, and where Home's click goes (a section id and a key). At most 16 a module.
	/// </summary>
	public static void MenuProblem( string id, string permission, string severity, string title, string detail, string section, string key )
	{
		var state = State();
		var owner = (id ?? "").Contains( '.' ) ? id.Substring( 0, id.IndexOf( '.' ) ) : "";
		if ( state.Modules.Entries().All( entry => entry.Id != owner ) ) throw new Exception( $"Problem id '{id}' must start with your module's id and a dot." );
		var problem = new SuperuserMenuModuleProblem();
		problem.Id = id;
		problem.Owner = owner;
		problem.Permission = permission ?? "";
		problem.Severity = severity ?? "";
		problem.Title = Clip( title );
		problem.Detail = Clip( detail );
		problem.Section = section ?? "";
		problem.Key = key ?? "";
		var refused = state.Menu.Problem( problem );
		if ( refused is not null ) throw new Exception( refused );
	}

	public static void MenuProblemClear( string id )
	{
		State().Menu.ClearProblem( id ?? "" );
	}

	static string Clip( string text )
	{
		var value = text ?? "";
		return value.Length > 256 ? value.Substring( 0, 256 ) : value;
	}

	/// <summary>Adds a line to the answer of the command being run.</summary>
	public static void Reply( string text ) => Invocation().Reply( text );

	/// <summary>
	/// The command being run didn't do what was asked: <c>outcome</c> is an audit outcome other than success (nochange,
	/// invalid, notfound, unsupported, cancelled, failed, conflict, ...; anything else is recorded as failed) and
	/// <c>text</c> says why in plain words. The audit and the answer carry it; the first refusal counts.
	/// </summary>
	public static void Refuse( string outcome, string text )
	{
		Invocation().Refuse( outcome, text );
	}

	/// <summary>A command line (no / prefix) that undoes what the command being run did; the admin's Undo runs it. Several may be given.</summary>
	public static void Undo( string line )
	{
		Invocation().Undo( line );
	}

	/// <summary>Names a player the command acted on that no player argument names, for its audit entry (and the player's history).</summary>
	public static void Target( string steamId )
	{
		Invocation().Target( steamId );
	}

	public static bool HasArg( string name ) => Invocation().Arguments.Has( name );
	public static string ArgText( string name ) => Invocation().Arguments.Text( name );
	public static long ArgInteger( string name ) => Invocation().Arguments.Integer( name );
	public static double ArgNumber( string name ) => Invocation().Arguments.Number( name );
	public static bool ArgBoolean( string name ) => Invocation().Arguments.Boolean( name );

	/// <summary>A duration argument in seconds; 0 when permanent.</summary>
	public static long ArgSeconds( string name ) => Invocation().Arguments.Duration( name ).Seconds;

	/// <summary>The Steam ID a player argument named.</summary>
	public static string ArgPlayer( string name ) => Invocation().Arguments.Player( name );

	/// <summary>The online player a player argument named, or null when they aren't online or are hidden from the caller (<see cref="IsHidden"/>).</summary>
	public static Connection ArgConnection( string name )
	{
		var steamId = ArgPlayer( name );
		return IsHidden( steamId, Invocation().Caller ) ? null : State().FindPlayer( steamId );
	}

	/// <summary>
	/// Whether the player with this Steam ID is hidden from <c>viewer</c> (host only): vanished, and the viewer doesn't
	/// hold admin.vanish. The console (null) sees everyone. Treat a hidden player as offline in anything the viewer
	/// reads: never resolve them to a live connection or name for such a viewer.
	/// </summary>
	public static bool IsHidden( string steamId, Connection viewer )
	{
		var state = State();
		if ( viewer is null || !state.Vanish.IsVanished( steamId ) ) return false;
		var id = SuperuserHostState.PlayerId( viewer );
		return id is null || !state.Vanish.MayFind( state, id );
	}

	/// <summary>Cancels the event being handled (damage, spawn, tool, physgun, carry).</summary>
	public static void Cancel() => State().Cancel();

	/// <summary>Host-side admin gate for cooperating addons. Never substitutes for a network host check.</summary>
	public static bool IsAdmin( Connection player ) => HasGamePermission( player, "admin" );

	/// <summary>Game permissions for addon code. Native grants stay valid; Superuser ranks may additionally
	/// grant native.admin or native.&lt;permission&gt; while Sandbox permissions is enabled.</summary>
	public static bool HasGamePermission( Connection player, string permission )
	{
		if ( !SuperuserHost.IsHostMachine() || player is null || !SuperuserKey.IsValid( "native." + permission ) || permission == "superuser.delegated" ) return false;
		var host = SuperuserHost.Find( Game.ActiveScene );
		var state = host is null ? null : host.State;
		var id = SuperuserHostState.PlayerId( player );
		if ( (state is null || !state.IsReady || !state.Resolver.Testing( id )) && (player.IsHost || player.HasPermission( "admin" ) || player.HasPermission( permission )) ) return true;
		return id is not null && state is not null && state.IsReady && (state.Has( id, "native.admin" ) || state.Has( id, "native." + permission ));
	}

	/// <summary>Whether the player holds a permission (exact key).</summary>
	public static bool Has( Connection player, string permission )
	{
		var id = SuperuserHostState.PlayerId( player );
		if ( id is null ) return false;
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || host.State is null ) throw new Exception( "This part of Superuser runs on the host only." );
		return host.State.Has( id, permission ) || ((host.State.Resolver is null || !host.State.Resolver.Testing( id ))
			&& host.State.IsPermission( permission ) && host.State.IsRuntimeOwner( host.Adapter, player ));
	}

	/// <summary>
	/// Marks an object the module created for itself as its own, so the game's map cleanup leaves it (and everything
	/// under it) alone: it is flagged <see cref="GameObjectFlags.Hidden"/>, which also keeps it out of the editor's
	/// hierarchy. Call it on the host whenever the module creates the object. Never give such an object an owner
	/// (Sandbox's Ownable): a player's cleanup removes what they own.
	/// </summary>
	public static void Own( GameObject target )
	{
		if ( target is null || !target.IsValid() ) throw new Exception( "Superuser.Own needs a valid object." );
		target.Flags = target.Flags | GameObjectFlags.Hidden;
	}

	/// <summary>
	/// Whether the player with this Steam ID holds a permission (exact key), online or not: from the saved ranks and
	/// owners, plus the owners who are online now (a listen host, the game's admins). False for anything but a Steam ID.
	/// </summary>
	public static bool HasPlayer( string steamId, string permission )
	{
		return SuperuserSteamId.IsValid( steamId ) && State().Has( steamId, permission );
	}

	/// <summary>Whether the actor may use a permission against the player with this Steam ID (rank and immunity).</summary>
	public static bool MayAct( Connection actor, string permission, string target )
	{
		var id = SuperuserHostState.PlayerId( actor );
		var state = State();
		return id is not null && state.Resolver is not null && state.Resolver.MayAct( id, permission, target ).IsAllowed;
	}

	/// <summary>
	/// Tells every module (<see cref="SuperuserModule.OnMoved"/>) that your module just moved this player on purpose: a
	/// teleport, a push. Host only; does nothing elsewhere.
	/// </summary>
	public static void Moved( Connection player )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( player is null || host is null || host.State is null ) return;
		host.State.Modules.Moved( player );
	}

	/// <summary>
	/// The ranks whose per-rank values apply to the player, the one that wins first: "owner" for owners, then the groups
	/// they are in at their highest level, then their parents, "player" for
	/// those in none. The same ranks <see cref="SettingFor"/> reads. Null when they aren't a player. The list is shared:
	/// don't change it, and read it again after ranks change (a rank edit gives a new list) instead of keeping it.
	/// </summary>
	public static List<string> RanksOf( Connection player )
	{
		var state = State();
		return state.Settings.Ranks( state, player );
	}

	/// <summary>Highest direct ranks only, without parent groups. Owners return only owner; unranked players only player.
	/// Host only. Null for non-players; don't modify or retain the shared list.</summary>
	public static List<string> DirectRanksOf( Connection player )
	{
		var state = State();
		var id = state.Settings.PlayerId( player );
		return id is null || state.Resolver is null ? null : state.Resolver.DirectRanks( id );
	}

	/// <summary>Whether a rank exists on this server: one of its groups (player included), or "owner".</summary>
	public static bool IsRank( string id )
	{
		if ( id == SuperuserGroup.OwnerId ) return true;
		return State().Data.Ranks.Group( id ) is not null;
	}

	/// <summary>
	/// Whether <paramref name="actor"/> may decide things for a whole rank: true for the console (null) and owners;
	/// otherwise the rank must be a group below the actor's level ("owner" never is). The rule per-rank settings use.
	/// </summary>
	public static bool RankBelow( Connection actor, string rank )
	{
		if ( actor is null ) return true;
		var id = SuperuserHostState.PlayerId( actor );
		var state = State();
		if ( id is null || state.Resolver is null ) return false;
		var mine = state.Resolver.RankGroup( id );
		if ( mine == SuperuserGroup.OwnerId || mine == SuperuserRankResolver.Console ) return true;
		if ( rank == SuperuserGroup.OwnerId || state.Data.Ranks.Group( rank ) is null ) return false;
		return state.Resolver.GroupLevel( rank ) < state.Resolver.Immunity( id );
	}

	// ---- Players and punishments. These answer for the server and hold nothing back: check IsHidden before you show a player to someone

	/// <summary>The Steam ID of a connection as Superuser writes it, or null when it isn't a player.</summary>
	public static string SteamIdOf( Connection player ) => SuperuserHostState.PlayerId( player );

	/// <summary>Everyone online, hidden staff included.</summary>
	public static List<Connection> Players() => State().Players();

	/// <summary>The online player with this Steam ID, or null. Hidden staff are found too.</summary>
	public static Connection FindPlayer( string steamId ) => State().FindPlayer( steamId );

	/// <summary>A player's highest rank by its ID, online or not: "owner", a group, or "player".</summary>
	public static string RankOf( string steamId ) => SuperuserSteamId.IsValid( steamId ) ? State().Resolver.RankGroup( steamId ) : SuperuserRanks.PlayerGroup;

	/// <summary>The ban ("ban") or gag ("gag") in force on a player now, or null.</summary>
	public static SuperuserPunishment ActivePunishment( string steamId, string kind )
	{
		if ( kind != "ban" && kind != "gag" ) throw new Exception( "Only \"ban\" and \"gag\" can be in force." );
		var now = SuperuserHostState.Now();
		var record = State().Data.Ledger.Active( steamId, kind == "ban" ? SuperuserModerationKind.Ban : SuperuserModerationKind.VoiceGag, now );
		return record is null ? null : new SuperuserPunishment( record, now );
	}

	/// <summary>A player's punishments and notes, newest first, at most 100. Notes are for staff only.</summary>
	public static List<SuperuserPunishment> Punishments( string steamId )
	{
		var now = SuperuserHostState.Now();
		var found = new List<SuperuserPunishment>();
		var ledger = State().Data.Ledger;
		for ( int page = 0; page * SuperuserModerationLedger.PageSize < 100; page++ )
		{
			var rows = ledger.History( steamId, page ).Records;
			foreach ( var record in rows ) found.Add( new SuperuserPunishment( record, now ) );
			if ( rows.Count < SuperuserModerationLedger.PageSize ) break;
		}
		return found;
	}

	/// <summary>One punishment by its full ID, or null.</summary>
	public static SuperuserPunishment Punishment( string id )
	{
		var record = State().Data.Ledger.ById( id );
		return record is null ? null : new SuperuserPunishment( record, SuperuserHostState.Now() );
	}

	/// <summary>A line in the chat of every online staff member who reads the audit log, also kept for those who join later.</summary>
	public static void NotifyStaff( string text )
	{
		var state = State();
		state.InformStaff( SuperuserHost.Find( Game.ActiveScene ), SBChatText.Clean( text ?? "", 256 ) );
	}

	/// <summary>A line in the player's chat box.</summary>
	public static void Notify( Connection player, string text )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is not null && host.State is not null ) host.State.Notify( host, player, text );
	}

	/// <summary>
	/// Adds a line about a player online now to their join alert ("CAnticheat: 3 flags in the last 24 h."), e.g. from
	/// OnJoin, seen by staff holding <c>permission</c> (the module's own review key, e.g. CAnticheat's; or
	/// admin.players.history): they hear it, and it shows in /alerts with what Superuser found (an ended ban, warning
	/// points, a ban-evasion score) while the player is online. Lines of one frame go out as one notice. Null when kept
	/// (or join alerts are off), else why not.
	/// </summary>
	public static string JoinAlert( Connection player, string text, string permission )
	{
		var state = State();
		var id = SuperuserHostState.PlayerId( player );
		if ( id is null ) return "That connection isn't a player.";
		if ( !SuperuserKey.IsValid( permission ) ) return $"'{permission}' isn't a permission key.";
		return state.JoinWatch.Flag( state, id, text, permission, true );
	}

	/// <summary>Physgun grabs and hand pickups of this object reach the modules, where the game has them (players are always watched).</summary>
	public static void Watch( GameObject target )
	{
		State();
		var host = SuperuserHost.Find( Game.ActiveScene );
		var adapter = host.Adapter;
		if ( adapter is not null ) adapter.Watch( target );
	}

	/// <summary>
	/// Asks a player's machine for a screenshot of what their game shows (on the host), e.g. as evidence for a flag.
	/// The id of the screenshot to come, or null when it can't be asked now (not online, one already on its way,
	/// asked too often). The host keeps it with "Taken by: Module" and the reason; staff with
	/// admin.players.screenshot open it by id. It shows the game's own rendered frame; a client that never answers is
	/// recorded as "no answer". Follow it with <see cref="ScreenshotStatus"/>.
	/// </summary>
	internal static string RequestScreenshot( Connection target, string reason )
	{
		var state = State();
		var host = SuperuserHost.Find( Game.ActiveScene );
		var request = state.Screenshots.Request( state, host, null, "Module", target, reason );
		if ( request is null ) return null;
		state.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, SuperuserRankResolver.Console, "Module", SuperuserScreenshots.Command, request.Id,
			new List<string> { request.Target }, "success", "A module asked for a screenshot: " + request.Reason );
		return request.Id;
	}

	/// <summary>
	/// Where a screenshot is: "waiting" (asked, not here yet), "ok" (kept with its image), "noanswer", "left" (the
	/// player left first), "failed", or "" for an id the host doesn't keep (never asked, or removed since).
	/// </summary>
	internal static string ScreenshotStatus( string id ) => State().Screenshots.Status( id );

	/// <summary>
	/// <see cref="RequestScreenshot"/> without an audit entry, for a module's routine captures that it throws away
	/// with <see cref="DiscardScreenshot"/> (the audit log would hold nothing else). Null when refused.
	/// </summary>
	internal static string RequestRoutineScreenshot( Connection target, string reason )
	{
		var state = State();
		// Its own name: routine captures never use up the budget a module's flag screenshots share
		var request = state.Screenshots.Request( state, SuperuserHost.Find( Game.ActiveScene ), null, "Routine", target, reason );
		return request is null ? null : request.Id;
	}

	/// <summary>Removes a kept screenshot a module asked for and no longer needs. False when it isn't kept.</summary>
	internal static bool DiscardScreenshot( string id )
	{
		var state = State();
		return state.Screenshots.Discard( state, id );
	}

	/// <summary>
	/// Whether Superuser runs on this machine as the host and has loaded its data. A module's object can be on the host
	/// before that (a player who took over a player-hosted game gets the old host's objects with the scene): make the
	/// module's host state only once this is true, or it can't read its files or settings.
	/// </summary>
	public static bool IsReady()
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		return host is not null && host.State is not null && host.State.IsReady;
	}

	internal static SuperuserHostState State()
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || host.State is null ) throw new Exception( "This part of Superuser runs on the host only." );
		return host.State;
	}

	static SuperuserInvocation Invocation()
	{
		var invocation = State().Invocation;
		if ( invocation is null ) throw new Exception( "Command arguments and replies only exist while your module's OnCommand runs." );
		return invocation;
	}
}
