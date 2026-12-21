/// <summary>Pure map grid, spatial zoning and radar/compass calculations. No HUD rects, trajectories or host access.</summary>
public static class SBMapKitCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 17, "mapgrid.square_bounds", "bounds:string", "string", "Expand a box, sphere, prism or draft into a square XY box around its XY center. Flat Z uses floor+1; empty if point-sized or outside limits." );
		SBCatalog.Pure( 17, "mapgrid.pad_bounds", "bounds:string ratio:number", "string", "Expand or shrink a box's XY spans by ratio (above -0.5) on each side, preserving Z. Empty if outside world limits." );
		SBCatalog.Pure( 17, "mapgrid.world_to_uv", "bounds:string point:string clamp?:bool", "string", "Map world XY across a box to packed [u, v] in 0..1 (+X east, +Y north). Unclamped unless clamp is true." );
		SBCatalog.Pure( 17, "mapgrid.uv_to_world", "bounds:string u:number v:number z?:number", "string", "Convert normalized map [u, v] back to a world point inside a box at optional Z (default box center Z). Empty outside limits." );
		SBCatalog.Pure( 17, "mapgrid.minimap_uv", "center:string target:string radius:number yaw?:number clamp?:bool", "string", "Project target XY onto a local minimap centered on center with positive half-span radius and up yaw (default 90, +Y north). Returns packed [u, v] centered at 0.5,0.5." );
		SBCatalog.Pure( 17, "mapgrid.zoom_span", "base_span:number zoom:number min_span?:number max_span?:number", "number", "Compute visible world span (base_span / zoom) for positive inputs, optionally clamped between positive min_span and max_span." );
		SBCatalog.Pure( 17, "mapgrid.scale_per_pixel", "bounds:string pixels:number", "number", "World units per pixel (max XY span / pixels) for projecting a box onto positive pixel resolution." );
		SBCatalog.Pure( 17, "mapgrid.grid_span", "bounds:string cell_size:number", "string", "Compute packed [cols, rows] covering a box's XY spans at positive world cell_size (1..10000 per axis)." );
		SBCatalog.Pure( 17, "mapgrid.cell_size", "bounds:string cols:int rows:int", "string", "Compute packed [width, height] per cell in world units for a cols x rows grid (1..10000 each) over a box." );
		SBCatalog.Pure( 17, "mapgrid.cell_at", "bounds:string point:string cols:int rows:int clamp?:bool", "string", "Zero-based packed [col, row] for point XY in a cols x rows grid over a box (+X east, +Y north). Empty outside unless clamp is true." );
		SBCatalog.Pure( 17, "mapgrid.cell_index", "bounds:string point:string cols:int rows:int", "int", "Zero-based row-major cell index (row * cols + col) inside a box's XY grid, or -1 if outside." );
		SBCatalog.Pure( 17, "mapgrid.cell_bounds", "bounds:string col:int row:int cols:int rows:int", "string", "Axis-aligned box for zero-based cell (col, row) inside a cols x rows grid, keeping Z bounds. Empty if collapsed below 0.01 units." );
		SBCatalog.Pure( 17, "mapgrid.cell_center", "bounds:string col:int row:int cols:int rows:int", "string", "World center point of zero-based cell (col, row) in a cols x rows grid at midpoint Z." );
		SBCatalog.Pure( 17, "mapgrid.cell_label", "col:int row:int cols:int rows:int top_down?:bool", "string", "Format a tactical grid label like A1 or AA12 from zero-based (col, row). Columns A..Z, AA..; top_down (default true) numbers northmost row as 1." );
		SBCatalog.Pure( 17, "mapgrid.world_label", "bounds:string point:string cols:int rows:int top_down?:bool", "string", "Convert a world point directly to its tactical grid label (e.g. C4) inside a box, or empty if outside XY." );
		SBCatalog.Pure( 17, "mapgrid.parse_label", "label:string cols:int rows:int top_down?:bool", "string", "Parse a tactical label like C4 (case-insensitive) into zero-based packed [col, row], or empty if invalid or out of bounds." );
		SBCatalog.Pure( 17, "mapgrid.subgrid_label", "bounds:string point:string cols:int rows:int top_down?:bool", "string", "Format a 3x3 keypad subgrid callout like C4-7 (1=SW..9=NE) inside a box, or empty if outside XY." );
		SBCatalog.Pure( 17, "mapgrid.cell_neighbors", "col:int row:int cols:int rows:int diagonals?:bool", "string", "Pack zero-based row-major indices of valid neighbor cells in a cols x rows grid (4-way, or 8-way with diagonals true)." );

		SBCatalog.Pure( 17, "zonecalc.ring_contains", "center:string inner_r:number outer_r:number point:string use_3d?:bool", "bool", "True when point lies in [inner_r, outer_r] around center (XY cylinder by default, or 3D shell if use_3d is true)." );
		SBCatalog.Pure( 17, "zonecalc.ring_distance", "center:string inner_r:number outer_r:number point:string use_3d?:bool", "number", "Signed distance to an annular band [inner_r, outer_r]: negative inside, zero on rims, positive outside (XY unless use_3d)." );
		SBCatalog.Pure( 17, "zonecalc.shrink_zone", "current:string target:string fraction:number", "string", "Interpolate a shrinking box or sphere toward a target of the same kind with fraction clamped to 0..1. Empty on collapse." );
		SBCatalog.Pure( 17, "zonecalc.shrink_radius", "radius:number factor:number min_radius?:number", "number", "Scale nonnegative radius by factor in (0, 1], clamped at optional min_radius (0..radius)." );
		SBCatalog.Pure( 17, "zonecalc.next_center", "outer:string new_radius:number seed:int step:int", "string", "Deterministically pick a world center inside a box or sphere where a zone of nonnegative new_radius fits. Empty if too large." );
		SBCatalog.Pure( 17, "zonecalc.edge_margin", "shape:string point:string", "number", "Signed XY margin from point to the nearest vertical wall of a box, sphere or prism: positive inside, negative outside." );
		SBCatalog.Pure( 17, "zonecalc.height_ok", "shape:string point:string", "bool", "True when point Z lies within [floor, ceiling] of a box, sphere or prism." );
		SBCatalog.Pure( 17, "zonecalc.clamp_inside", "shape:string point:string margin?:number", "string", "Clamp point inside a box or sphere inset by nonnegative margin (collapses to center if margin exceeds half-span)." );
		SBCatalog.Pure( 17, "zonecalc.contains_box", "outer:string inner:string", "bool", "True when outer (box or sphere) completely encloses inner (box or sphere), including shared boundaries." );
		SBCatalog.Pure( 17, "zonecalc.overlap_fraction", "a:string b:string xy_only?:bool", "number", "Fraction (0..1) of box a overlapped by box b by 3D volume, or by XY footprint when xy_only is true." );
		SBCatalog.Pure( 17, "zonecalc.split_box", "box:string axis:string ratio:number index:int", "string", "Split a box along x, y or z at ratio in (0, 1), returning lower (index 0) or upper (index 1) half. Empty if collapsed." );
		SBCatalog.Pure( 17, "zonecalc.tile_box", "box:string cols:int rows:int", "string", "Subdivide a box into a cols x rows XY grid (1..32 cells total) of packed box strings in row-major order." );
		SBCatalog.Pure( 17, "zonecalc.footprint_box", "points:string floor:number ceiling:number padding?:number", "string", "Enclose a 1..32-point draft (including single or flat points) between floor < ceiling with optional nonnegative XY padding. Empty on overflow." );
		SBCatalog.Pure( 17, "zonecalc.area_xy", "shape:string", "number", "Horizontal XY footprint area of a box, sphere disc or prism in square world units." );
		SBCatalog.Pure( 17, "zonecalc.point_in_any", "zones:string point:string", "int", "Zero-based index of the first packed box, sphere or prism containing point (0..32 zones), or -1 if none." );
		SBCatalog.Pure( 17, "zonecalc.nearest_zone", "zones:string point:string", "int", "Zero-based index of the closest packed box or sphere (1..32 zones) to point; interior is zero distance, first wins ties." );

		SBCatalog.Pure( 17, "radar.bearing", "origin:string target:string north_yaw?:number", "number", "Compass bearing in [0, 360) clockwise from North (north_yaw default 90, +Y) from origin to target XY. Returns -1 if XY coincident." );
		SBCatalog.Pure( 17, "radar.yaw_to_bearing", "yaw:number north_yaw?:number", "number", "Convert Source yaw (degrees CCW from +X) to compass bearing in [0, 360) clockwise from North (default 90)." );
		SBCatalog.Pure( 17, "radar.bearing_to_yaw", "bearing:number north_yaw?:number", "number", "Convert compass bearing (clockwise from North, default yaw 90) to wrapped Source yaw in [-180, 180)." );
		SBCatalog.Pure( 17, "radar.cardinal", "bearing:number points?:int", "string", "Convert compass bearing in degrees to a 4, 8 (default) or 16-point compass direction label (e.g. N, NE, NNE)." );
		SBCatalog.Pure( 17, "radar.relative_bearing", "origin:string yaw:number target:string", "number", "Signed angle in [-180, 180) clockwise from observer facing yaw to target XY (+ right, - left). Zero if coincident." );
		SBCatalog.Pure( 17, "radar.clock_sector", "origin:string yaw:number target:string", "int", "O'clock direction (1..12) of target relative to observer facing yaw (12 ahead, 3 right), or 0 if XY coincident." );
		SBCatalog.Pure( 17, "radar.blip_xy", "origin:string yaw:number target:string range:number clamp?:bool", "string", "Project target XY to packed radar [right, forward] normalized by positive range, clamping radially to the unit disc by default." );
		SBCatalog.Pure( 17, "radar.blip_polar", "origin:string yaw:number target:string range:number clamp?:bool", "string", "Project target XY to packed [rel_angle_deg, norm_dist] normalized by positive range, clamping distance to 0..1 by default." );
		SBCatalog.Pure( 17, "radar.range_ring", "distance:number max_range:number rings:int", "int", "Zero-based concentric radar ring (0..rings-1) for nonnegative distance within positive max_range (1..64 rings), or -1 if beyond." );
		SBCatalog.Pure( 17, "radar.in_sweep", "origin:string target:string sweep_bearing:number beam_width:number range:number north_yaw?:number", "bool", "True when target XY is within positive range and inside the radar beam (0..360 width) centered on sweep_bearing." );
		SBCatalog.Pure( 17, "radar.sweep_angle", "elapsed:number rpm:number start_bearing?:number", "number", "Compass bearing in [0, 360) of a radar sweep rotating clockwise at signed rpm after elapsed seconds." );
		SBCatalog.Pure( 17, "radar.signal_strength", "distance:number max_range:number exponent?:number", "number", "Normalized radar return in [0, 1] using (1 - clamp(distance / max_range, 0, 1)) ^ exponent (default 2, positive max_range and exponent)." );
		SBCatalog.Pure( 17, "radar.elevation_band", "origin:string target:string threshold:number", "int", "Relative height indicator: +1 above by more than nonnegative threshold, -1 below, 0 if level." );
		SBCatalog.Pure( 17, "radar.doppler_closing", "origin:string velocity_a:string target:string velocity_b:string", "number", "Horizontal XY closing speed along the line of sight (positive approaching, negative separating, 0 if XY coincident)." );
		SBCatalog.Pure( 17, "radar.sector_index", "bearing:number sectors:int", "int", "Quantize compass bearing into zero-based sector 0..sectors-1 (2..360), with sector 0 centered on 0 degrees North." );
		SBCatalog.Pure( 17, "radar.compass_offset", "bearing:number center_bearing:number half_fov:number", "number", "Signed normalized offset of bearing on a linear compass centered at center_bearing with half_fov in (0, 180]. Values in -1..1 are in view." );
	}
}
