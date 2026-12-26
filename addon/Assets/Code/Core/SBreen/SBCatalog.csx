/// <summary>Validation and Studio share the same closed set of names. Never resolve members on C# objects.</summary>
public static class SBCatalog
{
	static readonly Dictionary<string, SBSpec> Builtins = new Dictionary<string, SBSpec>();

	// Breen preserves the signature map when editor scripts reload.
	public static void Invalidate() => Builtins.Clear();

	public static void Add( string name, string args, string result, string context, string help )
	{
		Builtins.Add( name, new SBSpec( name, args, result, context, help ) );
	}

	public static void Pure( int library, string name, string args, string result, string help )
	{
		Builtins.Add( name, new SBSpec( name, args, result, "pure", help ) { Library = library } );
	}

	public static void Event( string name, string args, string help ) => Add( name, args, "void", "event", help );
	public static void View( string name, string args, string help )
	{
		if ( name != "ui.end" && name != "ui.chatbox" && name != "ui.scoreboard" && name != "ui.layoutPreset" && name != "ui.playerTag" && name != "ui.stylePreset" && name != "chat.channel" )
			args += (args == "" ? "" : " ") + "@perm?:string";
		Add( name, args, "void", "view", help );
	}

	public static bool Cancellable( string name ) => name == "damage" || name == "prop_spawn" || name == "tool" || name == "physgun" || name == "carry" || name == "command.before"
		|| name == "weapon.pickup" || name == "weapon.equip" || name == "combat.damage" || name == "combat.strike" || name == "gripState.request" || name == "toolInfo.weld";

	public static bool TargetOperation( string name ) => name == "combat.remove" || name == "vehicle.stop" || name == "scene.removeVisual"
		|| name == "scene.remove" || name == "scene.velocity" || name == "scene.collision" || name == "evidence.screenshot" || name == "replay.save"
		|| name == "appearance.reset" || name == "appearance.apply" || name == "appearance.release" || name == "appearance.stripEffects";

	public static bool JournalOperation( string name ) => TargetOperation( name ) || name == "evidence.review" || name == "evidence.remove"
		|| name == "evidence.discard" || name == "evidence.linkBan" || name == "replay.delete" || name == "appearance.revalidate";

	public static bool Activity( string name ) => name == "damage.applied" || name == "player.spawned" || name == "weapon.acquired";

	static void Load()
	{
		if ( Builtins.Count != 0 ) return;
		SBWordsCatalog.Load();
		SBDatasetsCatalog.Load();
		SBSpatialKitCatalog.Load();
		SBGameMathCatalog.Load();
		SBCalendarCatalog.Load();
		SBAnalyticsCatalog.Load();
		SBHtmlCatalog.Load();
		SBNoiseCatalog.Load();
		SBQueueKitCatalog.Load();
		SBPaletteCatalog.Load();
		SBHudMathCatalog.Load();
		SBRoundKitCatalog.Load();
		SBRoleplayCatalog.Load();
		SBKinematicsCatalog.Load();
		SBScheduleCatalog.Load();
		SBChatToolsCatalog.Load();
		SBMapKitCatalog.Load();
		SBBuildKitCatalog.Load();
		SBServicesCatalog.Load();
		SBMotionCatalog.Load();
		SBPeerPulseCatalog.Load();
		SBWorldSignalCatalog.Load();
		SBObservationCatalog.Load();
		SBArchiveCatalog.Load();
		SBPreviewCatalog.Load();
		SBTrainingCatalog.Load();
		Add( "training.size", "", "int", "any", "Count private training buffer keys while collection is authorized." );
		Add( "training.key", "index:int", "string", "any", "Get a private training key by slot or empty on miss. Only when collection is authorized." );
		Event( "report.created", "target:player id:string", "A player report was accepted. No reporter identity or text is exposed." );
		SBEvidenceCatalog.Load();
		Event( "start", "", "Once after registration, before existing players are replayed. No caller authority." );
		Event( "props.configure", "", "Configure ownership, physics and performance on startup and after settings change." );
		Event( "props.presets", "", "Register local presets, permissions and diagnostics on startup." );
		Event( "props.access", "action:string shared:bool bypass:bool", "Review non-owner physgun, tool, use or damage access. A rule can deny, never grant access." );
		Event( "props.asset", "kind:string key:string", "Check a model, entity, weapon or tool identifier for this player or owner." );
		Event( "props.batch", "count:int lagged:bool", "Review a requested spawn or paste, or objects a tool placed. Each has its own rate window. lagged is only ever true for a request." );
		Event( "props.tool", "tool:string label:string lagged:bool", "Check the exact tool type and display label before use." );
		Event( "props.impact", "held:bool recent:bool blamed:bool created:bool transferred:bool", "Review damage to a player from a held, thrown or moving prop." );
		Event( "wire.input", "device:string input:string player:bool authorized:bool", "Review a wire route by device type, lowercase input, player target and ownership access." );
		Event( "world.light", "device:string count:int active:bool", "Review a light and the number already on for this owner. Deny switches it off; clamp caps its range." );
		Event( "world.tracking", "device:string", "Deny to disable player tracking by this device." );
		Add( "rule.deny", "reason:string", "void", "rule", "Veto the current prop, wire or world action. The first reason wins." );
		Add( "rule.matches", "setting:string value:string mode:string", "bool", "rule", "Match the actor's rank-specific list. Use a literal local list key and mode: tool, exempt, path, prefab or exact." );
		Add( "rule.admit", "count:int limit:int seconds:number", "bool", "rate", "In props.batch or props.tool, admit a count within this module's rolling per-player rate window." );
		Add( "rule.clamp", "maximum:number", "void", "world.light", "In world.light, cap the light radius or distance. The lowest positive cap wins." );
		Add( "ownership.guard", "action:string", "void", "props.configure", "In props.configure, protect owned objects from physgun, tool, use or damage." );
		Add( "ownership.share", "access:string", "void", "props.configure", "In props.configure, enable sharing for all, physgun, tool or use." );
		Add( "ownership.expire", "seconds:int action:string", "void", "props.configure", "In props.configure, unlock or remove a departing player's objects after a delay in seconds." );
		Add( "physics.ghost", "phase:string", "void", "props.configure", "In props.configure, let bodies pass through players during spawn, held or thrown phases." );
		Add( "physics.window", "seconds:number", "void", "props.configure", "In props.configure, choose how long a throw counts as recent." );
		Add( "physics.limit", "metric:string value:number", "void", "props.configure", "In props.configure, cap awake bodies per player or movement speed. Metrics: awake, speed." );
		Add( "physics.watch", "signal:string", "void", "props.configure", "In props.configure, monitor impact, transfer or overlap." );
		Add( "performance.sample", "percent:int frames:int", "void", "props.configure", "In props.configure, sample lag at this slowdown percentage over this many frames. Zero percent disables sampling." );
		Add( "performance.lag", "milliseconds:int seconds:number", "void", "props.configure", "In props.configure, watch for lag that lasts: updates slower than 34-1000 milliseconds for 1-60 seconds. A single freeze doesn't count. Sets lagged in props.batch and props.tool." );
		Add( "performance.relieve", "action:string limit:int", "void", "props.configure", "In props.configure, freeze or remove up to 256 moving props during lag, every 10 seconds, busiest first. Only when physics takes most of the time and one player owns more than half of what is moving. Held props are left alone." );
		Add( "presets.set", "name:string key:string value:string", "void", "props.presets", "In props.presets, set a preset value using a literal local setting key." );
		Add( "permission.declare", "key:string title:string description:string rank:string", "void", "props.presets", "In props.presets, declare a literal module permission and default rank: player, moderator, admin or empty." );
		Add( "ownership.diagnostics", "permission:string", "void", "props.presets", "In props.presets, gate ownership and performance lists with a literal permission in this module." );
		Add( "ownership.inspect", "", "void", "command", "Inspect the owner of the object the caller is looking at." );
		Add( "ownership.remove", "target:player", "void", "command", "Remove an explicit player's objects. Requires immunity: true." );
		Add( "ownership.freeze", "target:player", "void", "command", "Freeze an explicit player's objects. Requires immunity: true." );
		Add( "ownership.removeModel", "token:string", "void", "command", "Remove eligible objects using the model token supplied by the caller." );
		Add( "ownership.removeCategory", "category:enum confirmation:enum source:string", "void", "command", "Remove eligible objects using the caller's category, confirmation and optional source argument." );
		Add( "ownership.grant", "player:player access:string", "void", "command", "Share the caller's objects with an explicit player. Pass the caller's access enum or string, or literal all for a player-only command." );
		Add( "ownership.revoke", "player:player", "void", "command", "Stop sharing the caller's objects with this player." );
		Add( "ownership.list", "", "void", "command", "List the caller's sharing grants." );
		Add( "command.reject", "reason:string", "void", "command", "Refuse this command with a reason for the caller." );
		Event( "contact.player", "who:player phase:string kind:string", "An enabled component touches a player. Phases: enter, stay, exit." );
		Event( "contact.entity", "family:string asset:string kind:string", "A dynamic object intersects a spatial record. Families: prop, npc, entity." );
		Event( "contact.attempt", "actor:player action:string asset:string kind:string", "Review an action at a spatial record. Can deny without acquiring command authority." );
		View( "ui.collection", "id:string singular:string parts:string spatial?:bool scope?:string templates?:bool", "Manage ordered records. Supply a local management perm. Scope: server or map. Spatial records enable map and world editing." );
		View( "ui.statEditor", "catalog:string command:string noun:string give:string profiles:list groups:rows metrics:rows bulk:rows minPercent:number maxPercent:number", "Edit catalog deltas through a local command(action,id,key,percent) with matching perm:. Profiles are initial names. Groups and bulk rows are [label,key,...]. Metrics are [label,postfix] with keys, key:fallback, numbers, + - * / min max ceil or." );
		Add( "stats.count", "catalog:string", "int", "command", "Number of items in a literal catalog: weapons." );
		Add( "stats.id", "catalog:string index:int", "string", "command", "Catalog ID by zero-based index, empty when absent." );
		Add( "stats.name", "catalog:string id:string", "string", "command", "Display name of a registered item." );
		Add( "stats.category", "catalog:string id:string", "string", "command", "Provider-defined category." );
		Add( "stats.fieldCount", "catalog:string id:string", "int", "command", "Number of exposed scalar fields." );
		Add( "stats.field", "catalog:string id:string index:int", "string", "command", "Field ID by zero-based index." );
		Add( "stats.key", "catalog:string id:string field:string", "string", "command", "Semantic key used to group similar fields." );
		Add( "stats.kind", "catalog:string id:string field:string", "string", "command", "Scalar type: number, integer, bool or choice." );
		Add( "stats.default", "catalog:string id:string field:string", "string", "command", "Original provider value, without overrides." );
		Add( "stats.value", "catalog:string id:string field:string", "string", "command", "Current value, including live overrides." );
		Add( "stats.min", "catalog:string id:string field:string", "string", "command", "Lower bound for a numeric field." );
		Add( "stats.max", "catalog:string id:string field:string", "string", "command", "Upper bound for a numeric field." );
		Add( "stats.save", "id:string", "void", "command", "Apply the pending editor patch to this catalog ID." );
		Add( "stats.set", "id:string field:string value:string", "void", "command", "Change one exposed scalar. Supplying its original value removes the override." );
		Add( "stats.reset", "id:string", "void", "command", "Restore all original values of one item in the active profile." );
		Add( "stats.give", "id:string", "void", "command", "Give a registered item to the caller only." );
		Add( "stats.select", "id:string", "void", "command", "Activate a named profile, replacing the previous deltas." );
		Add( "stats.copy", "id:string", "void", "command", "Copy the current profile to a new name and activate it." );
		Add( "stats.delete", "id:string", "void", "command", "Remove an inactive, non-primary profile." );
		Add( "stats.import", "id:string", "void", "command", "Validate the editor upload, save as a new profile and activate it." );
		Add( "stats.scale", "category:string key:string percent:number", "void", "command", "Scale the declared key group by a percentage. Empty category includes every item." );
		Event( "editor.open", "", "Initialize this local spatial session once. Bind shortcuts here. No server or player authority." );
		Event( "editor.render", "", "Compose the world HUD when the draft, interaction or session changes. Only text, math and editor reads are available besides drawing." );
		Event( "editor.shortcut", "action:string", "A bound action was pressed in world view outside text inputs. Custom actions have no game authority." );
		Event( "editor.place", "point:string", "A corner was accepted. The second diagonal point completes a box." );
		Event( "editor.close", "", "A polygon was closed or a box completed." );
		Event( "editor.remove", "index:int", "A zero-based vertex was removed." );
		Event( "editor.drag", "handle:int", "The live draft moved. Handles: vertex index, edge or face offset, or a negative whole-shape or elevation handle." );
		Event( "editor.release", "", "A drag ended. Rejected geometry has already reverted." );
		Event( "editor.undo", "", "An edit was undone." );
		Event( "editor.redo", "", "An edit was redone." );
		Event( "editor.elevation", "", "The floor or ceiling was edited with the wheel or elevation controls." );
		Event( "editor.snapChanged", "", "The snap interval changed." );
		Event( "editor.noclipChanged", "", "The game changed the local player's actual Noclip state." );
		Event( "editor.view", "", "The editor opened or switched between map and world." );
		Event( "editor.tool", "", "A new footprint tool was selected." );
		Add( "editor.name", "", "string", "editor", "Current unsaved name." );
		Add( "editor.color", "", "string", "editor", "Current color as hex." );
		Add( "editor.kind", "", "string", "editor", "Geometry kind: box, prism or sphere." );
		Add( "editor.phase", "", "string", "editor", "placing, height or editing." );
		Add( "editor.world", "", "bool", "editor", "True in world view, false on the map." );
		Add( "editor.details", "", "bool", "editor", "Whether the details panel is open." );
		Add( "editor.primary", "", "string", "editor", "Current primary action: Place, Close, Grab, Move or Release." );
		Add( "editor.secondary", "", "string", "editor", "Current secondary action: Undo or Remove." );
		Add( "editor.dragging", "", "bool", "editor", "A handle is currently grabbed." );
		Add( "editor.count", "", "int", "editor", "Number of vertices. A finished box has four corners." );
		Add( "editor.point", "index:int", "string", "editor", "Zero-based vertex as x,y,z. Empty if absent." );
		Add( "editor.shape", "", "string", "editor", "Canonical encoded volume. Empty for incomplete or invalid geometry." );
		Add( "editor.floor", "", "number", "editor", "Lower elevation in world units." );
		Add( "editor.ceiling", "", "number", "editor", "Upper elevation in world units." );
		Add( "editor.height", "", "number", "editor", "Ceiling minus floor in world units." );
		Add( "editor.width", "", "number", "editor", "X extent of the draft." );
		Add( "editor.length", "", "number", "editor", "Y extent of the draft." );
		Add( "editor.closed", "", "bool", "editor", "The footprint is closed." );
		Add( "editor.canClose", "", "bool", "editor", "An open polygon has enough points to attempt closure." );
		Add( "editor.canSave", "", "bool", "editor", "Valid name and committed geometry. Does not bypass server validation." );
		Add( "editor.canUndo", "", "bool", "editor", "There is an edit to undo." );
		Add( "editor.canRedo", "", "bool", "editor", "There is an edit to redo." );
		Add( "editor.snap", "", "int", "editor", "Grid in units. Zero means off." );
		Add( "editor.noclip", "", "bool", "editor", "Actual local Noclip status, never inferred from a keypress. Read only." );
		Add( "editor.get", "key:string", "string", "editor", "Read local session text. Missing values return empty text." );
		Add( "editor.set", "key:string value:string", "void", "editor.change", "Set local session text outside render. Up to 16 keys and 128 characters per value." );
		Add( "editor.setSnap", "units:int", "void", "editor.input", "In editor.open or editor.shortcut choose 0, 16, 32 or 64." );
		Add( "editor.bind", "action:string key:string", "void", "editor.open", "Bind snap, map, details, undo, redo or a local action to a single shortcut. G, M, Tab and Ctrl+Z/R are defaults. Escape, Enter, movement and Noclip are reserved." );
		Add( "editor.strip", "anchor:string", "void", "editor.render", "Start a themed top or bottom strip. One of each, up to 16 elements each." );
		Add( "editor.divider", "", "void", "editor.render", "Separate two groups in the current strip." );
		Add( "editor.swatch", "", "void", "editor.render", "Show the current draft color." );
		Add( "editor.label", "text:string tone?:string", "void", "editor.render", "Text with normal, primary, muted, mono, active or disabled tone." );
		Add( "editor.key", "action:string label:string tone?:string", "void", "editor.render", "Show a resolved shortcut beside its label. Fixed actions: primary, secondary, wheel, confirm, cancel and noclip." );
		View( "ui.variant", "id:string title:string category:string trigger:string icon:string description:string repeatable?:bool quick?:bool", "Declare a component type in a collection. Quick adds a shortcut for this singleton." );
		View( "ui.attribute", "variant:string id:string label:string kind:string initial:string options?:string min?:number max?:number", "Declare a typed component field: text, color, toggle, number, select, list, assets or sound. Separate select options with |." );
		Add( "records.count", "", "int", "any", "Number of records in this module and scope." );
		Add( "records.id", "index:int", "string", "any", "Record ID by zero-based priority order. Empty if absent." );
		Add( "records.at", "point:string", "string", "any", "First record containing this point in priority order, or empty." );
		Add( "records.shape", "id:string", "string", "any", "Canonical geometry of a spatial record, or empty." );
		Add( "records.name", "id:string", "string", "any", "Display name of a record, or empty." );
		Add( "records.center", "id:string", "string", "any", "Center of a spatial record as a point, or empty." );
		Add( "records.find", "name:string", "string", "any", "Find a record by name. Empty if absent." );
		Add( "records.toggle", "id:string type:string enabled:bool", "bool", "command", "Enable or disable a component. The caller needs the management permission." );
		Add( "records.set", "id:string type:string key:string value:string", "bool", "command", "Update one component field after checking the caller and schema." );
		Add( "records.delete", "id:string", "bool", "command", "Delete one record with the caller's management permission." );
		Add( "records.travel", "id:string", "bool", "command", "Travel to a record as the caller with management and teleport access." );
		Add( "records.enabled", "id:string type:string", "bool", "any", "Check whether a record has an enabled component of this type." );
		Add( "records.current", "player:player", "string", "command", "Highest priority record touching a visible player's hull, or empty." );
		Add( "contact.id", "", "string", "contact", "Current record ID." );
		Add( "contact.name", "", "string", "contact", "Current record name." );
		Add( "contact.value", "key:string", "string", "contact", "Current component field as text." );
		Add( "contact.number", "key:string", "number", "contact", "Current component field as a number." );
		Add( "contact.flag", "key:string", "bool", "contact", "Current component toggle." );
		Add( "contact.matches", "key:string value:string", "bool", "contact", "Match a list entry or asset path ignoring case." );
		Add( "contact.admin", "", "bool", "contact", "Whether this actor or entity owner is an administrator." );
		Add( "contact.member", "key:string", "bool", "contact", "Check the current actor or owner against the configured membership list." );
		Add( "contact.lookup", "kind:string key:string", "string", "contact", "Field of the first enabled component of the requested kind on this record." );
		Add( "contact.combat", "", "number", "contact", "Seconds since the player last engaged in PvP. High when absent." );
		Add( "contact.age", "", "number", "contact", "Seconds in the current contact." );
		Add( "contact.held", "", "bool", "contact", "Whether the player is being held." );
		Add( "contact.elapsed", "", "number", "contact.player", "Seconds since the player's last exit from this record." );
		Add( "contact.push", "", "void", "contact.player", "Move the current player out of this volume." );
		Add( "contact.spawn", "", "void", "contact.player", "Send the current player to spawn." );
		Add( "contact.kill", "", "void", "contact.player", "Apply a lethal effect to the current player subject to immunity." );
		Add( "contact.ghost", "family:string", "void", "contact.player", "Suppress collisions with this family during contact." );
		Add( "contact.release", "", "void", "contact.player", "Release a physics grip, not another module's jail." );
		Add( "contact.free", "", "bool", "contact.player", "End the entrant's confinement on entry, if the record's editor may release them. Returns true only on release." );
		Add( "contact.blockPush", "", "void", "contact.player", "Prevent pushing the player during contact." );
		Add( "contact.motion", "axis:string factor:number", "void", "contact.player", "Scale gravity, walk, run or jump until contact ends." );
		Add( "contact.health", "rate:number interval?:number", "void", "contact.player", "Regenerate or drain health. Optional interval in seconds between pulses." );
		Add( "contact.disarm", "items:string", "void", "contact.player", "Prevent using matching weapons during contact. Supply paths or *." );
		Add( "contact.disarmExcept", "items:string", "void", "contact.player", "Keep only the listed weapons usable during contact. An empty list allows none." );
		Add( "contact.banner", "title:string subtitle:string color:string seconds:number subtitleColor?:string background?:string position?:number style?:string", "void", "contact.player", "Show a temporary message to this player. Position is a fraction of screen height." );
		Add( "contact.outline", "color:string seconds:number", "void", "contact.player", "Briefly show the current shape to the contacting player." );
		Add( "contact.sound", "path:string", "void", "contact.player", "Play a local sound asset for this player." );
		Add( "contact.travel", "point:string", "void", "contact.player", "Move the player to a validated point." );
		Add( "contact.signal", "key:string value:string", "void", "contact.player", "Trigger a permitted local action on a contact transition. Does not grant privileges." );
		Add( "contact.remove", "", "void", "contact.entity", "Remove the contacting dynamic object. Excludes players and map geometry." );
		Add( "contact.revert", "", "void", "contact.entity", "Return the contacting dynamic object to a safe position." );
		Add( "contact.tag", "key:string", "bool", "contact.attempt", "Check a damage tag on the current attempt. False outside a damage attempt." );
		Add( "contact.otherMember", "key:string", "bool", "contact.attempt", "Check the other participant against a configured membership list." );
		Add( "contact.deny", "", "void", "contact.attempt", "Deny only the current action." );
		Add( "contact.scale", "factor:number", "void", "contact.attempt", "Multiply damage in this damage event." );
		Add( "contact.feedback", "text:string", "void", "contact.attempt", "Send bounded action feedback to this actor." );
		Add( "contact.freeze", "seconds:number", "void", "contact.attempt", "Briefly freeze a player subject to permission and immunity checks." );
		Event( "join", "player:player", "A player connected." );
		Event( "leave", "player:player", "A player disconnected." );
		Event( "prop_spawn", "player:player", "A player tries to spawn a prop." );
		Event( "physgun", "player:player", "A player uses the physics gun." );
		Event( "permissions", "", "Declare this module's permission titles and default ranks at startup." );
		Event( "grip.input", "actor:player target:player action:string", "Review a physics gun gesture: grab, secondary or reload. The host selects the target. Drop is a release notification only." );
		Add( "grip.hold", "permission:string range:int protect:bool disarm:bool cushion:bool brake:bool", "bool", "grip.input", "On grab, hold the selected player while primary is down. Requires a literal local key and freeze access." );
		Add( "grip.pin", "permission:string protect:bool", "bool", "grip.input", "On secondary, pin the current hold. Requires a literal local key and freeze access." );
		Add( "grip.release", "", "bool", "grip.input", "On secondary, release your own pin under the crosshair." );
		Add( "grip.pull", "command:string", "bool", "grip.input", "On reload, request a local session.start command with exactly the currently held player." );
		Add( "session.start", "target:player point:string returnAll:bool isolate:bool protect?:bool disarm?:bool", "bool", "command", "Group an explicit player at a safe point or near the caller. Requires immunity, bring and teleport access. Damage protection and disarming default on." );
		Add( "session.add", "target:player", "bool", "command", "Add an explicit player to your protected group. Requires immunity and bring access." );
		Add( "session.includes", "owner:player target:player", "bool", "command", "True for the current caller's own group and an explicit participant." );
		Add( "session.remove", "target:player restore:bool", "bool", "command", "Remove an explicit participant; optionally restore position and facing. Requires immunity." );
		Add( "session.end", "", "bool", "command", "End your group and unwind its effects." );
		Add( "session.hud", "title:string actions:string", "void", "command", "Show your group HUD. Use comma-separated label:command:mode[:setting], with add, member or none mode." );
		Event( "tool", "player:player", "Before a tool action. scene.subject is the host aim trace, not saved selections. For both weld endpoints use toolInfo.weld." );
		Event( "weapon.pickup", "player:player", "Cancel a weapon pickup before it reaches inventory. event.asset() gives the prefab path." );
		Event( "weapon.equip", "player:player", "Cancel switching to a weapon. event.asset() gives the prefab path." );
		Event( "space.picked", "player:player points:string", "The caller completed a point selection. No command authority is retained." );
		Event( "carry", "player:player", "A player attempts to carry an object." );
		Event( "damage", "victim:player attacker:player", "A player takes damage." );
		Event( "canticheat.flag", "player:player detector:string", "CAnticheat reported a detection." );
		Event( "setting.changed", "key:string", "A setting changed." );
		Event( "command.before", "command:string caller:player", "Inspect a canonical command name before execution. Some commands cannot be cancelled." );
		Event( "command.after", "command:string caller:player outcome:string", "Observe command outcomes without receiving arguments or caller authority." );
		Event( "stats.changed", "operation:string id:string profile:string", "A local catalog loaded, rebased or committed a change. No caller, upload or command authority." );
		Event( "timer", "key:string", "A module timer fired." );
		Event( "chat.send", "msg:msg", "Inspect or format a message. Use on(\"chat.send\", priority:10) to order handlers." );

		Add( "print", "value:scalar", "void", "any", "Write a value to this module's console." );
		Add( "logs.record", "key:string details:string target?:player", "bool", "any", "Append event.<module>.<key> to Audit. Use a literal lowercase key. Returns false on a full quota (12 per 5 seconds) or write failure. The host supplies the actor, timestamp and module ID." );
		Event( "damage.applied", "victim:player source:string amount:number", "After damage vetoes and scaling. Source: player, self or other (no player credited). Read-only except for logs.include." );
		Event( "player.spawned", "player:player initial:bool", "After a player body spawns. Initial distinguishes the join spawn from respawns. Read-only except for logs.include." );
		Event( "weapon.acquired", "player:player asset:string age:number", "After inventory accepts a weapon. Age is seconds since spawn, or -1 when unobserved. Read-only except for logs.include." );
		Add( "logs.include", "limit?:int", "void", "activity", "Include the current damage.applied, player.spawned or weapon.acquired event once. Keep 1–200 entries per stream (default 200). The largest matching limit wins." );
		Add( "logs.open", "target:player", "bool", "command", "Request the caller's Logs view for an explicit online player argument. Requires admin.audit.read. No log data is returned to scripts." );
		Add( "hooks.emit", "key:string value:string", "void", "any", "Export a literal hook. Publish up to 1024 characters to listeners without passing caller authority." );
		Add( "hooks.read", "reference:string", "string", "any", "Read the latest text from module@version/hook. Empty before the first emission. Write 1.0.0+ to accept newer 1.x releases of the provider." );
		Add( "hooks.send", "reference:string target:player data:string", "bool", "any", "Queue a request to a declared module@version/hook. True means queued, not accepted. At most 256 characters. No authority is delegated." );
		Event( "hooks.request", "sender:string target:player topic:string data:string", "Receive a versioned request. Check the authenticated sender id@version against trusted modules and validate all data." );
		Event( "label.resolve", "target:player", "Read-only query for one player. Use label.show to return a named styled label; no chat text or caller authority is supplied." );
		Add( "label.show", "key:string source:string", "void", "label.resolve", "Export a named per-player style source, up to 512 characters. The first answer by handler priority wins." );
		Add( "hooks.player", "reference:string target:player", "string", "any", "Resolve module@version/hook for this player now, not the last signal. Use label: on ui.chatbox or ui.scoreboard to render it." );
		Add( "ranks.title", "id:string", "string", "any", "Display name for a rank ID, or empty if absent." );
		Add( "ranks.color", "id:string", "string", "any", "Native #rrggbb swatch for a rank ID, or empty if absent." );
		Add( "ranks.exists", "id:string", "bool", "any", "Check a rank ID, including owner." );
		Add( "styles.get", "scope:string key:string", "string", "any", "Read saved source by rank ID, player ID or preset name. Empty when unset." );
		Add( "styles.mayAssign", "key:string", "bool", "command", "Test visibility and this caller's command permission and immunity against a player ID." );
		Add( "styles.set", "scope:string key:string source:string", "bool", "command", "Persist up to 512 characters in this module's rank, player or preset scope. Empty removes it. False on refusal or write failure." );
		Add( "hasPerm", "key:string", "bool", "any", "Check a literal permission in this module's namespace." );
		Add( "kv.get", "key:string", "string", "any", "Read this module's saved text. It stays when the module updates. Absent keys return an empty string." );
		Add( "kv.set", "key:string value:string", "void", "any", "Store text under a key scoped to this module." );
		Add( "kv.delete", "key:string", "void", "any", "Remove one saved key of this module." );
		Add( "kv.previous", "key:string version:string", "string", "any", "Read a key that a release from before Superuser 0.1.17 saved separately. Newer data carries over by itself, so new modules don't need this. Absent keys return empty text." );
		Add( "math.pi", "", "number", "any", "Half a turn in radians." );
		Add( "math.tau", "", "number", "any", "One full turn in radians." );
		Add( "math.e", "", "number", "any", "Natural logarithm base." );
		Add( "math.abs", "x:number", "number", "any", "Absolute value." );
		Add( "math.sign", "x:number", "number", "any", "Return -1, 0 or 1." );
		Add( "math.sqrt", "x:number", "number", "any", "Square root of a non-negative number." );
		Add( "math.cbrt", "x:number", "number", "any", "Real cube root." );
		Add( "math.floor", "x:number", "number", "any", "Round down." );
		Add( "math.ceiling", "x:number", "number", "any", "Round up." );
		Add( "math.truncate", "x:number", "number", "any", "Round toward zero." );
		Add( "math.round", "x:number", "number", "any", "Round to nearest integer, ties to even." );
		Add( "math.exp", "x:number", "number", "any", "Exponential, base e." );
		Add( "math.log", "x:number", "number", "any", "Natural logarithm of a positive value." );
		Add( "math.log2", "x:number", "number", "any", "Base-2 logarithm of a positive value." );
		Add( "math.log10", "x:number", "number", "any", "Base-10 logarithm of a positive value." );
		Add( "math.sin", "x:number", "number", "any", "Sine of radians." );
		Add( "math.cos", "x:number", "number", "any", "Cosine of radians." );
		Add( "math.tan", "x:number", "number", "any", "Tangent of radians." );
		Add( "math.asin", "x:number", "number", "any", "Inverse sine in radians, input -1 to 1." );
		Add( "math.acos", "x:number", "number", "any", "Inverse cosine in radians, input -1 to 1." );
		Add( "math.atan", "x:number", "number", "any", "Inverse tangent in radians." );
		Add( "math.sinh", "x:number", "number", "any", "Hyperbolic sine." );
		Add( "math.cosh", "x:number", "number", "any", "Hyperbolic cosine." );
		Add( "math.tanh", "x:number", "number", "any", "Hyperbolic tangent." );
		Add( "math.asinh", "x:number", "number", "any", "Inverse hyperbolic sine." );
		Add( "math.acosh", "x:number", "number", "any", "Inverse hyperbolic cosine, input at least 1." );
		Add( "math.atanh", "x:number", "number", "any", "Inverse hyperbolic tangent, input between -1 and 1." );
		Add( "math.min", "a:number b:number", "number", "any", "Smaller number." );
		Add( "math.max", "a:number b:number", "number", "any", "Larger number." );
		Add( "math.pow", "base:number exponent:number", "number", "any", "Raise a number to a power." );
		Add( "math.atan2", "y:number x:number", "number", "any", "Signed direction in radians." );
		Add( "math.logBase", "x:number base:number", "number", "any", "Logarithm to a positive base other than 1." );
		Add( "math.rad", "degrees:number", "number", "any", "Degrees to radians." );
		Add( "math.deg", "radians:number", "number", "any", "Radians to degrees." );
		Add( "math.hypot", "x:number y:number", "number", "any", "2D vector length." );
		Add( "math.length", "x:number y:number z:number", "number", "any", "3D vector length." );
		Add( "math.clamp", "x:number min:number max:number", "number", "any", "Clamp to ordered inclusive bounds." );
		Add( "math.lerp", "start:number end:number t:number", "number", "any", "Linear interpolation. Values outside 0 to 1 extrapolate." );
		Add( "math.inverseLerp", "start:number end:number x:number", "number", "any", "Fraction along a nonempty interval." );
		Add( "math.smoothstep", "start:number end:number x:number", "number", "any", "Clamped cubic interpolation over a nonempty interval." );
		Add( "math.mod", "value:number divisor:number", "number", "any", "Remainder with the dividend sign. Divisor cannot be zero." );
		Add( "math.fraction", "x:number", "number", "any", "Fraction in [0, 1)." );
		Add( "math.saturate", "x:number", "number", "any", "Clamp to 0 through 1." );
		Add( "math.distance", "a:number b:number", "number", "any", "Absolute distance." );
		Add( "math.copySign", "magnitude:number sign:number", "number", "any", "Use the magnitude of the first number and sign of the second." );
		Add( "math.remainder", "x:number y:number", "number", "any", "IEEE remainder after rounding the quotient to nearest even." );
		Add( "math.fma", "a:number b:number c:number", "number", "any", "Multiply and add with one rounding." );
		Add( "players.kick", "target:player reason:string", "void", "command", "Kick one player as the authorized caller." );
		Add( "bans.ban", "target:player length:duration reason:string", "void", "command", "Ban one player as the authorized caller, e.g. for 1h." );
		Add( "players.freeze", "target:player", "void", "command", "Freeze a player. Command callers only." );
		Add( "players.unfreeze", "target:player", "void", "command", "Unfreeze a player. Command callers only." );
		Add( "players.goto", "target:player", "void", "command", "Teleport the caller to a player." );
		Add( "players.bring", "target:player", "void", "command", "Bring a player to the caller." );
		Add( "players.health", "target:player amount:number", "void", "command", "Change a player's health as the authorized caller." );
		Add( "props.clear", "target:player", "void", "command", "Clear one player's props as the authorized caller." );
		Add( "space.pick", "count:int height?:number", "bool", "command", "Start picking 1 to 32 world points for the caller. Optional preview height in units, default 128. Fires space.picked on completion." );
		Add( "players.warn", "target:player reason:string", "void", "command", "Issue an audited warning. The host's escalation rules apply." );
		Add( "players.gag", "target:player length:duration reason:string", "void", "command", "Gag voice and public chat through the host's gag command." );
		Add( "players.ungag", "target:player reason:string", "void", "command", "Lift a gag through the host's ungag command." );
		Event( "appearance.ready", "", "The required host appearance provider is ready. Current selections are rechecked automatically." );
		Event( "appearance.applying", "player:player candidate:appearance", "Review this selection before publication or on recheck. Read rank-specific settings, deny or limit only this candidate." );
		Event( "appearance.changed", "player:player", "The host published a new selection for this player." );
		Add( "appearance.get", "target:player", "appearance", "any", "Current host selection: model_path, model_name, source_type, source_id, source_name, thumbnail, scale, opacity and effects." );
		Add( "appearance.sources", "offset?:int", "sources", "any", "Page of up to 32 host sources from a zero-based offset. Use appearance.count and appearance.at." );
		Add( "appearance.count", "rows:sources", "int", "any", "Number of sources in this page." );
		Add( "appearance.at", "rows:sources index:int", "source", "any", "Zero-based source record: source_type, source_id, source_name and visible player usage." );
		Add( "appearance.deny", "reason:string", "void", "appearance.applying", "Reject this candidate before publication. First reason wins." );
		Add( "appearance.limit", "player:player scale:number opacity:number effects:int", "void", "appearance.applying", "Tighten the current candidate's maximum scale, minimum opacity (0 to 1) and maximum effect count." );
		Add( "appearance.reset", "target:player reason:string", "void", "command", "Reset the named player's session appearance. Requires immunity: true." );
		Add( "appearance.apply", "target:player model_path:string source_id:string", "void", "command", "Apply a host-validated model for this session only. Requires immunity: true." );
		Add( "appearance.release", "target:player", "void", "command", "Release a session override so the named player can choose again. Requires immunity: true." );
		Add( "appearance.stripEffects", "target:player", "void", "command", "Strip the named player's effects for this session. Requires immunity: true." );
		Add( "appearance.revalidate", "", "void", "command", "Recheck active selections through appearance.applying after changing stored rules. Does not convey command authority to that event." );
		Add( "addons.is_installed", "ident:string", "bool", "any", "Check a literal addon identifier against enabled host integrations." );
		Add( "addons.matches", "pin:string", "bool", "any", "Match the current tool or weapon against a literal export. Automatically requires its exact revision." );
		Add( "addons.optional", "pin:string", "bool", "any", "Match this export only if installed. Missing or different revisions return false." );
		Add( "addons.available", "pin:string", "bool", "any", "Whether this addon export is installed. Never blocks loading: false when it is missing or a different revision." );
		Add( "addons.require", "pin:string", "bool", "any", "Require a literal addon or export and its revision at module load." );
		Add( "game.require", "id:string", "bool", "any", "Restrict this project to one literal game ID. Omit to allow compatible forks." );
		Add( "event.tool", "", "string", "any", "Lowercase tool mode name in a tool action, otherwise empty." );
		Add( "event.asset", "", "string", "any", "Current spawn or weapon asset path in lowercase, otherwise empty." );
		Add( "players.slay", "target:player", "void", "command", "Apply lethal damage through Sandbox damage protections." );
		Add( "players.respawn", "target:player", "void", "command", "Respawn a player at a game spawn point." );
		Add( "players.armor", "target:player amount:number", "void", "command", "Set armor to a whole number from 0 to 1000." );
		Add( "players.god", "target:player enabled:bool", "void", "command", "Protect a living player from damage for this spawn or remove this script's protection." );
		Add( "players.jail", "target:player radius:number", "void", "command", "Confine a player around their current position, radius 48 to 512 units." );
		Add( "players.release", "target:player", "void", "command", "Release a player from this script's confinement." );
		Add( "players.teleport", "target:player x:number y:number z:number overlapSeconds?:number", "void", "command", "Move to a checked landing point. Omit overlapSeconds for a clear spot, or use 0.25–10 seconds to stack players until player collision pushes them apart. Walls, floors and props still block the move." );
		Add( "players.collision", "target:player enabled:bool seconds?:number", "void", "command", "Temporarily disable collision with players, props and vehicles (false, 0.25–10 seconds, default 2) or restore this module's collision early (true). Never disables the map. Requires admin.players.movement." );
		Add( "players.return", "target:player", "void", "command", "Return to the previous position from this script's last move of this spawn." );
		Add( "players.unstuck", "target:player", "void", "command", "Find a nearby clear landing spot for a stuck player." );
		Add( "players.movement", "target:player stat:string amount:number", "void", "command", "Override walk, run, crouch, jump, acceleration or deceleration for one spawn. Times are in seconds." );
		Add( "players.resetMovement", "target:player", "void", "command", "Restore this script's movement overrides for this spawn." );
		Add( "players.exitNoclip", "target:player", "void", "command", "End active noclip once for the selected player. Requires admin.players.movement and higher immunity. Does not change the player's permission to fly again." );
		Add( "props.freeze", "target:player", "void", "command", "Freeze up to 32 movable standalone props owned by one player." );
		Add( "maps.change", "map:map seconds?:number", "void", "command", "Request a verified map change in 5 to 300 seconds. Defaults to 10." );
		Add( "maps.cancel", "", "void", "command", "Cancel this script's pending map change before loading begins." );
		Add( "server.lock", "seconds:number", "void", "command", "Pause new non-owner joins for 1 to 300 seconds while the caller remains authorized." );
		Add( "server.unlock", "", "void", "command", "End this script's pause on new joins." );
		Add( "game.alive", "target:player", "bool", "any", "Whether the player has a living body." );
		Add( "game.health", "target:player", "number", "any", "Current health, zero if unavailable." );
		Add( "game.maxHealth", "target:player", "number", "any", "Maximum health." );
		Add( "game.armor", "target:player", "number", "any", "Current armor." );
		Add( "game.maxArmor", "target:player", "number", "any", "Maximum armor." );
		Add( "game.god", "target:player", "bool", "any", "Whether Sandbox or a script currently protects this spawn with god mode." );
		Add( "game.spawnProtected", "target:player", "bool", "any", "Whether the spawn is protected." );
		Add( "game.frozen", "target:player", "bool", "any", "Whether a script has frozen this spawn." );
		Add( "game.jailed", "target:player", "bool", "any", "Whether a script has confined this spawn." );
		Add( "game.seated", "target:player", "bool", "any", "Whether the player is seated." );
		Add( "game.movement", "target:player stat:string", "number", "any", "Read walk, run, crouch, jump, acceleration, deceleration, speed, horizontal, vx, vy or vz. Times are seconds." );
		Add( "game.propCount", "target:player", "int", "any", "Count standalone owned props in a bounded host snapshot." );
		Add( "game.frozenPropCount", "target:player", "int", "any", "Count frozen standalone owned props in that snapshot." );
		Add( "game.map", "", "string", "any", "The current map: its package identifier, or its name when the map is a scene. Use game.mapKey to recognise a map in saved data." );
		Add( "game.mapKey", "", "string", "any", "Opaque 64-character fingerprint of this game's map or scene, empty if unavailable. Never exposes file paths." );
		Add( "game.pendingMap", "", "string", "any", "Pending package, or empty if none." );
		Add( "game.mapSeconds", "", "int", "any", "Countdown seconds remaining, or zero outside the countdown." );
		Add( "game.lockSeconds", "", "int", "any", "Seconds remaining on a script pause on new joins." );
		Add( "server.game", "", "string", "any", "Read the active game identifier." );
		Add( "server.hostname", "", "string", "any", "Read the public server name as plain text." );
		Add( "server.map", "", "string", "any", "Read the public network map name." );
		Add( "server.capacity", "", "int", "any", "Read the server player limit." );
		Add( "server.dedicated", "", "bool", "any", "Check whether the game runs on a dedicated host." );
		Add( "server.now", "", "int", "any", "Read UTC Unix seconds for stored deadlines." );
		Add( "server.uptime", "", "int", "any", "Read whole seconds since this host started." );
		Add( "server.clock", "", "number", "any", "Read real elapsed seconds for short intervals, not saved deadlines." );
		Add( "server.rejoining", "", "bool", "any", "Check for replayed joins after a module restart." );
		Add( "server.locale", "", "string", "any", "Read the public server default language code." );
		Add( "people.count", "", "int", "any", "Count visible, connected players for this handler." );
		Add( "people.at", "index:int", "player", "any", "Get a real player by index from zero up to people.count() minus one." );
		Add( "people.online", "target:player", "bool", "any", "Check that a player is visible and connected." );
		Add( "people.hasPerm", "target:player key:string", "bool", "any", "Check a visible player's literal permission in this module." );
		Add( "people.mayAct", "target:player key:string", "bool", "command", "Check caller permission and target immunity for a literal module key." );
		Add( "people.sessionSeconds", "target:player", "int", "any", "Read seconds played this session." );
		Add( "people.playtimeSeconds", "target:player", "int", "any", "Read total seconds played here including the current session." );
		Add( "people.sessions", "target:player", "int", "any", "Read the number of recorded visits." );
		Add( "people.firstSeen", "target:player", "int", "any", "Read first visit in UTC Unix seconds for self or with player access, otherwise zero." );
		Add( "people.key", "prefix:string target:player", "string", "any", "Build a storage key from a valid prefix of up to 27 characters and a player handle." );
		Add( "metrics.ping", "target:player", "int", "any", "Read a visible player's ping in milliseconds." );
		Add( "metrics.packetLoss", "target:player", "number", "any", "Estimated round-trip loss percentage over the last 20 unreliable samples of a visible peer. -1 while unavailable. Advisory only." );
		Add( "metrics.frameMs", "", "number", "any", "Read the latest host frame time in milliseconds." );
		Add( "metrics.fps", "", "number", "any", "Read instantaneous host frames per second." );
		Add( "metrics.tickRate", "", "number", "any", "Read the configured scene tick rate, not measured throughput." );
		Add( "text.lower", "value:string", "string", "any", "Convert text to invariant lowercase." );
		Add( "text.upper", "value:string", "string", "any", "Convert text to invariant uppercase." );
		Add( "text.trim", "value:string", "string", "any", "Trim surrounding whitespace." );
		Add( "text.length", "value:string", "int", "any", "Count UTF-16 code units." );
		Add( "text.code", "value:string index:int", "int", "any", "Read a zero-based UTF-16 code unit, or -1 out of range." );
		Add( "text.is", "value:string index:int kind:string", "bool", "any", "Test upper, lower, control, space, highSurrogate or lowSurrogate at a UTF-16 index. False out of range." );
		Add( "text.compare", "a:string b:string", "int", "any", "Ordinal text ordering: -1 before, 0 equal, 1 after." );
		Add( "text.lastIndex", "value:string part:string", "int", "any", "Last literal substring at a zero-based index, or -1 if absent." );
		Add( "text.pack", "row:string value:scalar", "string", "any", "Append a scalar to a packed row. Start with empty text. Up to 32 fields and 4096 characters." );
		Add( "text.parts", "row:string", "int", "any", "Count fields in a packed row. Invalid rows return -1." );
		Add( "text.part", "row:string index:int", "string", "any", "Read a zero-based field as text, empty for a malformed row or absent field." );
		Add( "text.slice", "value:string start:int length:int", "string", "any", "Take a zero-based UTF-16 range, omitting split characters." );
		Add( "text.contains", "value:string part:string", "bool", "any", "Check for a case-sensitive literal substring." );
		Add( "text.index", "value:string part:string", "int", "any", "Find a literal substring at a zero-based index, or return -1." );
		Add( "text.replace", "value:string find:string replacement:string", "string", "any", "Replace literal matches within the text limit. An empty search changes nothing." );
		Add( "text.duration", "seconds:number", "string", "any", "Display elapsed seconds as a compact duration." );
		Add( "text.seconds", "value:string", "int", "any", "Parse a duration such as 5m into seconds, zero for permanent or -1 if invalid." );
		Add( "text.number", "value:string fallback?:number", "number", "any", "Parse plain decimal text, using the fallback or zero if invalid." );
		Add( "text.integer", "value:string fallback?:int", "int", "any", "Parse a whole counter, using the fallback or zero if invalid." );
		Add( "text.string", "value:scalar", "string", "any", "Convert a scalar to storage or display text." );
		Add( "text.locale", "value:string", "string", "any", "Normalize a supported language code or alias, otherwise return empty text." );
		Add( "text.languageName", "value:string", "string", "any", "Get the native language name for a supported code or alias." );
		Add( "text.validKey", "value:string", "bool", "any", "Check the module storage key format and 48-character limit." );
		Add( "text.hash", "value:string", "string", "any", "Stable lowercase SHA-256 of UTF-8 text for compact storage keys." );
		Add( "space.position", "player:player", "string", "any", "Player body position, or empty if unavailable." );
		Add( "space.aim", "player:player", "string", "any", "Trace from the player's eyes up to 65536 units on the host. Empty on miss." );
		Add( "space.trace", "start:string end:string", "string", "any", "Host ray between two points up to 65536 units apart. Empty on miss or invalid input." );
		Add( "space.target", "", "string", "any", "Event object position or proposed spawn point. Empty without a target. Use space.aim explicitly for a fallback." );
		Add( "space.model", "", "string", "any", "Event model path or spawn asset identifier in lowercase, or empty." );
		Add( "space.owner", "", "string", "any", "Event object's owner ID as text, or empty if unavailable. Not a player handle." );
		Add( "space.point", "x:number y:number z:number", "string", "any", "Make a point rounded to hundredths. Each coordinate must be within 99999.99 of zero." );
		Add( "space.isPoint", "point:string", "bool", "any", "True for one valid point, including a successful trace." );
		Add( "space.x", "point:string", "number", "any", "X coordinate, or zero for an invalid point." );
		Add( "space.y", "point:string", "number", "any", "Y coordinate, or zero for an invalid point." );
		Add( "space.z", "point:string", "number", "any", "Z coordinate, or zero for an invalid point." );
		Add( "space.distance", "a:string b:string", "number", "any", "3D distance between points, or -1 if either is missing." );
		Add( "space.append", "points:string point:string", "string", "any", "Append to a draft starting with empty text. Misses and picks beyond 32 leave the draft unchanged." );
		Add( "space.remove", "points:string index:int", "string", "any", "Remove a zero-based draft point. An invalid index leaves the draft unchanged." );
		Add( "space.at", "value:string index:int", "string", "any", "Read a zero-based point from a draft or shape, or empty if absent." );
		Add( "space.count", "value:string", "int", "any", "Number of defining points in a draft or shape, or zero." );
		Add( "space.kind", "value:string", "string", "any", "Read points, box, sphere or prism, or empty for invalid data." );
		Add( "space.points", "value:string", "string", "any", "Recover the editable point list from a saved shape or draft." );
		Add( "space.floor", "value:string", "number", "any", "Lowest draft height or shape floor, or zero for invalid data." );
		Add( "space.ceiling", "value:string", "number", "any", "Highest draft height or shape ceiling, or zero for invalid data." );
		Add( "space.radius", "value:string", "number", "any", "Sphere radius, or zero for other values." );
		Add( "space.turn", "from:string to:string mix:number", "string", "any", "Pitch,yaw,roll between two rotations, the short way round, for a mix from 0 to 1. Empty if either is invalid." );
		Add( "space.box", "a:string b:string", "string", "any", "Make an axis-aligned box from opposite corners, or empty if invalid." );
		Add( "space.sphere", "center:string radius:number", "string", "any", "Make a sphere with positive radius up to 99999.99, or empty if invalid." );
		Add( "space.prism", "points:string floor:number ceiling:number", "string", "any", "Close 3 to 32 ordered XY corners between absolute Z bounds. Invalid or crossing outlines return empty." );
		Add( "space.valid", "shape:string", "bool", "any", "Check a stored box, sphere or prism. Unfinished drafts are not shapes." );
		Add( "space.contains", "shape:string point:string", "bool", "any", "Test a point including faces, edges and caps. Missing points and invalid shapes never match." );
		Add( "hud.notify", "player:player text:string seconds:int", "bool", "any", "Show a plain notification for 1 to 15 seconds on join or by command." );
		Add( "hud.banner", "player:player title:string text:string seconds:int percent?:int", "bool", "any", "Show a timed card for 1 to 120 seconds, optionally with 0 to 100 percent progress." );
		Add( "hud.announce", "title:string text:string seconds:int percent?:int", "bool", "command", "Send a timed card to the caller and eligible lower-ranked players. Requires admin.modules.manage." );
		Add( "hud.meters", "player:player health:bool armor:bool ammo:bool", "bool", "any", "Choose personal segmented meters on join or by caller command. Respects the game's HUD visibility." );
		Add( "hud.names", "player:player enabled:bool", "bool", "any", "Enable nearby visible player names for the joining player or caller." );
		Add( "hud.badge", "player:player text:string seconds:int", "bool", "command", "Show a bounded overhead badge for 1 to 120 seconds to eligible viewers. Requires admin.modules.manage." );
		Add( "hud.clear", "player:player", "bool", "any", "Release this module's HUD options and messages for one player on join or by command." );
		Add( "timers.after", "seconds:number key:string", "void", "any", "Schedule on(\"timer\")(key) without retaining caller authority." );
		Add( "timers.every", "seconds:number key:string", "void", "any", "Repeat every 0.25 to 86400 real seconds without catch-up or caller authority. Share 16 slots with after." );
		Add( "timers.cancel", "key:string", "int", "any", "Cancel all pending timers for this module and key. Returns how many were cancelled." );
		Add( "timers.pending", "key:string", "int", "any", "Count pending one-shot and repeating timers for this module and key." );
		Add( "buffer.push", "key:string capacity:int value:scalar at?:number", "bool", "any", "Append to a private volatile ring, evicting the oldest at capacity. Time defaults to server.clock. False on quota or capacity change. Up to 4096 keys of 128 characters, 1–256 slots each, 16384 slots and 1048576 text characters total. Modules using archive.save have 131072 slots and 20971520 characters. Opt-in training: keys are separate and cleared when collection stops." );
		Add( "buffer.count", "key:string since?:number until?:number", "int", "any", "Count retained entries between inclusive time bounds. Omitted bounds are open." );
		Add( "buffer.at", "key:string index:int", "string", "any", "Read an entry as text. Zero is oldest. Missing entries return empty text." );
		Add( "buffer.time", "key:string index:int", "number", "any", "Timestamp of an entry, or zero when missing." );
		Add( "buffer.index", "key:string time:number", "int", "any", "Index of the most recently appended entry at or before time, or -1." );
		Add( "buffer.stat", "key:string stat:string since?:number until?:number", "number", "any", "Compute sum, mean, min, max, median or sample deviation on numeric entries between inclusive time bounds. Empty windows return zero." );
		Add( "buffer.size", "", "int", "any", "Number of keys in this module's transient buffers." );
		Add( "buffer.key", "index:int", "string", "any", "Read a zero-based buffer key in insertion order, or empty text if absent." );
		Add( "buffer.clear", "key:string", "void", "any", "Release a ring and its reserved capacity. All rings are released on unload." );
		Add( "ledger.count", "page:int", "int", "any", "Count this module's saved rows on page 0 to 31. They stay when the module updates. Each cold page costs 16 host calls." );
		Add( "ledger.key", "page:int index:int", "string", "any", "Read a key by insertion order, zero-based. Empty if missing." );
		Add( "ledger.get", "page:int key:string", "string", "any", "Read a persisted row as plain text. Empty if missing." );
		Add( "ledger.put", "page:int key:string value:string", "bool", "any", "Insert or replace one key (1 to 128 characters). Up to 128 rows and 32768 serialized characters per page. Shares 12 writes per five seconds with kv. False on storage refusal." );
		Add( "ledger.remove", "page:int key:string", "bool", "any", "Delete a persisted row. False if absent, read-only or over the shared write quota." );
		Add( "event.cancel", "", "void", "cancel", "Veto a spawn, weapon pickup or switch, damage, physgun, tool, carry or permitted command.before event. In toolInfo.weld, roll back that weld and its placement." );
		Add( "chat.broadcast", "segments:message", "void", "any", "Send text or rich segments to everyone." );
		Add( "chat.sendTo", "players:recipients segments:message", "void", "any", "Send text or rich segments to one player or a player array." );
		Add( "chat.private", "target:player segments:message", "void", "command", "Send a private line from the command caller to the selected player and echo it to the caller. Requires an explicit target and respects mutes." );
		Add( "chat.muted", "player:player", "bool", "any", "Whether Core has restricted this player's chat." );
		Add( "chat.span", "text:string @color?:string @bold?:bool @italic?:bool @hover?:string @clickCopy?:string", "segment", "any", "Style a safe text span with a color token or hex." );
		Add( "chat.badge", "text:string @color?:string @bg?:string", "segment", "any", "Make a colored badge with optional background." );
		Add( "chat.gradient", "text:string @from:string @to:string", "segment", "any", "Blend two hex colors across text." );
		Add( "chat.timestamp", "@format?:string", "segment", "any", "Add a timestamp, e.g. format: \"HH:mm\"." );
		Add( "chat.avatar", "player:player", "segment", "any", "Show a player's avatar." );
		Add( "msg.cancel", "", "void", "chat", "Suppress delivery; raw audit logging remains enabled." );
		Add( "msg.setSegments", "segments:segments", "void", "chat", "Replace this message. Include msg.segments to preserve earlier formatting." );

		View( "chat.channel", "id:string prefix:string perm?:string color?:string", "Register a channel with a single punctuation prefix and optional permission." );
		View( "ui.chatbox", "anchor?:string margin?:number width?:number maxHeight?:number background?:string opacity?:number border?:string radius?:number font?:string fontSize?:number lineSpacing?:number fade?:number avatar?:bool compact?:bool accents?:bool tabs?:scalar placeholder?:string counter?:bool switcher?:bool @label?:string @visibleRows?:number @fadeTime?:number @groupSeconds?:number @movable?:bool @rich?:bool @completion?:bool @media?:bool @mediaHosts?:string @mediaMB?:number @mediaCooldown?:number @wheelKey?:string @rankColor?:bool", "Use top-left, bottom-left or platform (20% above the bottom). Follow the active player tag or pin label: module@version/hook. Hold passive lines for fade seconds, then fade over fadeTime. Media requires server approval." );
		const string layout = "title:string columns?:list accent?:string density?:string sort?:string width?:number @theme?:string @mode?:string @cursor?:string @group?:string @prefixes?:string @left?:string @right?:string @search?:bool @friends?:bool @particles?:bool @height?:int @padding?:int @spacing?:int @font?:string @fontSize?:int @weight?:int @background?:string @gradient?:string @foreground?:string @rowColor?:string @borderColor?:string @border?:int @radius?:int @shadow?:int @blur?:int @rowHeight?:int @dim?:int @header?:string @footer?:string @html?:string @css?:string";
		View( "ui.scoreboard", layout + " @label?:string @enabled?:bool @allowEffects?:bool @allowMarkup?:bool @custom?:string", "Offer one roster. Use theme: native, sandbox or custom; mode: hold, toggle or tap; cursor: auto, right or smart. prefixes: auto follows the current player tag with rank fallback; rank or plain opt out. Only label: requires an exact provider. Bind custom: to a local label.show key for a sortable plain-text column." );
		View( "ui.layoutPreset", layout + " @preset:string", "Name a read-only starting layout for ui.layoutEditor. Use literal options; label and server policy belong to ui.scoreboard." );
		Add( "ui.layoutEditor", "@perm:string", "void", "view", "Edit this module's scoreboard with a live simulator, presets and safe template import. Use the same local permission as the enclosing page." );
		View( "ui.markup", "html:string css?:string", "Display a scoped, static HTML/CSS panel. No scripts, external resources, event handlers or raw style injection." );
		View( "ui.playerTag", "name:string", "Use a local label.show export as the default player tag for chat, nameplates and scoreboards." );
		View( "ui.stylePreset", "title:string source:string", "Offer a read-only starting style in ui.assignments. Use up to 48 named, single-line sources." );
		View( "ui.assignments", "command:string", "Edit styled sources by rank, player or preset. Supply a local save command accepting scope, key and source as strings and the same perm:." );
		View( "ui.page", "title:string icon?:string", "Add a module page. Set perm: to restrict visibility." );
		View( "ui.window", "id:string title:string width?:int height?:int resizable?:bool", "Open a movable window. Width 360 to 1080 (640), height 220 to 800 (460). Resizable by default. Close with Escape or the title bar." );
		View( "ui.assetList", "name:string catalog:string", "Edit a string setting from this module with live suggestions. Catalogs: models, entities, tools, weapons, inputs. Requires settings access." );
		View( "ui.rule_list", "id:string label:string description:string placeholder:string autocompleteSource?:string items:string onAdd?:string onRemove?:string onReset?:string", "Edit a local string setting as one rules tab. Use items: with the setting name. Optional autocomplete: registered_tools. Add and remove commands take a string, reset takes no arguments." );
		View( "ui.asset_picker", "title:string assetSource?:string blockedItems:string allowManualId?:bool onToggle?:string onClear?:string @items?:items @getItems?:string @filterItem?:string @tabs?:tabs @extendTabs?:bool @addLabel?:string @removeLabel?:string @selectedLabel?:string @accent?:string @manualIdPlaceholder?:string @validateManualId?:string @formatManualItem?:string", "Bind a string setting to one source: weapons, prefabs, entities, models, tools or inputs via assetSource, literal items, or a named picker.getItems callback. See Custom asset pickers. Toggle takes a string, clear takes no arguments." );
		Add( "picker.contains", "set:set value:string", "bool", "picker", "In picker callbacks, test a tag or selected ID for equality, ignoring case." );
		View( "ui.tab", "surface:string title:string", "Append a tab to logs, ranks, bans, reports, players or an installed module's exact id@version/slot. Use ui.end() after the content." );
		View( "ui.profileTab", "title:string @order?:number", "Append a player profile tab. Lower order comes first (default 100). Buttons pass the selected player or their Steam ID to the first command argument." );
		View( "ui.home", "title:string", "Append a widget after the built-in Home sections. Close with ui.end()." );
		View( "ui.slot", "name:string", "Offer a named tab strip directly inside your page or tab. Other modules must pin its exact release." );
		View( "ui.contextAction", "surface:string label:string command:string icon?:string", "Append a right-click action to players, reports, bans, logs or ranks. First argument: row ID as string, or a player on Players. The command opens for review." );
		View( "ui.playerAction", "label:string command:string icon?:string style?:string", "Run a local command with the selected player as first argument." );
		View( "ui.playerBadge", "text:string tone?:string", "Show a player badge, optionally conditional on perm:." );
		View( "ui.overlay", "id:string title:string size?:string dismissible?:bool acceptDelay?:int command?:string", "Open a bounded overlay (sm, md, lg or full)." );
		View( "ui.drawer", "id:string title:string size?:string dismissible?:bool acceptDelay?:int command?:string", "Show a right-side detail drawer." );
		View( "ui.modal", "title:string command?:string size?:string dismissible?:bool acceptDelay?:int", "Group controls in a native modal." );
		View( "ui.splitPane", "ratio?:number", "Lay out two flexible panes." );
		View( "ui.tabs", "tabs:list editable?:bool reorderable?:bool", "One child per label, e.g. [\"All\",\"Staff\"]." );
		View( "ui.scroll", "", "Start a scrollable region." );
		View( "ui.stack", "gap?:number", "Stack children vertically." );
		View( "ui.row", "gap?:number align?:string", "Arrange children horizontally." );
		View( "ui.grid", "cols:int gap?:number", "Arrange children in columns." );
		View( "ui.card", "title?:string accent?:string", "Group related controls in a card." );
		View( "ui.callout", "type:string title:string text:string", "Show an info, warn, danger or rule notice." );
		View( "ui.divider", "", "Separate sections with a hairline." );
		View( "ui.badge", "text:string color?:string", "Show a compact colored label." );
		View( "ui.stat", "label:string value:scalar", "Show one labeled value or setting." );
		View( "ui.records", "key:string @actions?:string @filters?:string @add?:string @bulk?:string @toolbar?:string @confirm?:string @placeholder?:string @journal?:string @inspect?:string @archive?:string @review?:string @layout?:string @fields?:string @tones?:string @events?:string @jump?:string @storage?:string @empty?:string @emptyTab?:string @groups?:string @cue?:string @eventSource?:string @icons?:string @unit?:string @bannerAction?:string @dangerMenu?:string @dangerActions?:string @emptyIcon?:string @emptyHint?:string @linked?:string", "Private table with page permission. Label:command actions receive the row ID. confirm: command:message pairs separated by semicolons. journal: evidence category. review: actions by entry ID. archive: open command. linked: open a recording from another module's journal. layout: inspector accepts fields (Label:title, badge, date or slot 0 to 7), groups (Badge:Filter), tones (Filter:tone), icons (command:icon), events and storage headings, jump (id,offset command), cue and eventSource streams, empty and emptyTab (Label:Tab). Profile summary shows a meter, metrics, bannerAction and a dangerMenu of dangerActions; @spectate uses the native permission check. Profile feed presents journal entries with counted filters, details and optional emptyIcon and emptyHint." );
		View( "ui.readerEditor", "style:string pages:string display:string behavior:string revision:string notify:string", "Edit this module’s reader settings with an interactive preview. Provide the style key, comma-separated page groups, display and behavior groups, revision key and update label." );
		View( "ui.settingsSave", "label:string", "Stage the scalar settings in the enclosing stack and commit their changes with this button. Other groups still save immediately." );
		View( "ui.settings", "group:string", "Render the current module's authorized settings group and its reset controls." );
		Add( "ui.subject", "", "string", "ui.query", "Selected profile's Steam ID, or empty on a standalone page." );
		Event( "ui.query", "viewer:player key:string start:int", "Read-only request from a permitted viewer. Emit up to eight items per page. start is zero-based, up to 120." );
		Add( "ui.metric", "label:string value:scalar", "void", "ui.query", "Show a summary value. Repeated integer metrics add across pages." );
		Add( "ui.meter", "label:string value:number maximum:number tone?:string", "void", "ui.query", "Show one progress meter, using success, warning, danger or info." );
		Add( "ui.entry", "index:int field:string", "string", "ui.query", "Read a visible journal feed entry by newest-first index. Fields: id, summary, details, actor, status and subtitle. Empty if unavailable." );
		Add( "ui.item", "id:string label:string subtitle?:string badge?:string group?:string detail?:string avatar?:string thumbnail?:string actions?:string tone?:string", "void", "ui.query", "Offer one row. The subtitle is copyable. Use a Steam ID for the avatar. Only declared row actions are available. Use tone for the row's status." );
		Add( "ui.more", "", "void", "ui.query", "Request the next eight rows. Up to 128 per table." );
		View( "ui.button", "label:string command:string style?:string @icon?:string", "Open a local command. Styles: primary, ghost or danger. In a dock, icon names a Superuser glyph." );
		View( "ui.dock", "", "Start an icon dock. Add ui.button children with icon and finish with ui.end()." );
		View( "ui.pillNav", "tabs:list editable?:bool reorderable?:bool", "Start pill navigation. Supply one child per label, then ui.end(). A stack counts as one child." );
		var commit = "label:string command:string @durationMs?:int @icon?:string @doneLabel?:string @disabled?:bool";
		View( "ui.holdButton", commit, "Hold for 2000 ms to open a local command. Release early to cancel." );
		View( "ui.slideCommit", commit, "Slide to the end to open a local command. Arrows move the handle. Home resets and End confirms. The confirmation resets after 1500 ms." );
		View( "ui.fuseButton", commit + " @undoLabel?:string", "Open a local command after a 4000 ms countdown. Click again to cancel. Timed actions never bypass confirmation." );
		var choices = "label:string options:list value?:string bind?:string @disabled?:bool";
		View( "ui.rubberSegment", choices, "Select one of up to 12 labels by click, drag or keyboard. The plate follows your pointer." );
		View( "ui.jellyRadio", choices, "Choose one of up to 12 options. The selection pushes its neighbors aside." );
		var toggle = "label:string value?:bool bind?:string @disabled?:bool";
		View( "ui.squishSwitch", toggle, "Bind a switch to a boolean argument. Click, drag, or press Space." );
		View( "ui.pulseHeart", toggle + " @shape?:string @count?:int", "Toggle a reaction with a rolling count. Shape: heart or star. Include your own vote in count." );
		View( "ui.bellToggle", toggle + " @onLabel?:string @count?:int", "Toggle a notification preference. This only changes the field, not the server subscription." );
		View( "ui.peekRating", "label:string value?:int bind?:string @count?:int @shape?:string @labels?:list @allowClear?:bool @showTip?:bool @readOnly?:bool @disabled?:bool", "Preview and select a rating. Default: five stars. Use heart for hearts, 0 to clear." );
		View( "ui.animatedList", "label:string items:rows value?:string bind?:string @maxHeight?:int @selectOnHover?:bool @loop?:bool @animateOnce?:bool @disabled?:bool", "Pick an ID with arrows and Enter or click. Supply up to 64 names or [id,label,icon,note] rows." );
		View( "ui.latticeLoader", "label:string status?:string @grid?:int @pattern?:string @showTimer?:bool @elapsedMs?:int @step?:int", "A 3 or 4 cell wide grid. Pattern: orbit or sweep. Working shows only the grid by default. The label appears on done or error. Set showTimer to true to show elapsed time." );
		View( "ui.codeSlots", "label:string value?:string bind?:string @length?:int @mask?:bool @disabled?:bool", "Type or paste a module code (2 to 10 digits, default 6). Mask only hides the display. Never request account or authentication codes." );
		var numeric = "label:string value?:number bind?:string min?:number max?:number step?:number @unit?:string @disabled?:bool";
		View( "ui.scrubField", numeric, "Drag a number, type it or use the arrow keys. Defaults to 24 in the range 0 to 100, step 1." );
		View( "ui.cometDial", numeric, "Drag a dial with a trailing arc. Defaults to 62 in the range 0 to 100, step 1." );
		var field = "label:string value?:scalar bind?:string options?:list placeholder?:string name?:string id?:string";
		View( "ui.input", field, "Enter text for a named command argument." );
		View( "ui.toggle", field, "Toggle a boolean argument." );
		View( "ui.select", field, "Choose one of the listed options." );
		View( "ui.glideSelect", "label:string options:list value?:string bind?:string @disabled?:bool @placement?:string", "Choose a value with pointer, typeahead or arrow keys. Placement: bottom (default) or top." );
		View( "ui.wakeSlider", "label:string value?:number bind?:string min?:number max?:number step?:number @bars?:int @height?:int @restHeight?:int @gap?:int @showValue?:bool @unit?:string @disabled?:bool @sensitivity?:number @reach?:number @skew?:number @glide?:number @smoothing?:number", "Bind a stepped number. Default: 50, range 0 to 100, step 1. The 8 to 48 bars rise with speed. Set showValue:true for a readout." );
		View( "ui.statusMark", "label:string status?:string progress?:number @strike?:bool", "Show pending, running, done or failed. Progress runs from 0 to 1. Omit it for a spinner. Done strikes the label unless strike:false." );
		View( "ui.callChip", "label:string argument?:string status?:string @expectedMs?:int @elapsedMs?:int @showTimer?:bool @icon?:string @command?:string", "Show a timed operation: idle, running (default), done or error. Expected time defaults to 2500 ms and never signals completion. An optional local command opens Retry on error." );
		View( "ui.keyReveal", "label:string value:string @copyable?:bool @disabled?:bool", "Hold to reveal up to 128 characters for five seconds. Copy is on by default. Display masking only: the value reaches the viewer. Never put credentials in source or settings." );
		View( "ui.mentionDeck", "label:string items:rows bind?:string @value?:list @placeholder?:string @maxItems?:int @showType?:bool @disabled?:bool", "Pick up to 5 mentions by default (1 to 16). Supply names or [id,label,type] rows. Bind the comma-separated IDs to a string argument." );
		View( "ui.colorPicker", field, "Choose a semantic accent or hex value." );
		View( "ui.copyChip", "label:string value:string", "Copy a value to the clipboard on click." );
		View( "ui.richText", "content:string bind?:string", "Render rich text or preview an editor's local binding." );
		View( "ui.richTextEditor", "value:string bind?:string toolbar?:list", "Edit rich text. Share a local bind with ui.richText." );
		View( "ui.webView", "url:string fallbackTitle?:string fallbackText?:string", "Show a public HTTPS address and fallback message. Open a trusted site only with player confirmation." );
		View( "ui.html", "content:string bind?:string @format?:string", "Render HTML, Markdown or plain text in the shared theme. Links need consent. Bind a setting for live preview." );
		View( "ui.domainStatus", "name:string", "Show whether the URL setting is trusted. Only owners can edit domains." );
		View( "ui.end", "", "Close the current container." );
		Platform();
	}

	// Everything added after the original catalogs needs the runtime that introduced it.
	static void Platform()
	{
		var known = Builtins.Count;
		SBExportsCatalog.Load();
		SBPanelCatalog.Load();
		SBMenuCatalog.Load();
		SBGuiCatalog.Load();
		SBDataCatalog.Load();
		var index = 0;
		foreach ( var spec in Builtins.Values )
			if ( index++ >= known && spec.Name != "ui.table" ) spec.Since = SBProgram.Platform;
		known = Builtins.Count;
		SBSurfaceCatalog.Load();
		SBChatSurfaceCatalog.Load();
		Add( "profiler.read", "field:string back:int", "number", "any", "Server sample, 0 for latest or 1–899 samples ago. -1 if absent. Fields: time, ticks, target, frameMs, peakMs, p99Ms, scriptMs, awake, bodies, entities, inKBs, outKBs, fps, ping, spikeMs, props, ragdolls, particles, decals, joints, npcs, physicsMs, stepMs, sceneMs, intervalMs, limited, scanAgeSec, loadPct, longestIntervalMs." );
		Add( "profiler.metric", "key:string value:number", "bool", "any", "Publish up to four signed gauges per module. The latest values are sampled once a second." );
		Add( "profiler.threshold", "key:string value:number", "bool", "any", "Set spikeMs, warningPct, alerts (1 on), cooldownSec, scanSec, clusterSize or fastSpeed. Zero disables a spike, warning or alert. Stop to restore previous rules." );
		Add( "profiler.alert", "text:string", "bool", "any", "Custom staff alert prefix, up to 80 characters. Empty resets it." );
		Add( "profiler.detail", "field:string back:int", "string", "any", "Read measured cause, part or module for spike 0–47. Separate scan context: change, scanOffsetSec, likelyPile, likelyOwner, owner, cluster and model. Empty if unavailable." );
		Add( "profiler.action", "row:string label:string command:string", "bool", "any", "Offer a local command on player, cluster, model or module rows. Requires one player argument with immunity, or one string for cluster centre, model path or module ID. Eight offers per module." );
		Add( "profiler.freeze", "position:string", "bool", "command", "Queue a freeze for the selected cluster from its row command. Requires admin.performance.act, active selection and live spawn checks." );
		Event( "profiler.spike", "ms:number awake:int", "After a spike is captured. Never runs in the sampler." );
		Event( "profiler.health", "previous:string current:string", "The host changed health: Healthy, Degraded or Critical." );
		index = 0;
		foreach ( var spec in Builtins.Values ) if ( index++ >= known ) spec.Since = SBProgram.Profiler;
		Add( "player.hidden", "target:player", "bool", "any", "Check whether vanish hides this player, still true in leave. Announce and name nobody it is true for. In a command, a caller without admin.vanish always gets false." );
		Builtins["player.hidden"].Since = SBProgram.HiddenStaff;
		known = Builtins.Count;
		Event( "stop", "", "Once just before the module stops or unloads. No caller authority." );
		Event( "combat.batch", "count:int", "Finished trigger-pull records delivered in bounded batches. Read each record with combat.pull or combat.pullNum." );
		Add( "combat.pull", "index:int field:string", "string", "combat.batch", "Read one field of a batched trigger pull: shooter, weapon, weaponName, target, zone, damage, distance, moving, airborne, turn, throughWorld, kill, opening, explosive, shot, ttk, hit, inContact, flags or record." );
		Add( "combat.pullNum", "index:int field:string", "number", "combat.batch", "Read one numeric field of a batched trigger pull: damage, distance, turn, ttk, zone (-1 to 8) or flags." );
		Event( "combat.summary", "count:int", "Per-shooter, per-weapon combat totals rolled up over each batch. Read each group with combat.group or combat.groupNum." );
		Add( "combat.group", "index:int field:string", "string", "combat.summary", "Read one field of a summarized combat group: shooter, weapon, weaponName, explosive, totals, allTotals, zones, zoneTotals, openZones, followZones, killTurns, killVictims, victims, victimHits or victimHeads." );
		Add( "combat.groupNum", "index:int field:string", "number", "combat.summary", "Read one numeric field of a summarized combat group: shots, openingShots, contactShots, contactOpeningShots, hits, openingHits, damage, distanceSum, movingHits, movingHeadHits, throughWorldHits, kills, ttkSum, ttkCount or victimCount." );
		Pure( 6, "samples.add", "left:string right:string", "string", "Element-wise sum of two numeric text.pack rows of the same length. An empty side acts as zeros." );
		Pure( 6, "samples.scale", "row:string factor:number mode?:string", "string", "Multiply every element of a numeric text.pack row by a finite factor. Optional mode: floor or round." );
		Add( "ui.filter", "", "string", "ui.query", "Current local filter bound to this query control, or empty." );
		Add( "ui.tableRow", "id:string cells:string tone?:string badge?:int tip?:string", "void", "ui.query", "Emit one table row with text.pack cells, optional semantic tone, zero-based badge column and hover tip. A row whose ID contains the Steam ID of staff hidden from this viewer is left out. Cells and tips are shown as given: leave out hidden players yourself." );
		Add( "ui.zone", "id:string label:string intensity:number detail?:string tip?:string", "void", "ui.query", "Emit one named zone for a zone map. Its 0 to 1 intensity shades the zone and is shown as a percentage. Optional short detail, such as a count, and a hover tip (160 characters)." );
		View( "ui.zoneMap", "key:string shape:string @title?:string @bind?:string @empty?:string @emptyIcon?:string @emptyHint?:string @emptyTab?:string", "Display up to 16 named zones shaded by 0 to 1 intensity on a fixed shape (figure, radial or grid). The same query can fill the rest: ui.item shows its badge as a number above the map with detail as the hint, or with a tone a status line of label and detail. ui.metric adds a strip below. emptyTab: Label:Tab opens that tab when the first answer has no data. Refreshes every 5 to 15 seconds." );
		index = 0;
		foreach ( var spec in Builtins.Values ) if ( index++ >= known ) spec.Since = SBProgram.LiveViews;
	}

	public static SBSpec Find( string name )
	{
		Load();
		return Builtins.ContainsKey( name ) ? Builtins[name] : null;
	}

	public static IEnumerable<SBSpec> All()
	{
		Load();
		return Builtins.Values;
	}

	public static List<string> Signatures()
	{
		Load();
		var entries = new List<string>
		{
			"module - Declare the module id, name, version, author and description.", "settings - Declare typed server settings.",
			"permissions - Explicit manifest requests: [\"ui.web_view\", \"http.read\"]. Both require trusted HTTPS domains.",
			"command - Declare typed arguments, a permission and a command body.", "on - Listen for an event, optionally with priority:.",
			"bulk: true - With immunity: true, queue one non-ban action for up to 32 players. Requires admin.players.bulk and the native permission. Append the preview code within 30s unless the owner enabled immediate execution for your rank.",
			"let - Bind a local variable.", "if - Branch on a boolean.", "else - Alternative branch.", "while - Loop within the instruction budget.",
			"return - Stop this handler. In a picker callback, return the required value.", "true - Boolean true.", "false - Boolean false.",
			"when settings.enabled { ... } - Gate commands and event handlers with a boolean setting.",
			"picker.getItems \"name\"(query, tab, context) - Return up to 32 items. Read context.key and context.selected.",
			"picker.filterItem \"name\"(item, query, tab, selected) - Return a bool for this item and tab.",
			"picker.validateManualId \"name\"(raw) - Return {ok:bool, error?:string}.",
			"picker.formatManualItem \"name\"(raw) - Return an item with id:raw and a display label.",
			"@label(text) - Setting title.", "@range(min, max) - Inclusive numeric bounds.", "@group(text) - Setting group.", "@description(text) - Setting help.",
			"@advanced(bool) - Fold the setting until advanced options are opened.",
			"@document(bool) - Edit a multiline string of up to 1,800 characters.",
			"player.name - Display name.", "player.id - Steam ID as text.", "player.rank - Rank name.", "caller - Command caller.",
			"msg.sender - Sending player.", "msg.text - Raw text.", "msg.channel - Channel id.", "msg.segments - Existing rich segments."
		};
		foreach ( var spec in Builtins.Values ) entries.Add( spec.Signature );
		return entries;
	}
}
