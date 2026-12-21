/// <summary>GMod-inspired sandbox construction, prop geometry/asset helpers, and server quota calculations.</summary>
public static class SBBuildKitCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 18, "build.axis_snap", "point:string axis:string step:number", "string", "Snap one axis (x, y or z) of a point to step >= 0.01, leaving the other axes unchanged. Empty on overflow." );
		SBCatalog.Pure( 18, "build.grid_snap", "point:string step_xy:number step_z:number origin?:string", "string", "Snap XY to step_xy and Z to step_z (each >= 0.01) relative to an optional origin point (default 0,0,0). Empty on overflow." );
		SBCatalog.Pure( 18, "build.angle_snap", "angles:string step:number", "string", "Snap pitch, yaw and roll degrees to step (0 < step <= 180), wrapped into [-180, 180)." );
		SBCatalog.Pure( 18, "build.cardinal_yaw", "yaw:number", "number", "Snap a yaw angle in degrees to the nearest 90-degree cardinal heading (0, 90, -90 or -180)." );
		SBCatalog.Pure( 18, "build.face_normal", "face:string", "string", "Unit axis vector for a face name: front (+x), back (-x), left (+y), right (-y), up (+z) or down (-z)." );
		SBCatalog.Pure( 18, "build.stack_offset", "box:string direction:string gap?:number", "string", "World translation vector to stack an identical box flush against a face direction, plus optional signed gap. Empty on overflow." );
		SBCatalog.Pure( 18, "build.stack_next", "box:string direction:string step_index:int gap?:number", "string", "Box bounds at step_index (0 to 32) stacked along a face direction with optional signed gap. Empty on overflow." );
		SBCatalog.Pure( 18, "build.stack_relative", "size:string angles:string direction:string gap?:number", "string", "World translation delta to stack a rotated prop of non-negative local size (sx,sy,sz) and angles along its local face direction, plus optional gap. Empty on overflow." );
		SBCatalog.Pure( 18, "build.nudge", "point:string angles:string direction:string distance:number", "string", "Move a point along a local face direction (front/back/left/right/up/down) of angles by signed distance. Empty on overflow." );
		SBCatalog.Pure( 18, "build.align_boxes", "source_box:string target_box:string axis:string mode:string gap?:number", "string", "Shift source_box along x, y or z to align with target_box: min, max, center, before or after, with optional gap for before/after. Empty on overflow." );
		SBCatalog.Pure( 18, "build.place_on_surface", "box:string surface_point:string surface_normal:string offset?:number", "string", "New center point placing an axis-aligned box flush against surface_point along nonzero surface_normal, plus optional offset. Empty on overflow." );
		SBCatalog.Pure( 18, "build.mirror_point", "point:string pivot:string axis:string", "string", "Reflect a point across the plane through pivot perpendicular to axis (x, y or z). Empty on overflow." );
		SBCatalog.Pure( 18, "build.mirror_angles", "angles:string axis:string", "string", "Reflect pitch, yaw and roll across the world x, y or z mirror plane while preserving a right-handed prop frame." );
		SBCatalog.Pure( 18, "build.pivot_rotate", "point:string pivot:string angles:string", "string", "Rotate a point around pivot by pitch, yaw and roll degrees. Empty on overflow." );
		SBCatalog.Pure( 18, "build.line_array", "start:string step:string count:int", "string", "Generate 1 to 32 points along start + i * step as a semicolon-separated draft. Empty on overflow." );
		SBCatalog.Pure( 18, "build.ring_array", "center:string radius:number count:int start_yaw?:number sweep_deg?:number", "string", "Generate 1 to 32 XY ring or arc points around center at positive radius, starting at start_yaw (default 0) over sweep_deg (default 360). Empty on overflow." );
		SBCatalog.Pure( 18, "build.grid_array", "origin:string step_x:string step_y:string cols:int rows:int", "string", "Generate a 2D array of cols by rows points (each >= 1, total <= 32) along step_x and step_y from origin. Empty on overflow." );
		SBCatalog.Pure( 18, "build.stair_array", "start:string forward:string step_run:number step_rise:number count:int", "string", "Generate 1 to 32 stair step points advancing along nonzero horizontal forward by step_run and rising by step_rise each step. Empty on overflow." );
		SBCatalog.Pure( 18, "build.arch_array", "center:string yaw:number radius:number start_deg:number end_deg:number count:int", "string", "Generate 1 to 32 vertical arch points around center facing yaw degrees (0 deg is +left, 90 deg is +Z up) at positive radius. Empty on overflow." );
		SBCatalog.Pure( 18, "build.rebase_point", "point:string old_origin:string new_origin:string yaw_delta?:number", "string", "Transform a saved blueprint point from old_origin to new_origin with optional yaw_delta degrees around Z. Empty on overflow." );

		SBCatalog.Pure( 18, "propcalc.asset_clean", "path:string", "string", "Normalize a relative asset path or package ident (lowercase, forward slashes, strip _c suffix). Rejects traversal, URLs or invalid characters with empty text." );
		SBCatalog.Pure( 18, "propcalc.asset_name", "path:string", "string", "Filename stem without directory or extension from a valid asset path or package ident. Empty if invalid." );
		SBCatalog.Pure( 18, "propcalc.asset_ext", "path:string", "string", "Normalized lowercase extension without dot (e.g. vmdl, prefab, sent) from a valid asset path. Empty for packages or invalid paths." );
		SBCatalog.Pure( 18, "propcalc.asset_dir", "path:string", "string", "Normalized parent folder of a valid asset path without trailing slash. Empty for root-level files, packages or invalid paths." );
		SBCatalog.Pure( 18, "propcalc.asset_kind", "path:string", "string", "Classify a valid asset string as model, prefab, entity, package or other. Empty if invalid." );
		SBCatalog.Pure( 18, "propcalc.asset_in_folder", "path:string folder:string", "bool", "True if a valid relative asset path resides inside folder at a segment boundary." );
		SBCatalog.Pure( 18, "propcalc.asset_title", "path:string", "string", "Human-readable title from an asset filename or package ident (spaces for _ and -, title-cased, max 128 chars). Empty if invalid." );
		SBCatalog.Pure( 18, "propcalc.is_package", "ident:string", "bool", "True for a canonical lowercase s&box package identifier (org.ident, 1 to 32 chars per segment)." );
		SBCatalog.Pure( 18, "propcalc.stack_count", "span:number prop_size:number gap?:number", "int", "Whole count of props of positive prop_size that fit along non-negative span with non-negative gap (default 0)." );
		SBCatalog.Pure( 18, "propcalc.even_spacing", "span:number count:int item_size:number", "number", "Clear gap between count (>= 2) props of non-negative item_size packed edge-to-edge across span (>= count * item_size)." );
		SBCatalog.Pure( 18, "propcalc.stair_fit", "rise:number max_step_rise:number", "int", "Minimum whole step count for non-negative rise so each step stays within positive max_step_rise." );
		SBCatalog.Pure( 18, "propcalc.ramp_pitch", "run:number rise:number", "number", "Inclination angle in degrees for positive horizontal run and signed vertical rise." );
		SBCatalog.Pure( 18, "propcalc.min_clearance", "box_a:string box_b:string", "number", "Minimum Euclidean gap between two axis-aligned boxes, or 0 if touching or overlapping." );
		SBCatalog.Pure( 18, "propcalc.overlap_depth", "box_a:string box_b:string", "string", "Per-axis overlap penetration extents (ox,oy,oz) between two axis-aligned boxes, or 0,0,0 when separated." );
		SBCatalog.Pure( 18, "propcalc.rotated_bounds", "size:string angles:string center?:string", "string", "Tight world axis-aligned box enclosing a rotated prop of positive local size (sx,sy,sz), angles and optional center (default 0,0,0). Empty on overflow." );
		SBCatalog.Pure( 18, "propcalc.footprint_area", "box:string", "number", "Horizontal XY footprint area (width times depth) of an axis-aligned box." );
		SBCatalog.Pure( 18, "propcalc.aspect_ratio", "box:string", "number", "Ratio of longest to shortest edge of an axis-aligned box (>= 1)." );
		SBCatalog.Pure( 18, "propcalc.fit_scale", "box:string max_extent:number", "number", "Uniform scale factor to resize an axis-aligned box so its longest edge equals positive max_extent." );

		SBCatalog.Pure( 18, "quota.remaining", "used:int limit:int", "int", "Remaining spawn slots (limit minus used, clamped at 0) for non-negative counts." );
		SBCatalog.Pure( 18, "quota.can_spawn", "used:int limit:int adding?:int", "bool", "True if adding (default 1, >= 0) fits within non-negative used + adding <= limit without overflow." );
		SBCatalog.Pure( 18, "quota.over_limit", "used:int limit:int", "int", "Excess prop count above limit (used minus limit, clamped at 0) for non-negative counts." );
		SBCatalog.Pure( 18, "quota.utilization", "used:int limit:int", "number", "Quota usage fraction in [0, 1] for non-negative used and limit. Returns 1 when limit is 0 and used > 0." );
		SBCatalog.Pure( 18, "quota.tier_limit", "base_limit:int multiplier:number bonus?:int max_cap?:int", "int", "Scaled rank or builder prop cap: floor(base_limit * multiplier) + bonus, clamped to [0, max_cap]." );
		SBCatalog.Pure( 18, "quota.fair_share", "server_budget:int active_players:int min_cap?:int max_cap?:int", "int", "Per-player prop limit dividing non-negative server_budget across active_players (>= 1), clamped to [min_cap, max_cap]." );
		SBCatalog.Pure( 18, "quota.server_headroom", "global_used:int global_limit:int reserved?:int", "int", "Server-wide free prop slots after holding back non-negative reserved slots, clamped at 0." );
		SBCatalog.Pure( 18, "quota.size_cost", "box:string unit_volume:number min_cost?:int max_cost?:int", "int", "Weighted quota cost of a box relative to positive unit_volume: ceil(volume / unit_volume), clamped to [min_cost, max_cost] (default 1..32)." );
		SBCatalog.Pure( 18, "quota.stack_budget", "used:int limit:int requested:int cost_per_prop?:int", "int", "Maximum items from a requested batch (>= 0) affordable within remaining limit at positive cost_per_prop (default 1)." );
		SBCatalog.Pure( 18, "quota.cooldown_wait", "last_time:number now:number interval:number", "number", "Seconds remaining before a non-negative interval cooldown expires, clamped to [0, interval]." );
		SBCatalog.Pure( 18, "quota.burst_tokens", "tokens:number last_time:number now:number rate:number capacity:number", "number", "Refill a continuous token bucket from tokens [0, capacity] using non-negative rate per second over max(0, now - last_time)." );
		SBCatalog.Pure( 18, "quota.evict_count", "global_used:int target_used:int batch_limit?:int", "int", "Number of excess props to remove in one cleanup step to reach target_used, capped at optional non-negative batch_limit." );
	}
}
