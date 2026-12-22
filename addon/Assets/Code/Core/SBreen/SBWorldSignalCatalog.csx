/// <summary>Live observations, not rule decisions. Object keys only identify things already seen by this module.</summary>
public static class SBWorldSignalCatalog
{
	public static bool Uses( string name )
	{
		if ( name.StartsWith( "events." ) ) name = name.Substring( 7 );
		return name.StartsWith( "observe." ) || name.StartsWith( "combat." ) || name.StartsWith( "scene." ) || name.StartsWith( "vehicle." )
			|| name.StartsWith( "gripState." ) || name.StartsWith( "spawnInfo." ) || name.StartsWith( "toolInfo." );
	}

	// These event sources may be absent. Their scalar queries have unambiguous missing results.
	public static bool Optional( string name ) => name.StartsWith( "observe." ) || name.StartsWith( "events.observe." )
		|| name == "events.combat.fired" || name == "events.combat.ammo"
		|| name == "events.combat.damage" || name == "events.combat.strike" || name == "events.combat.died" || name == "events.combat.blast"
		|| name == "events.combat.batch" || name == "events.combat.summary"
		|| name == "combat.active" || name == "combat.read" || name == "combat.hit" || name == "combat.tag"
		|| name == "combat.pull" || name == "combat.pullNum"
		|| name == "combat.group" || name == "combat.groupNum";

	public static void Load()
	{
		SBCatalog.Event( "combat.fired", "player:player weapon:string", "One host-observed attack volley. Read its exact weapon with combat.read; no randomized client spread is inferred." );
		SBCatalog.Event( "combat.ammo", "player:player weapon:string", "An inventory weapon's clip, reserve or reload state changed since the previous frame. Includes holstered weapons." );
		SBCatalog.Event( "combat.damage", "", "A damage request, including non-player hits. Use combat.hit and combat.tag. event.cancel vetoes only this request." );
		SBCatalog.Event( "combat.strike", "shooter:player", "A damage request whose credited player also owns the weapon. Same combat.hit, combat.tag and event.cancel scope as combat.damage. No caller authority. No events without a provider." );
		SBCatalog.Event( "combat.died", "victim:player killer:string", "A player died. Killer is the credited player ID or empty. combat.hit and combat.tag describe the death." );
		SBCatalog.Event( "combat.blast", "position:string radius:number", "After a blast, even when it injured nobody. scene.subject is the explosive source." );
		SBCatalog.Add( "combat.active", "target:player", "string", "any", "Current weapon object key, empty when holstered." );
		SBCatalog.Add( "combat.inventory", "target:player", "int", "any", "Snapshot up to 64 carried weapons including holstered items. Returns count; use scene.at for their keys." );
		SBCatalog.Add( "combat.read", "weapon:string field:string", "string", "any", "Live weapon: id, path, package, class, category, kind (primary family), name, owner, origin, direction, end (current retrace, not a shot), aiming, scoped, usesAmmo, usesClip1/2, clip1/2, ammo1/2, max1/2, reloading, delay, secondaryDelay, automatic, secondaryAutomatic, reloadTime, range, radius, pellets, damage, headMultiplier, penetration (confirmed follow-through only), speed, spreadBase, spreadGrowth, spreadCurrent, spreadScale, spreadRecovery, adsScale, recoil, recoilYaw (min,max,0), primaryDown, secondaryDown (host/staff observed actions). Missing values are empty." );
		SBCatalog.Add( "combat.catalog", "id:string field:string", "string", "command", "Installed stats weapon: icon, mount or mountTitle. Empty when unknown. Use stats.id for the ID." );
		SBCatalog.Add( "combat.model", "target:player field:string", "string", "any", "World weapon model: path, source, mins, maxs, position, rotation (angles), scale, hold, fallback, relative. Relative poses use the hold-bone prefab." );
		SBCatalog.Add( "combat.hit", "field:string", "string", "any", "combat.damage, combat.strike or observe.hurt: origin, position, amount (requested), impulse, bone, boneLocal (host pose), victim, attacker, instigator, weapon (object keys); target, source, shooter (player IDs). Death has victim, instigator, weapon, target and source. Empty outside the event or when absent." );
		SBCatalog.Add( "combat.tag", "tag:string", "bool", "any", "Has this damage or death tag? False outside these events." );
		SBCatalog.Add( "combat.remove", "target:player weapon:string", "void", "command", "Remove an explicit lower-ranked player's weapon via their inventory. Requires immunity, module management and freeze." );

		SBCatalog.Event( "gripState.request", "player:player mode:string", "Host physics request: hand, hold (fixed step), action (other physgun operation). scene.subject is the root. May veto with event.cancel." );
		SBCatalog.Event( "gripState.settled", "player:player mode:string cancelled:bool", "Final decision on the next fixed update. Includes hand drops (mode throw or drop) and actions. Read the same body again for its resulting velocity." );
		SBCatalog.Event( "gripState.dropped", "player:player thrown:bool", "Hand dropped its object, before a throw impulse. scene.subject is the root." );
		SBCatalog.Add( "gripState.read", "target:player field:string", "string", "any", "Host state: object, body, hover, hand, handBody (keys), active, pulling, point, offset, range, carrying, allowCarry, throwSpeed. Empty when unavailable." );
		SBCatalog.Add( "gripState.event", "field:string", "string", "any", "Request or settled hand data: mass, maxMass, body. All request modes: cancelled. Empty otherwise." );
		SBCatalog.Add( "vehicle.read", "target:player field:string", "string", "any", "Player transport: drive (object key), physics, center, allowed, speed, sprint, seat (seat ancestor), sitting (movement mode), vehicle (vehicle root key)." );
		SBCatalog.Add( "vehicle.stop", "target:player", "void", "command", "End an explicit lower-ranked player's prop drive through Sandbox. Requires immunity, module management, freeze and server settings access." );
		SBCatalog.Event( "spawnInfo.placed", "player:player count:int", "Post-spawn. scene.created gives up to 512 objects. spawnInfo.read describes the source." );
		SBCatalog.Event( "toolInfo.weld", "player:player first:string second:string start:string end:string firstMap:bool secondMap:bool", "Review both Sandbox weld selections. first and second are scene keys; start and end are world contact points before placement. Static world collisions can have a map flag and a point but no visible key. event.cancel rolls back the joint and any Easy Weld movement." );
		SBCatalog.Event( "toolInfo.applied", "player:player count:int", "Post-tool action. event.tool is the tool type. scene.created gives up to 512 new objects." );
		SBCatalog.Add( "spawnInfo.read", "field:string", "string", "any", "In prop_spawn and spawnInfo.placed: source (dupe, cloud or local), package, title, path, weapon (bool), name, characters and size (dupe extents). Never returns the payload." );
		SBCatalog.Add( "toolInfo.removed", "index:int field:string", "string", "any", "In toolInfo.applied for a remover: name, owner and selectable of up to 64 freshly removed owned roots. Zero-based; empty when absent." );
		SBCatalog.Add( "scene.created", "index:int", "string", "any", "Object at zero-based index during post-spawn or post-tool, empty outside." );
		SBCatalog.Add( "scene.subject", "", "string", "any", "Current event's object key, or empty. No authority is attached to a key." );
		SBCatalog.Add( "scene.body", "target:player", "string", "any", "Current visible player body key. Changes on respawn." );
		SBCatalog.Add( "scene.hit", "", "string", "any", "Object key of the latest sight trace, or empty on miss." );
		SBCatalog.Add( "scene.read", "object:string field:string", "string", "any", "Observed object: root, parent, body, name, path, owner, creator, simulator, player, position, rotation, scale, finite, mins, maxs, velocity, thrown, motion, active, mass, prefab, world (root tag), map (map geometry or static fixture), jail, noclip, flung, driven, camera (view position). Empty if unavailable." );
		SBCatalog.Add( "scene.model", "object:string field:string", "string", "any", "World mesh: path, source, position, rotation, scale, mins and maxs (local model bounds). Includes mounted collision-only props." );
		SBCatalog.Add( "scene.list", "kind:string key?:string radius?:number start?:int", "int", "any", "Replace scene.at results. Kinds: cameras, pushes, network (root objects), nearby (key is a point, radius up to 2048), tree, bodies, connected, links (key is an object). Optional zero-based start; bounded to 512 results." );
		SBCatalog.Add( "scene.at", "index:int", "string", "any", "Object key from the latest scene.list or combat.inventory, by zero-based index. Empty for invalid or expired objects." );
		SBCatalog.Add( "scene.closest", "object:string point:string", "string", "any", "Closest point of a rigidbody, or empty if unavailable." );
		SBCatalog.Add( "scene.bounds", "field:string", "string", "any", "World extent mins or maxs, from map instances, terrain and static non-prop geometry. Empty while unavailable." );
		SBCatalog.Add( "scene.pvp", "", "bool", "any", "Sandbox's current PvP setting." );
		SBCatalog.Add( "scene.maySelect", "target:player object:string", "bool", "any", "Ask the object's tool-selection handlers for this player. Never grants access." );
		SBCatalog.Add( "scene.visualCount", "object:string", "int", "any", "Snapshot visual components on an object and its descendants. Inspects at most 512 components." );
		SBCatalog.Add( "scene.visual", "object:string index:int field:string", "string", "any", "From scene.visualCount: kind (outline, lights, sky, fog, postprocess, cameras), class, object key, prefab or active. Empty on miss." );
		SBCatalog.Add( "scene.removeVisual", "target:player object:string index:int", "void", "command", "Remove one observed visual on a lower-ranked player's removable owned object. Requires immunity, module management and world props access." );
		SBCatalog.Add( "scene.remove", "target:player object:string", "void", "command", "Remove one standalone owned object. Requires immunity, module management and world props access." );
		SBCatalog.Add( "scene.velocity", "target:player object:string value:string", "void", "command", "Reduce an owned body's speed along its current direction using a velocity point. Requires immunity, module management and world props access." );
		SBCatalog.Add( "scene.collision", "target:player object:string enabled:bool seconds?:number", "void", "command", "Disable a removable owned physics entity's collision with players, props and vehicles (false, 0.25–10 seconds, default 2) or restore this module's collision early (true). Requires immunity, module management and world props access." );
	}
}
