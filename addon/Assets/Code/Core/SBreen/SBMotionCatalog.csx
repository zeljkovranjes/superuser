/// <summary>Host observations only. Keep point values compatible with space.*; no scene or connection handles.</summary>
public static class SBMotionCatalog
{
	public static bool Uses( string name ) => name.StartsWith( "motion." ) || name.StartsWith( "clock." ) || name.StartsWith( "sight." ) || name.StartsWith( "views." ) || name.StartsWith( "peers." );

	public static void Load()
	{
		SBCatalog.Event( "motion.tick", "now:number", "Host observer at most ten times per real second. No catch-up bursts or caller authority. Times use server.clock." );
		SBCatalog.Event( "motion.sample", "target:player now:number", "Host observer per visible connection, at most 10 Hz. Up to 32 per tick in rotation, including players without bodies. No caller authority. Use actual server.clock intervals." );
		SBCatalog.Event( "motion.moved", "target:player", "A module intentionally moved this player. No command authority." );
		SBCatalog.Event( "peers.request", "target:player count:int", "Number of requests received before host admission, coalesced by sender. Observer only, no request data." );
		SBCatalog.Event( "views.reply", "target:player tag:string matched:bool intact:bool position:string at:number", "A bounded reply from a polled peer. Matched means outstanding for this caller. Intact checks the payload checksum, not the truth of the report. Empty position if no camera." );
		SBCatalog.Add( "clock.simulation", "", "number", "any", "Scaled simulation time, in seconds." );
		SBCatalog.Add( "clock.random", "", "number", "any", "Uniform sample in [0,1] for timing jitter. Not a secret." );
		SBCatalog.Add( "clock.frame", "back:int", "number", "any", "Host frame timestamp, newest first (0 to 511); -1 outside retained history." );
		SBCatalog.Add( "clock.fixed", "back:int", "number", "any", "Host fixed update timestamp, newest first (0 to 511); catch-up steps at the same time count once. Missing: -1." );
		SBCatalog.Add( "peers.host", "target:player", "bool", "any", "Whether this visible connection hosts the game." );
		SBCatalog.Add( "peers.canSpawn", "target:player", "bool", "any", "Whether this visible connection can create network objects. Never grants spawn authority." );
		SBCatalog.Add( "peers.session", "target:player", "string", "any", "Opaque local key for this visible connection until disconnect. Not a network ID or a player handle." );
		SBCatalog.Add( "peers.immunity", "target:player", "int", "any", "Visible player's effective rank immunity. This does not authorize actions." );
		SBCatalog.Add( "peers.connections", "target:player", "int", "any", "Current active connections for the same visible account." );
		SBCatalog.Add( "peers.joins", "target:player seconds:number", "int", "any", "Arrivals for this account within up to 3600 seconds, from the last 1024 observed joins. Excludes startup replay." );
		SBCatalog.Add( "peers.returns", "target:player seconds:number gap:number", "int", "any", "Arrivals within that window that followed a disconnect by at most gap seconds." );
		SBCatalog.Add( "peers.accounts", "target:player seconds:number", "int", "any", "Distinct visible accounts sharing this public endpoint in the join window. No addresses or identifiers. Zero for local/relay networks. Staff or host observers only." );
		SBCatalog.Add( "motion.read", "target:player field:string", "string", "any", "Host observations, empty if unknown. ping (ms), tick (configured Hz), body (opaque spawn key), position, velocityZ, groundVelocity, gravity (world Z), speed (larger walk/run setting), jump (configured speed), jumpDown, leftDown, rightDown (host/staff observed actions), finite (raw feet, velocity, wish, eye and angles), ladder (climbing), water (swimming), mode (walk/swim/ladder/seated/noclip/other), vehicle, physics (held), noclip (observed), allowed (game noclip permission). Booleans: true/false. Body history: changes (sampled position transitions, not packets or input commands), noclipAt (last sampled active), movedAt (last deliberate module move), times in server.clock seconds." );
		SBCatalog.Add( "motion.samples", "target:player", "int", "any", "Retained host poses for this body (up to 512, sampled at most 100 Hz)." );
		SBCatalog.Add( "motion.at", "target:player back:int", "number", "any", "Host timestamp for a pose, newest first, or -1." );
		SBCatalog.Add( "motion.position", "target:player time:number", "string", "any", "Interpolated feet at host time, or empty outside retained poses." );
		SBCatalog.Add( "motion.path", "target:player since:number", "string", "any", "Up to 16 retained poses after a host time as packed feet and view angles, for archive.motion. Empty for a new body or without newer poses." );
		SBCatalog.Add( "motion.pitch", "target:player time?:number", "number", "any", "Pitch in degrees (down positive), live or interpolated. Zero if unavailable." );
		SBCatalog.Add( "motion.yaw", "target:player time?:number", "number", "any", "Yaw in degrees (left positive), live or interpolated over the shortest arc. Zero if unavailable." );
		SBCatalog.Add( "motion.finite", "target:player time?:number", "bool", "any", "Both pitch and yaw are finite, live or at the surrounding pose samples." );
		SBCatalog.Add( "motion.grounded", "target:player time?:number", "bool", "any", "Controller ground contact, live or at the last pose at or before time. Use sight.box for a custom support test." );
		SBCatalog.Add( "motion.eye", "target:player", "string", "any", "Host controller eye position, or empty." );
		SBCatalog.Add( "motion.offset", "target:player", "string", "any", "Configured camera offset vector, or empty." );
		SBCatalog.Add( "motion.velocity", "target:player", "string", "any", "Controller velocity vector, or empty." );
		SBCatalog.Add( "motion.wish", "target:player", "string", "any", "Desired movement vector observed by the host. Not a raw client key state." );
		SBCatalog.Add( "motion.crouched", "target:player", "bool", "any", "Host controller is ducking." );
		SBCatalog.Add( "motion.seated", "target:player", "bool", "any", "Controller uses the engine's seated movement mode." );
		SBCatalog.Add( "motion.root", "target:player", "bool", "any", "Controller is at the root of its hierarchy." );
		SBCatalog.Add( "motion.limit", "target:player", "number", "any", "Controller pitch clamp, degrees." );
		SBCatalog.Add( "motion.reach", "target:player", "number", "any", "Configured interaction reach, in units." );
		SBCatalog.Add( "motion.coyote", "target:player", "number", "any", "Controller jump allowance after losing ground, seconds." );
		var volume = "target:player point:string from:number to:number radius:number height:number";
		SBCatalog.Add( "motion.nearest", volume, "number", "any", "Minimum distance to an upright cylinder placed at each sampled position in the inclusive window. Zero inside; -1 for no samples." );
		SBCatalog.Add( "motion.contactAt", volume, "number", "any", "Last sampled host timestamp when that moving cylinder contained the point; -1 if none." );
		SBCatalog.Add( "sight.angle", "pitch:number yaw:number otherPitch:number otherYaw:number", "number", "any", "Angular distance in degrees between two view directions." );
		SBCatalog.Add( "sight.sweep", "pitch:number yaw:number startPitch:number startYaw:number endPitch:number endYaw:number", "number", "any", "Smallest angular distance to the chord between two view directions, in degrees." );
		SBCatalog.Add( "sight.cylinder", "eye:string pitch:number yaw:number feet:string radius:number height:number", "number", "any", "Angular clearance in degrees from an upright volume at the ray's projected height. 180 behind, -1 for invalid geometry." );
		var filter = " ignore:player mode:string omitSubject?:bool";
		SBCatalog.Add( "sight.ray", "start:string end:string" + filter, "bool", "any", "Run a host ray up to 65536 units ignoring a player hierarchy and optionally the event subject. Modes: solid, world, visibility, tool, grip, floor, map, walls, ladder, water. True for a valid query, including a miss." );
		SBCatalog.Add( "sight.box", "start:string end:string mins:string maxs:string" + filter, "bool", "any", "Sweep a box or test overlap at one point, with offsets up to 512. Same modes and result as sight.ray." );
		SBCatalog.Add( "sight.sphere", "start:string end:string radius:number" + filter, "bool", "any", "Sweep a sphere or test overlap at one point, radius up to 512. Same modes and result as sight.ray." );
		SBCatalog.Add( "sight.survey", "center:string radius:number", "int", "any", "Outline the fixed floors and walls around a point for preview.survey, a little per call. Call again with the same arguments: -1 while working, then the number of rows, kept until another place is asked for. At most 48 by 48 steps of 48 units." );
		SBCatalog.Add( "sight.outline", "row:int", "string", "any", "One finished sight.survey row, or empty." );
		SBCatalog.Add( "sight.hit", "", "bool", "any", "Last query in this handler hit something." );
		SBCatalog.Add( "sight.solid", "", "bool", "any", "Last query started inside a solid." );
		SBCatalog.Add( "sight.dynamic", "", "bool", "any", "Last hit component was a rigid body." );
		SBCatalog.Add( "sight.end", "", "string", "any", "Last query end position, or empty if unavailable." );
		SBCatalog.Add( "sight.normal", "", "string", "any", "Last hit surface normal as a vector, or empty." );
		SBCatalog.Add( "sight.fraction", "", "number", "any", "Fraction traveled (0 to 1), or -1 without a valid query." );
		SBCatalog.Add( "sight.player", "target:player", "bool", "any", "Last hit belongs to this visible player's body hierarchy." );
		SBCatalog.Add( "sight.subject", "", "bool", "any", "Last hit belongs to this event's subject hierarchy." );
		SBCatalog.Add( "sight.name", "", "string", "any", "Safe display label of last hit, or empty." );
		SBCatalog.Add( "views.poll", "target:player", "string", "motion.tick", "In motion.tick request one remote camera sample. Returns a host-generated correlation tag, or empty if not sent. Rate limited per peer and module." );
		SBCatalog.Add( "views.position", "target:player", "string", "any", "Last matched camera point reported to this module, or empty. Not authoritative. Staff or host observers only." );
		SBCatalog.Add( "views.at", "target:player", "number", "any", "Host time of last matched report, or -1. Staff or host observers only." );
		SBCatalog.Add( "views.dropped", "", "int", "any", "Rate or queue drops on this module's current camera channel. Staff or host observers only." );
		SBCatalog.Add( "sight.marker", "viewer:player point:string yaw:number opacity:number", "bool", "motion.tick", "Lease one non-interactive local pose reference to a viewer for up to one second. Opacity 0 to 1. No player data or gameplay object is sent." );
		SBCatalog.Add( "sight.remove", "", "void", "motion.tick", "Release this module's pose reference now." );
	}
}
