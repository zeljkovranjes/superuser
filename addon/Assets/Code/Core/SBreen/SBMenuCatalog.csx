/// <summary>Literal game declarations only. A menu never contains command text, a URL or a host expression.</summary>
public static class SBMenuCatalog
{
	public static bool Combat( string key ) => key == "player.death" || key == "weapon.fired" || key == "weapon.reload";

	public static void Property( SBChecker checker, SBNode node )
	{
		var component = node.Children[1];
		var field = node.Children[2];
		if ( component.Op != "literal" || field.Op != "literal" || !SBMenuField.Allowed( component.Name ) || !SBMenuField.Allowed( field.Name ) )
			throw new Exception( node.Site.At + "game.property requires literal public component and property names." );
		checker.Capability( "game.property:" + component.Name + "." + field.Name );
	}

	public static void Load()
	{
		SBCatalog.Add( "game.property", "target:player component:string name:string", "string", "any", "Read a public scalar on the player's own component. Literal names only. Empty if unavailable or hidden. Cached for 250 ms." );
		SBCatalog.Add( "bind.key", "id:string key:string label:string", "void", "view", "Request a keyboard shortcut for gui.key. Reserved and duplicate defaults are rejected; game conflicts disable the shortcut. Rebind in Module keys. 16 binds and menus combined." );
		SBCatalog.Add( "menu.context", "label:string command:string icon?:string kind?:string", "void", "view", "Inspect menu on your own prop (default) or a player. Within 512 units and in sight. Local command with no args (scene.subject), or one player for kind player." );
		SBCatalog.Add( "menu.bar", "menu:string label:string command:string", "void", "view", "Inspect menu heading and command, labels up to 48 characters. Local command with no arguments; inaccessible commands are hidden." );
		SBCatalog.Add( "menu.tab", "title:string surface:string", "void", "view", "Spawn menu tab hosting a local panel surface. Missing panels are rejected and unauthorized tabs hidden." );
		var options = " seconds?:number distance?:number height?:number";
		var help = " Seconds 0.25–300 (30), distance 32–8192 units (1500), height -128–256 units. 32 tags per module. False if invalid, disabled or full.";
		SBCatalog.Add( "tag.player", "id:string surface:string target:player" + options, "bool", "any", "Show a nameplate over a visible player, height 80 from feet." + help );
		SBCatalog.Add( "tag.prop", "id:string surface:string object:string" + options, "bool", "any", "World surface over an owned prop by scene key, height 8 above bounds. Expires on ownership change." + help );
		SBCatalog.Add( "tag.world", "id:string surface:string point:string" + options, "bool", "any", "World surface at a geometry point, height 0." + help );
		SBCatalog.Add( "tag.remove", "id:string", "bool", "any", "Remove this module's live tag by id (up to 48 characters). False if absent or disabled." );
		SBCatalog.Event( "player.death", "victim:player killer:string weapon:string", "Death, credited killer ID or empty, weapon scene key or empty. Shared cap of 512 world events/s." );
		SBCatalog.Event( "weapon.fired", "player:player weapon:string", "One observed attack volley, with a combat.read scene key. Shared cap of 512 world events/s." );
		SBCatalog.Event( "weapon.reload", "player:player weapon:string", "Reload started, with a combat.read scene key. Shared cap of 512 world events/s." );
		SBCatalog.Event( "player.use", "player:player", "Use action pressed, not a successful interaction. At most 8 presses/s per player, 64/s per module, 256/s per host." );
		SBCatalog.Event( "prop.removed", "owner:player name:string", "An observed owned prop disappeared. Tracks up to 4096 props; 64 game events/s per module." );
		SBCatalog.Event( "vehicle.enter", "player:player", "Entered a vehicle, seat or prop drive (10 Hz). scene.subject is the vehicle. 64 game events/s per module." );
		SBCatalog.Event( "vehicle.exit", "player:player", "Left a vehicle, seat or prop drive (10 Hz). scene.subject is empty if destroyed. 64 game events/s per module." );
		SBCatalog.Event( "chat.typing", "player:player typing:bool", "Untrusted Superuser or GUI chat typing indicator, never text. Up to 4 changes/s per player; expires after 6 seconds without refresh." );
		SBCatalog.Event( "game.state", "state:string", "Initial state and changes (10 Hz): playing, paused or changing-map, or a game-specific id up to 48 characters. No round assumptions." );
	}

	public static void Check( SBChecker checker, SBNode node )
	{
		var at = node.Site.At;
		var spec = SBCatalog.Find( node.Name );
		if ( spec is null || spec.Context != "view" ) throw new Exception( at + "Unknown game declaration." );
		var fields = new Dictionary<string, string>();
		var index = 0;
		if ( node.Children is not null ) foreach ( var child in node.Children )
		{
			var slot = child.Key == "" ? index++ : spec.Keys.IndexOf( child.Key );
			if ( slot < 0 || slot >= spec.Keys.Count || fields.ContainsKey( spec.Keys[slot] ) ) throw new Exception( child.Site.At + "Unknown or repeated game argument." );
			if ( child.Op != "literal" || child.Type != "string" ) throw new Exception( child.Site.At + "Use literal strings in game declarations." );
			fields[spec.Keys[slot]] = child.Name;
		}
		for ( int i = 0; i < spec.Keys.Count; i++ )
			if ( spec.Required[i] && !fields.ContainsKey( spec.Keys[i] ) ) throw new Exception( at + "Missing " + spec.Keys[i] );
		var program = checker.Program;
		var entry = new SBMenuEntry { Kind = node.Name, Label = fields[node.Name == "menu.tab" ? "title" : "label"] };
		if ( !SBHudPacket.Plain( entry.Label, 48 ) || entry.Label.StartsWith( "#" ) ) throw new Exception( at + "Use a plain label of 1–48 characters." );
		if ( entry.Kind == "bind.key" )
		{
			entry.Id = fields["id"];
			entry.Group = fields["key"].ToLowerInvariant();
			if ( !SBParser.IsId( entry.Id ) || !SBBindKeys.Allowed( entry.Group ) ) throw new Exception( at + "Invalid bind id or reserved key." );
		}
		else if ( entry.Kind == "menu.tab" )
		{
			entry.Id = fields["surface"];
			if ( program.Gui is null || !program.Gui.Surfaces.ContainsKey( entry.Id ) || program.Gui.Surfaces[entry.Id].Layer != "panel" ) throw new Exception( at + "Use a local panel surface for a menu tab." );
			entry.Perm = program.Gui.Surfaces[entry.Id].Perm;
		}
		else Command( program, entry, fields, at );
		foreach ( var other in program.GameEntries )
		{
			if ( other.Kind != entry.Kind ) continue;
			if ( entry.Kind == "bind.key" ? other.Id == entry.Id || other.Group == entry.Group : other.Group == entry.Group && other.Label == entry.Label )
				throw new Exception( at + "Duplicate bind or menu entry." );
		}
		if ( program.GameEntries.Count >= 16 ) throw new Exception( at + "At most 16 binds and menus per module." );
		program.GameEntries.Add( entry );
		checker.Capability( node.Name );
		checker.Capability( entry.Kind == "bind.key" ? "bind:" + entry.Group : "menu:" + entry.Kind.Substring( 5 ) );
	}

	static void Command( SBProgram program, SBMenuEntry entry, Dictionary<string, string> fields, string at )
	{
		if ( entry.Kind == "menu.context" )
		{
			entry.Group = fields.ContainsKey( "kind" ) ? fields["kind"] : "prop";
			if ( entry.Group != "prop" && entry.Group != "player" ) throw new Exception( at + "Expected prop or player." );
			entry.Icon = fields.ContainsKey( "icon" ) ? fields["icon"] : "";
			if ( entry.Icon != "" && !SBParser.IsId( entry.Icon ) ) throw new Exception( at + "Expected a material icon name." );
		}
		else
		{
			entry.Group = fields["menu"];
			if ( !SBHudPacket.Plain( entry.Group, 48 ) || entry.Group.StartsWith( "#" ) ) throw new Exception( at + "Expected a plain menu heading." );
		}
		foreach ( var command in program.Commands )
		{
			if ( command.Name != fields["command"] ) continue;
			if ( command.Args.Count != 0 && !(entry.Kind == "menu.context" && entry.Group == "player" && command.Args.Count == 1 && command.Args[0].Type == "player") )
				throw new Exception( at + "Menu command arguments do not match this target." );
			entry.Command = command;
			entry.Perm = command.Perm;
			return;
		}
		throw new Exception( at + "Use a command from this module." );
	}
}
