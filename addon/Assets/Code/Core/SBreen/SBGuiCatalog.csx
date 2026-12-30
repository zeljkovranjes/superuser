/// <summary>The client host repeats this whitelist; server bindings never run in the display VM.</summary>
public static class SBGuiCatalog
{
	public static bool ClientEvent( string name ) => name.StartsWith( "gui." ) && name != "gui.message";

	public static bool Allows( string name, string handler )
	{
		if ( !ClientEvent( handler ) ) return false;
		if ( name.StartsWith( "math." ) || name.StartsWith( "text." ) || name == "sync.get" || name == "sync.server" || name == "sync.of" ) return true;
		if ( name.StartsWith( "space." ) ) return SBPreviewCatalog.Allows( name );
		var spec = SBCatalog.Find( name );
		if ( spec is null ) return false;
		if ( spec.Context == "pure" ) return true;
		if ( !name.StartsWith( "gui." ) && !name.StartsWith( "local." ) ) return false;
		if ( name == "gui.run" ) return handler == "gui.click" || handler == "gui.submit" || handler == "gui.key";
		if ( handler == "gui.render" && (name == "gui.send" || name == "gui.sound" || name == "gui.set" || name == "gui.refresh" || spec.Context == "gui.both") ) return false;
		return spec.Context == "gui" || spec.Context == "gui.both" || spec.Context == handler;
	}

	public static void Load()
	{
		SBCatalog.Add( "gui.surface", "id:string @layer:string @anchor?:string @x?:int @y?:int @width?:int @height?:int @key?:string @perm?:string @cursor?:bool @order?:int @fps?:int", "void", "view", "One of 8 hud, panel, nameplate or world layers. Anchor center or edge; offset ±4096 px, size 1–4096 px, order ±100. Dirty only or 1–30 fps. Key is a bind id." );
		SBCatalog.Add( "gui.style", "class:string css:string", "void", "view", "Declare a scoped style, up to 64 classes, 32 literal declarations each. No URLs, selectors or imports." );
		SBCatalog.Add( "gui.replaces", "area:string @surface?:string", "void", "view", "Replace chat, scoreboard, nameplates, vitals, ammo, inventory, killfeed, notices, toolinfo, pickups, ownerlabel or hints, or use panel:<name> for a game panel. Requires owner approval and a live surface. Chat requires gui.chat; name its surface if several exist." );
		SBCatalog.Event( "gui.open", "surface:string", "Local surface became visible. Runs before its first draw." );
		SBCatalog.Event( "gui.close", "surface:string", "Surface dismissed. Escape cannot be vetoed." );
		SBCatalog.Event( "gui.render", "surface:string", "Build the visible surface, up to 96 nodes and 12 levels. Reuse ids to preserve native state." );
		SBCatalog.Event( "gui.click", "surface:string id:string", "A user pressed this local button." );
		SBCatalog.Event( "gui.change", "surface:string id:string value:string", "Edited entry, toggle (true/false), slider or zero-based option." );
		SBCatalog.Event( "gui.submit", "surface:string id:string value:string", "Enter pressed in the focused entry, up to 1024 characters." );
		SBCatalog.Event( "gui.key", "surface:string action:string", "A permitted bind action, chat or scoreboard; no raw input stream." );
		SBCatalog.Event( "gui.tick", "surface:string seconds:number", "Seconds since previous sample, up to one. Only for visible surfaces with fps." );
		SBCatalog.Event( "gui.state", "key:string value:string", "A host push or synced field changed. Updates arrive in order. While hidden, suspended or paused, or once 32 updates are waiting, only the latest value per key is kept." );
		SBCatalog.Event( "gui.chat", "sender:player name:string channel:string text:string", "A host-approved public player line; never private or filtered chat." );
		SBCatalog.Event( "gui.subject", "surface:string player:player", "Before rendering a nameplate, select this actual player." );
		SBCatalog.Event( "gui.message", "player:player topic:string value:string", "Host notification from a real connection, no caller authority. Up to 8 per 5 seconds." );
		Builders();
		Actions();
		Local();
	}

	static void Builders()
	{
		SBCatalog.Add( "gui.box", "style?:string id?:string @drag?:string", "void", "gui.render", "Begin a box. Optional drag: move or resize the surface. Close with gui.end." );
		SBCatalog.Add( "gui.row", "style?:string id?:string", "void", "gui.render", "Begin a horizontal flex group. Close with gui.end." );
		SBCatalog.Add( "gui.column", "style?:string id?:string", "void", "gui.render", "Begin a vertical flex group. Close with gui.end." );
		SBCatalog.Add( "gui.grid", "style?:string id?:string @columns?:int", "void", "gui.render", "Begin a wrapping equal-width grid, 1–12 columns (default 2)." );
		SBCatalog.Add( "gui.scroll", "style?:string id?:string @bottom?:bool", "void", "gui.render", "Begin a retained scroll column; bottom follows new content unless scrolled away." );
		SBCatalog.Add( "gui.end", "", "void", "gui.render", "Close the innermost group; unmatched ends fail the surface." );
		SBCatalog.Add( "gui.text", "text:scalar style?:string id?:string", "void", "gui.render", "Plain non-rich text up to 4096 characters." );
		SBCatalog.Add( "gui.image", "url:string style?:string id?:string", "void", "gui.render", "A literal approved document image through the media proxy. Blank when disallowed." );
		SBCatalog.Add( "gui.icon", "icon:string style?:string id?:string", "void", "gui.render", "A bundled Superuser icon, no asset paths." );
		SBCatalog.Add( "gui.avatar", "player:player style?:string id?:string", "void", "gui.render", "A player's Steam avatar, never a script-supplied id." );
		SBCatalog.Add( "gui.button", "id:string label:string style?:string", "void", "gui.render", "Clickable text; id is unique within the surface (1–64 characters)." );
		SBCatalog.Add( "gui.entry", "id:string value:string style?:string @placeholder?:string", "void", "gui.render", "Single-line entry, 1024 characters. A focused draft survives updates until submit." );
		SBCatalog.Add( "gui.toggle", "id:string checked:bool style?:string", "void", "gui.render", "Boolean switch. Store the new value in gui.change." );
		SBCatalog.Add( "gui.slider", "id:string value:number min:number max:number style?:string", "void", "gui.render", "Drag in a finite ordered range within ±1000000." );
		SBCatalog.Add( "gui.select", "id:string index:int options:string style?:string", "void", "gui.render", "Cycle 1–32 comma-separated choices, zero-based." );
		SBCatalog.Add( "gui.progress", "fraction:number style?:string id?:string", "void", "gui.render", "Horizontal fill clamped to 0–1, tinted by color." );
		SBCatalog.Add( "gui.ring", "fraction:number style?:string id?:string", "void", "gui.render", "Circular meter clamped to 0–1, tinted by color." );
		SBCatalog.Add( "gui.shape", "kind:string style?:string id?:string", "void", "gui.render", "Rectangle, circle or line: rect, circle or line." );
		SBCatalog.Add( "gui.spacer", "style?:string id?:string", "void", "gui.render", "Grow into remaining flex space." );
	}

	static void Actions()
	{
		SBCatalog.Add( "gui.get", "key:string", "string", "gui", "Read private local state, empty if absent." );
		SBCatalog.Add( "gui.set", "key:string value:scalar", "void", "gui", "Set private state; up to 256 keys of 1–96 characters, 32 KiB text total." );
		SBCatalog.Add( "gui.refresh", "surface?:string", "void", "gui", "Redraw this surface next frame, or all if no surface is active." );
		SBCatalog.Add( "gui.focus", "id:string", "void", "gui", "Focus a retained entry on the active interactive surface. Ignored without input access." );
		SBCatalog.Add( "gui.blur", "", "void", "gui", "Release the active surface's entry and cursor." );
		SBCatalog.Add( "gui.show", "player:player surface:string", "void", "gui.both", "Show an authorized surface. Local handlers pass only the surface id." );
		SBCatalog.Add( "gui.hide", "player:player surface:string", "void", "gui.both", "Dismiss a surface. Local handlers pass only the surface id." );
		SBCatalog.Add( "gui.animate", "id:string frames:string seconds:number", "void", "gui", "Play 2–8 comma-separated style keyframes over 0.05–10 seconds on a retained node." );
		SBCatalog.Add( "gui.sound", "cue:string", "void", "gui", "Local click or hover cue, at most 4 per second." );
		SBCatalog.Add( "gui.send", "topic:string value:scalar", "void", "gui", "Send a local topic (1–48 characters) and up to 1024 characters to this module; rate-limited." );
		SBCatalog.Add( "gui.run", "command:string a?:scalar b?:scalar c?:scalar d?:scalar e?:scalar f?:scalar g?:scalar h?:scalar", "void", "gui", "One same-module command per click, submit or bind. Normal permission and immunity checks apply." );
		SBCatalog.Add( "gui.say", "text:string channel?:string", "void", "gui.submit", "Send this focused entry's exact user text once via normal chat. No commands or private prefixes." );
		SBCatalog.Add( "gui.push", "player:player key:string value:scalar @surface?:string", "void", "any", "Send a 1–48 character key and up to 1024 characters to one authorized viewer. 32 pushes per 5 seconds. Name the surface when permissions differ. Updates arrive in order. While hidden, suspended or paused, or once 32 updates wait, only the latest per key is kept." );
		SBCatalog.Add( "gui.pushAll", "key:string value:scalar @surface?:string", "void", "any", "Send up to 1024 characters to each authorized viewer. Name the surface when permissions differ. Updates arrive in order. While hidden, suspended or paused, or once 32 updates wait, only the latest per key is kept." );
	}

	static void Local()
	{
		SBCatalog.Add( "local.health", "", "int", "gui", "Local health. Raises an error if the game does not expose health." );
		SBCatalog.Add( "local.armor", "", "int", "gui", "Local armor. Raises an error if the game does not expose armor." );
		SBCatalog.Add( "local.ammo", "", "int", "gui", "Current ammunition. Raises an error if the game does not expose ammunition." );
		SBCatalog.Add( "local.clip", "", "int", "gui", "Rounds in the current magazine. Raises an error if the game does not expose magazines." );
		SBCatalog.Add( "local.reserve", "", "int", "gui", "Reserve rounds. Raises an error if the game does not expose ammunition reserves." );
		SBCatalog.Add( "local.weapon", "", "string", "gui", "Current weapon name or empty when unarmed. Raises an error if the game does not expose weapons." );
		SBCatalog.Add( "local.speed", "", "number", "gui", "Local movement speed in units per second. Raises an error if the game does not expose speed." );
		SBCatalog.Add( "local.position", "", "string", "gui", "Local position as a space.point in world units. Raises an error if the game does not expose position." );
		SBCatalog.Add( "local.lookingAt", "", "string", "gui", "Visible player id under the crosshair or empty, not a player handle. Raises an error if the game does not expose aim." );
		SBCatalog.Add( "local.players", "", "int", "gui", "Count visible players in this handler's roster." );
		SBCatalog.Add( "local.at", "index:int", "player", "gui", "Real visible player at a zero-based roster index. Out of range fails." );
		SBCatalog.Add( "local.name", "player:player", "string", "gui", "Visible display name or empty." );
		SBCatalog.Add( "local.id", "player:player", "string", "gui", "Public Steam id of a player handle, not convertible to a handle." );
		SBCatalog.Add( "local.rank", "player:player", "string", "gui", "Public rank title or empty." );
		SBCatalog.Add( "local.team", "player:player", "string", "gui", "Public team caption or empty." );
		SBCatalog.Add( "local.kills", "player:player", "int", "gui", "Public kills, −1 when unavailable." );
		SBCatalog.Add( "local.deaths", "player:player", "int", "gui", "Public deaths, −1 when unavailable." );
		SBCatalog.Add( "local.time", "", "number", "gui", "Real elapsed seconds on the local client." );
		SBCatalog.Add( "local.fps", "", "number", "gui", "Client frames per second, zero if unavailable." );
		SBCatalog.Add( "local.ping", "player?:player", "int", "gui", "Round trip time in milliseconds, local by default, zero if unavailable." );
		SBCatalog.Add( "local.screenWidth", "", "int", "gui", "Screen width in the units panels are placed in: 1920 on a 16:9 screen, at 1080p and at 4K." );
		SBCatalog.Add( "local.screenHeight", "", "int", "gui", "Screen height in the units panels are placed in: 1080, at 1080p and at 4K." );
	}
}
