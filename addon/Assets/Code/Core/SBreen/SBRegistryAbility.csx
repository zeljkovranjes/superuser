/// <summary>The same owner-facing review for a listing and a locally compiled release.</summary>
public sealed class SBRegistryAbility
{
	public const int Shows = 0;
	public const int Changes = 1;
	public const int Stores = 2;
	public const int Modules = 3;
	public const int Staff = 4;
	public const int Groups = 5;
	public readonly string Name;
	public int Group = Changes;
	public bool Risky;
	public bool Unknown;
	public string Switch = "Disable this module";
	public string Explanation;

	public static string Heading( int group )
	{
		if ( group == Shows ) return "What it shows";
		if ( group == Changes ) return "What it changes in your game";
		if ( group == Stores ) return "What it stores and who can see it";
		if ( group == Modules ) return "Which modules it works with";
		return "What staff actions it can start";
	}

	public SBRegistryAbility( string name, bool image = false )
	{
		Name = name;
		Explanation = Describe( name, image );
		Unknown = string.IsNullOrEmpty( Explanation );
		if ( Unknown ) Explanation = "Unknown ability: " + name;
		if ( Unknown || Group == Staff || SBRegistryEntry.Tone( name ) == "heavy" ) Risky = true;
	}

	string Show( string area, string text )
	{
		Group = Shows;
		Switch = "moderation.module_" + area;
		return text;
	}

	string Replacement( string area )
	{
		Risky = true;
		if ( area == "chat" ) return Show( "chat", "Replaces the normal chat box with the module’s own chat box." );
		if ( area == "scoreboard" ) return Show( "scoreboard", "Replaces the scoreboard players see during a game." );
		if ( area == "nameplates" ) return Show( "nametags", "Replaces the names shown above players." );
		if ( area.StartsWith( "panel:" ) ) return Show( "replace_hud", "Hides the game’s " + area.Substring( 6 ) + " panel to display its own version." );
		if ( area == "vitals" ) area = "health and armor";
		else if ( area == "killfeed" ) area = "kill feed";
		else if ( area == "toolinfo" ) area = "tool instructions";
		else if ( area == "ownerlabel" ) area = "ownership labels";
		else if ( area != "ammo" && area != "inventory" && area != "notices" && area != "pickups" && area != "hints" ) return "";
		return Show( "replace_hud", "Replaces the game’s " + area + " display on the HUD." );
	}

	string Stored( string value )
	{
		Group = Stores;
		var colon = value.IndexOf( ':' );
		if ( colon < 1 ) return "";
		var field = value.Substring( 0, colon );
		var audience = value.Substring( colon + 1 );
		var scope = field.StartsWith( "player." ) ? "for each player" : field.StartsWith( "server." ) ? "for the server" : "";
		if ( scope == "" || field.Length <= 7 ) return "";
		var text = "Saves “" + field.Substring( 7 ) + "” " + scope;
		if ( audience == "host" ) return text + " without sending it to any player.";
		if ( audience == "owner" ) return text + (field.StartsWith( "server." ) ? " and shares it only with server owners." : " and sends it only to the player it belongs to.");
		if ( audience == "staff" ) return text + " and shares it with staff.";
		if ( audience.StartsWith( "perm:" ) && audience.Length > 5 ) return text + " and shares it with players who have " + audience.Substring( 5 ) + ".";
		if ( audience != "everyone" ) return "";
		Risky = true;
		return text + " and sends it to every player.";
	}

	string Import( string value )
	{
		var parts = value.Split( '@' );
		if ( parts.Length != 2 || !SBHooks.Pin( parts[1] ) ) return "";
		var pin = parts[1];
		if ( !pin.EndsWith( "+" ) ) return "Needs exactly version " + pin + " of " + parts[0] + ".";
		return "Needs " + parts[0] + " " + pin.Substring( 0, pin.Length - 1 ) + " or a newer " + pin.Split( '.' )[0] + ".x release.";
	}

	string Describe( string name, bool image )
	{
		var colon = name.IndexOf( ':' );
		var kind = colon < 0 ? name : name.Substring( 0, colon );
		var value = colon < 0 ? "" : name.Substring( colon + 1 );
		if ( name == "gui:hud" ) return Show( "hud", "Draws a custom HUD over the game while you play." );
		if ( name == "gui:panel" ) return Show( "hud", "Opens a panel outside the admin menu." );
		if ( name == "gui:nameplate" ) return Show( "nametags", "Shows a custom label over a player." );
		if ( name == "gui:world" ) return Show( "nametags", "Draws a marker at a location in the game world." );
		if ( kind == "replaces" ) return Replacement( value );
		if ( name == "ui.scoreboard" ) return Replacement( "scoreboard" );
		if ( name == "ui.chatbox" ) return Replacement( "chat" );
		if ( name == "gui.replaces" ) { Risky = true; return Show( "hud", "Hides parts of the game’s normal interface in favor of its own." ); }
		if ( name == "gui.image" ) { Risky = true; return Show( "images", "Loads web images through the image relay when the owner permits it." ); }
		if ( kind == "domain" )
		{
			Risky = true;
			if ( image ) return Show( "images", "Loads images from " + value + " through the image relay." );
			return value == "configured" ? "Contacts the website chosen in the module’s settings." : "Can contact " + value + " over HTTPS.";
		}
		if ( kind == "bind" || name == "bind.key" )
		{
			Switch = "moderation.module_keys";
			return kind == "bind" ? "Requests the “" + value + "” key as a shortcut that players can change or turn off." : "Adds keyboard shortcuts for players who enable them.";
		}
		if ( name == "menu:tab" || name == "menu.tab" ) return Show( "menus", "Adds a tab to the game’s spawn menu." );
		if ( name == "menu:bar" || name == "menu.bar" ) return Show( "menus", "Adds a command to the game’s menu bar." );
		if ( name == "menu:context" || name == "menu.context" ) return Show( "menus", "Adds a command to the menu for a player or prop." );
		if ( name == "tag:prop" ) return Show( "nametags", "Shows a marker over an owned prop." );
		if ( name == "tag:player" ) return Show( "nametags", "Shows a name tag over a visible player." );
		if ( name == "tag:world" ) return Show( "nametags", "Shows a marker at a point on the map." );
		if ( name == "tag:remove" ) return Show( "nametags", "Removes a marker this module created." );
		if ( kind == "game.property" && value != "" ) return "Reads the public game property " + value + " on a player.";
		if ( kind == "data" ) return Stored( value );
		if ( kind == "table" ) { Group = Stores; return "Saves records in the server-only table “" + value + "”."; }
		if ( kind == "module" || kind == "exports" || kind == "slot" || kind == "addon" || kind == "requires" || kind == "optional" || kind == "game" )
		{
			Group = Modules;
			if ( kind == "module" ) return Import( value );
			if ( kind == "exports" ) return "Offers “" + value + "” to other modules.";
			if ( kind == "slot" ) return "Lets other modules add tabs to “" + value + "”.";
			if ( kind == "game" ) return "Requires the game integration “" + value + "”.";
			if ( kind == "addon" ) return "Requires the host to run the addon “" + value + "”.";
			return (kind == "requires" ? "Requires" : "Can use") + " the addon feature “" + value + "”.";
		}
		if ( name.StartsWith( "events.hook:" ) ) { Group = Modules; return "Listens for “" + value + "” from another module."; }
		if ( name == "storage.kv" ) { Group = Stores; return "Reads or writes saved values private to this module on the server."; }
		if ( name == "permissions.read" ) return "Checks a player’s permissions.";
		if ( name == "settings.register" ) return "Adds settings the server can configure.";
		if ( name == "settings.read" ) return "Reads this module’s configured settings.";
		if ( name == "players.read" ) return "Reads player identities and attributes.";
		if ( name == "player.hidden" ) { Risky = true; return "Sees which staff are hidden with /vanish."; }
		if ( name == "chat.read" ) return "Reads chat messages and their senders.";
		if ( name == "console.print" ) return "Writes messages to the module console.";
		if ( name == "http.read" ) { Risky = true; return "Lets the server fetch trusted HTTPS pages without asking players."; }
		if ( name == "ui.web_view" ) { Group = Shows; Risky = true; return "Opens pages on trusted sites for players. Those sites, and any others the pages load from, see their IP address."; }
		if ( name == "ui.webView" || name == "ui.webview" ) { Group = Shows; Risky = true; return "Asks players before opening a link to a trusted site."; }
		if ( name == "commands.register" ) { Group = Staff; return "Adds server commands with their own permission checks."; }
		if ( name == "commands.bulk" ) { Group = Staff; return "Lets authorized staff act on several selected players at once."; }
		if ( name == "bans.create" ) { Group = Staff; return "Can ban players from this server."; }
		if ( name == "gui.run" ) { Group = Staff; Switch = "moderation.module_client_input"; return "Lets a button or shortcut request a command under the player’s own permissions."; }
		if ( name == "gui.send" ) { Switch = "moderation.module_client_input"; return "Sends what a player enters in a panel to this module on the server."; }
		if ( name == "events.stop" ) return "Can save its data once more just before it is turned off.";
		if ( name == "events.combat.batch" ) return "Sees every shot: who fired, the weapon, the player hit and the hit zone. It isn’t told about staff hidden with /vanish.";
		if ( name == "combat.pull" || name == "combat.pullNum" ) return "Reads one shot’s shooter, weapon, player hit, hit zone, damage and distance.";
		if ( name == "events.combat.summary" ) return "Sees each player’s shots, hits, kills and hit zones per weapon, and which players they hit. It isn’t told about staff hidden with /vanish.";
		if ( name == "combat.group" || name == "combat.groupNum" ) return "Reads one player’s shots, hits, kills, hit zones and victims with one weapon.";
		if ( name == "ui.zoneMap" ) { Group = Shows; return "Shows a map with shaded zones, such as where players were hit, on its admin page."; }
		if ( name == "ui.zone" ) { Group = Shows; return "Fills in the zones of a map on its admin page."; }
		if ( name == "ui.tableRow" ) { Group = Shows; return "Fills in the rows of a table on its admin page. Superuser can’t tell when a cell names staff hidden with /vanish."; }
		if ( name == "ui.filter" ) { Group = Shows; return "Reads what a staff member picked on its admin page to narrow down a table or map."; }
		if ( name == "picker.getItems" || name == "picker.filterItem" || name == "picker.validateManualId" || name == "picker.formatManualItem" )
		{
			Group = Shows;
			return "Provides or checks choices in an admin menu picker.";
		}
		if ( colon >= 0 && kind != "ui.tab" && kind != "ui.contextAction" ) return "";
		var listening = kind.StartsWith( "events." );
		var spec = SBCatalog.Find( listening ? kind.Substring( 7 ) : kind );
		if ( spec is null || listening && spec.Context != "event" ) return "";
		if ( listening ) return "Listens for the “" + spec.Name + "” event.";
		if ( spec.Context == "command" || SBCatalog.JournalOperation( name ) || name.StartsWith( "players." ) ) Group = Staff;
		else if ( spec.Context == "view" || name.StartsWith( "gui." ) || name.StartsWith( "local." ) || name.StartsWith( "hud." ) ) Group = Shows;
		else if ( name.StartsWith( "data." ) || name.StartsWith( "sync." ) || name.StartsWith( "db." ) || name.StartsWith( "records." ) ) Group = Stores;
		else if ( name.StartsWith( "hooks." ) || name.StartsWith( "exports." ) ) Group = Modules;
		if ( name.StartsWith( "gui." ) || name.StartsWith( "local." ) || name.StartsWith( "hud." ) || name == "session.hud" ) Switch = "moderation.module_hud";
		var help = spec.Signature.Substring( spec.Signature.IndexOf( " - " ) + 3 );
		var access = help.LastIndexOf( " [" );
		return access > 0 ? help.Substring( 0, access ) : help;
	}
}
