/// <summary>
/// An inactive module has no live controls. Show only the declaration, never saved values or overrides. The host
/// unregisters settings on stop, so bundled modules also have a small reference to their published defaults here.
/// Nothing in this view constructs a module, opens its custom panels, registers a setting or sends an edit.
/// </summary>
public static class SuperuserModulePreview
{
	public static void Show( Sandbox.UI.Panel parent, SuperuserMenuModule module, List<SuperuserMenuSetting> settings )
	{
		parent.DeleteChildren( true );
		Text( parent, "Settings preview", "preview-heading" );
		var rows = parent.AddChild<Sandbox.UI.Panel>( "preview-rows" );
		for ( int i = 0; i < settings.Count && i < 1024; i++ )
		{
			var setting = settings[i];
			if ( setting.Section != module.Id ) continue;
			// External declarations may include credentials or other private text. Only booleans have safe,
			// closed values; show the kind instead for everything else. Never read Value or rank overrides.
			var value = setting.Kind;
			if ( setting.Kind == "bool" && setting.HasDefault && (setting.Default == "true" || setting.Default == "false") )
				value = setting.Default == "true" ? "On" : "Off";
			Row( rows, setting.Title, value, setting.Description );
		}
		var declared = rows.ChildrenCount != 0;
		if ( !declared && module.Source == "bundled" ) Bundled( rows, module.Id );
		if ( rows.ChildrenCount == 0 )
		{
			rows.AddClass( "hidden" );
			Text( parent, Unavailable( module.Id ), "preview-note" );
			return;
		}
		var note = declared ? "Read only. Setting types and switch defaults are shown, not saved values."
			: "Read only. These are examples of the built-in defaults, not the server’s saved settings.";
		var caption = Text( parent, note, "preview-note" );
		parent.SetChildIndex( caption, 1 );
	}

	static Sandbox.UI.Label Text( Sandbox.UI.Panel parent, string text, string style )
	{
		var label = parent.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( text ) ) );
		label.AddClass( style );
		return label;
	}

	static void Row( Sandbox.UI.Panel rows, string title, string value, string description )
	{
		var row = rows.AddChild<Sandbox.UI.Panel>( "preview-row" );
		var words = row.AddChild<Sandbox.UI.Panel>( "preview-words" );
		Text( words, title, "preview-title" );
		if ( description != "" ) Text( words, description, "preview-description" );
		SuperuserText.Clip( Text( row, value, "preview-value" ) );
	}

	static string Unavailable( string id )
	{
		if ( id == "areas" ) return "Rules are set per area rather than globally. Area Manager lets you draw a boundary, choose its height and decide who may enter, build or take damage inside it.";
		if ( id == "maps" ) return "There are no global settings to preview. Use the map browser to pick a map, set a countdown and announce the change.";
		if ( id == "chat" ) return "There are no global settings to preview. Private messages go to one player; staff chat goes to the moderation team.";
		if ( id == "native" ) return "Configure each rank’s Sandbox and addon permissions in Ranks. This module has no separate settings.";
		return "No settings preview is available for this module while it is stopped.";
	}

	// Public examples from each bundled module's Setting declarations. These are not a configuration source.
	static void Bundled( Sandbox.UI.Panel rows, string id )
	{
		switch ( id )
		{
			case "better-hud":
				Row( rows, "Floating HP and AP", "Off", "Show health and armor beside the player’s view." );
				Row( rows, "Floating ammo display", "Off", "Show ammunition for the equipped weapon." );
				Row( rows, "Gradual dimming", "On", "Fade counters when their values stop changing." );
				Row( rows, "Idle delay (seconds)", "4", "Time before the fade begins." );
				Row( rows, "Fade duration (seconds)", "2", "Time to reach idle opacity." );
				Row( rows, "Idle opacity (%)", "45", "How visible the counters remain while idle." );
				Row( rows, "Soft bloom", "On", "Add a glow to the counters." );
				Row( rows, "Spawn animation", "On", "Animate the counters when a player spawns." );
				Row( rows, "Heavy damage color split", "On", "Separate colors briefly after a heavy hit." );
				break;
			case "broadcasts":
				Row( rows, "Join welcome", "Welcome to {hostname}.", "The server name replaces {hostname} for joining players." );
				Row( rows, "Seconds between lines", "120", "Wait between rotating messages in chat." );
				Row( rows, "Center-screen seconds", "0", "Zero keeps messages in chat only." );
				break;
			case "canticheat":
				Row( rows, "CAnticheat on", "On", "Master switch for the individual checks." );
				Row( rows, "Dry run", "Off", "Record flags without punishing players or adding strikes." );
				Row( rows, "Silent", "On", "Keep the reason for a removal visible only to staff." );
				Row( rows, "Default action", "log", "Action for checks that do not set their own response." );
				Row( rows, "Alert staff", "On", "Notify staff who have permission to receive alerts." );
				Row( rows, "Screenshot on flag", "On", "Request evidence when a check raises a flag." );
				break;
			case "gameplay":
				Row( rows, "Walk speed", "275", "World units per second at a normal pace." );
				Row( rows, "Run speed", "475", "World units per second while running." );
				Row( rows, "Spawn health", "100", "Health a player starts with, up to their maximum." );
				Row( rows, "Damage taken", "1", "Multiplier for incoming damage. Zero prevents damage." );
				Row( rows, "Enforce tool lists", "On", "Apply rank restrictions to toolgun actions." );
				Row( rows, "Workshop content", "Off", "Allow cloud spawns and dupes that reference them." );
				Row( rows, "Max objects per dupe", "128", "Count nested objects too. Zero blocks pastes." );
				Row( rows, "Game speed", "1", "Time scale for the entire server." );
				break;
			case "localization":
				Row( rows, "Default language", SuperuserLocale.DefaultCode, "Menu language for admins who have not picked their own." );
				break;
			case "motd":
				Row( rows, "Show it", "changed", "Show the message when it has changed since the player last saw it." );
				Row( rows, "Delay (seconds)", "2", "Wait after joining before opening the message." );
				Row( rows, "Source", "blocks", "Choose built-in blocks, a web page or HTML." );
				Row( rows, "Page address", "Empty", "Used when the source is a web page." );
				break;
			case "performance":
				Row( rows, "Notify staff", "Off", "Warn performance viewers after three consecutive bad samples." );
				Row( rows, "Low FPS", "25", "Warn below this host frame rate." );
				Row( rows, "High physics activity", "150", "Warn above this many awake bodies." );
				Row( rows, "Frame spike (ms)", "100", "List seconds containing a frame at least this long." );
				Row( rows, "Component prefixes", "Empty", "Group component types under addon names." );
				break;
			case "playercommands":
				Row( rows, "Burn damage", "5", "Damage per second to an ignited player. Zero burns without hurting." );
				break;
			case "prefixes":
				Row( rows, "Body tag", "On", "Show the prefix and name on a nearby player’s chest." );
				Row( rows, "Body tag distance", "300", "Maximum viewing distance in world units." );
				Row( rows, "On the scoreboard", "On", "Show prefixes before names on the scoreboard." );
				Row( rows, "On nameplates", "On", "Show prefixes above players’ heads." );
				Row( rows, "Hide default nameplates", "On", "Hide Sandbox’s built-in overhead labels." );
				break;
			case "propprotection":
				Row( rows, "Buddies", "On", "Let players share access to their props." );
				Row( rows, "Buddy share", "all", "Choose which actions a buddy may perform." );
				Row( rows, "Physgun", "On", "Restrict moving props to owners, buddies and higher ranks." );
				Row( rows, "Toolgun and inspector", "On", "Restrict tools and inspection on other players’ props." );
				Row( rows, "Grace period (minutes)", "10", "How long props stay protected after the owner leaves." );
				Row( rows, "After the grace period", "remove", "Remove abandoned props or unlock them for other players." );
				Row( rows, "Prop kills", "no_damage", "Prevent held and recently thrown props from hurting players." );
				break;
			case "spromote":
				Row( rows, "Tell the player", "On", "Notify a player when their playtime earns a rank." );
				Row( rows, "Tell everyone", "Off", "Announce automatic promotions to the server." );
				break;
			case "stime":
				Row( rows, "Time on the scoreboard", "On", "Display each player’s total playtime on the scoreboard." );
				break;
			case "votes":
				Row( rows, "Yes ratio", "0.6", "Share of yes votes required for a vote to pass." );
				Row( rows, "Seconds", "30", "How long a vote stays open." );
				Row( rows, "Allow moderation votes", "Off", "Allow staff-confirmed votes to kick, mute or ban a player." );
				break;
		}
	}
}
