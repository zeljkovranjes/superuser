/// <summary>Pure, unprivileged spatial values. Vectors and degree triples use the canonical space.point representation.</summary>
public static class SBSpatialKitCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 3, "vec2.flatten", "point:string", "string", "Project a space point to XY. All vec2 point results have Z=0." );
		SBCatalog.Pure( 3, "vec2.polar", "yaw:number length:number", "string", "XY point from degrees left of +X and nonnegative length. Empty outside world limits." );
		SBCatalog.Pure( 3, "vec2.heading", "direction:string", "number", "Yaw in degrees from +X to a nonzero XY direction, ignoring height." );
		SBCatalog.Pure( 3, "vec2.rotate", "vector:string degrees:number", "string", "Rotate XY about the origin, positive left. Empty outside world limits." );
		SBCatalog.Pure( 3, "vec2.distance", "a:string b:string", "number", "Horizontal distance between two space points, ignoring height." );
		SBCatalog.Pure( 3, "vec2.direction", "start:string end:string", "string", "Horizontal unit direction rounded to hundredths, or empty at equal XY." );
		SBCatalog.Pure( 3, "vec2.signed_angle", "from:string to:string", "number", "Signed turn in degrees between nonzero XY directions, positive left." );
		SBCatalog.Pure( 3, "vec2.side", "start:string end:string point:string", "int", "Which side of the oriented XY line: +1 left, -1 right, 0 collinear or collapsed." );
		SBCatalog.Pure( 3, "vec2.segment_hit", "a:string b:string c:string d:string", "string", "Intersection of closed XY segments AB and CD. Empty on miss or parallel lines." );

		SBCatalog.Pure( 3, "vec3.add", "a:string b:string", "string", "Add space point vectors componentwise. Vector results round to hundredths or return empty outside world limits." );
		SBCatalog.Pure( 3, "vec3.sub", "a:string b:string", "string", "Displacement a minus b, or empty if any coordinate exceeds 99999.99 in magnitude." );
		SBCatalog.Pure( 3, "vec3.scale", "vector:string factor:number", "string", "Scale all coordinates by a signed factor. Empty on overflow." );
		SBCatalog.Pure( 3, "vec3.multiply", "a:string b:string", "string", "Independent per-axis scale using a second vector. Empty on overflow." );
		SBCatalog.Pure( 3, "vec3.dot", "a:string b:string", "number", "3D scalar product; positive for aligned nonzero directions." );
		SBCatalog.Pure( 3, "vec3.cross", "a:string b:string", "string", "Right-handed cross product, or empty outside world limits." );
		SBCatalog.Pure( 3, "vec3.length_squared", "vector:string", "number", "Squared magnitude for speed and threshold comparisons." );
		SBCatalog.Pure( 3, "vec3.distance_squared", "a:string b:string", "number", "Squared 3D separation without clipping the displacement to point range." );
		SBCatalog.Pure( 3, "vec3.normalized", "vector:string", "string", "Unit direction rounded to hundredths. Empty for the zero vector." );
		SBCatalog.Pure( 3, "vec3.direction", "start:string end:string", "string", "Unit direction between even widely separated points. Empty if coincident." );
		SBCatalog.Pure( 3, "vec3.with_length", "vector:string length:number", "string", "Set a nonnegative magnitude; empty for a zero input or overflow." );
		SBCatalog.Pure( 3, "vec3.clamp_length", "vector:string maximum:number", "string", "Limit magnitude to a nonnegative cap before rounding. Shorter vectors stay unchanged." );
		SBCatalog.Pure( 3, "vec3.lerp", "start:string end:string t:number", "string", "Linear interpolation; t outside 0..1 extrapolates. Empty outside world limits." );
		SBCatalog.Pure( 3, "vec3.approach", "start:string end:string step:number", "string", "Move up to a nonnegative step toward the target without overshooting, then round." );
		SBCatalog.Pure( 3, "vec3.angle", "a:string b:string", "number", "Unsigned angle between nonzero 3D vectors, 0 to 180 degrees." );
		SBCatalog.Pure( 3, "vec3.project", "vector:string axis:string", "string", "Component parallel to an axis, or empty for a zero axis or overflow." );
		SBCatalog.Pure( 3, "vec3.reject", "vector:string axis:string", "string", "Remove the component along an axis for sliding. Empty for a zero axis or overflow." );
		SBCatalog.Pure( 3, "vec3.reflect", "vector:string normal:string", "string", "Reflect off a plane with the given normal. Empty for a zero normal or overflow." );
		SBCatalog.Pure( 3, "vec3.rotate_axis", "vector:string axis:string degrees:number", "string", "Right-handed rotation around an arbitrary axis. Empty for a zero axis or overflow." );
		SBCatalog.Pure( 3, "vec3.snap", "point:string grid:number", "string", "Snap to the nearest origin-centered grid of spacing at least 0.01. Empty on overflow." );
		SBCatalog.Pure( 3, "vec3.closest_on_line", "point:string a:string b:string", "string", "Nearest point on infinite line AB. Empty for coincident endpoints or overflow." );
		SBCatalog.Pure( 3, "vec3.closest_on_segment", "point:string a:string b:string", "string", "Nearest point on closed segment AB, including collapsed segments." );
		SBCatalog.Pure( 3, "vec3.plane_distance", "point:string origin:string normal:string", "number", "Signed distance to the plane through origin, positive toward its nonzero normal." );
		SBCatalog.Pure( 3, "vec3.project_plane", "point:string origin:string normal:string", "string", "Project onto the plane through origin with a nonzero normal. Empty on overflow." );
		SBCatalog.Pure( 3, "vec3.ray_plane", "start:string direction:string origin:string normal:string", "string", "Forward ray hit on a plane. Empty if parallel, behind, degenerate or outside world limits." );
		SBCatalog.Pure( 3, "vec3.triangle_normal", "a:string b:string c:string", "string", "Unit normal of ordered triangle ABC. Empty for collinear vertices." );
		SBCatalog.Pure( 3, "vec3.barycentric", "point:string a:string b:string c:string", "string", "Projected triangle weights for A,B,C rounded independently. Empty for collinear vertices or overflow." );
		SBCatalog.Pure( 3, "vec3.ray_triangle", "start:string direction:string a:string b:string c:string", "string", "Two-sided forward ray hit on a triangle. Empty on miss, parallel or degenerate input." );
		SBCatalog.Pure( 3, "vec3.trajectory", "origin:string velocity:string acceleration:string seconds:number", "string", "Position after nonnegative time at constant acceleration, without collisions. Empty on overflow." );
		SBCatalog.Pure( 3, "vec3.intercept_time", "origin:string target:string velocity:string speed:number", "number", "Earliest intercept seconds for a constant-velocity target and positive projectile speed. No gravity; -1 if unreachable." );
		SBCatalog.Pure( 3, "vec3.closest_time", "a:string velocity_a:string b:string velocity_b:string", "number", "Seconds until closest approach at constant velocities. Zero when separating or equally fast in the same direction." );

		SBCatalog.Pure( 3, "angles.wrap", "degrees:number", "number", "Wrap degrees into [-180,180)." );
		SBCatalog.Pure( 3, "angles.delta", "from:number to:number", "number", "Shortest signed turn in degrees; a half-turn is -180." );
		SBCatalog.Pure( 3, "angles.lerp", "from:number to:number t:number", "number", "Wrapped degrees along the shortest arc with t clamped to 0..1." );
		SBCatalog.Pure( 3, "angles.approach", "from:number to:number step:number", "number", "Turn by at most a nonnegative step in degrees along the shortest arc. Returns wrapped degrees." );
		SBCatalog.Pure( 3, "angles.look_at", "eye:string target:string", "string", "Pitch,yaw,roll degree point facing target. Pitch down and yaw left positive, roll zero. Empty if coincident." );
		SBCatalog.Pure( 3, "angles.forward", "angles:string", "string", "Forward axis of a pitch,yaw,roll degree point. At zero this is +X." );
		SBCatalog.Pure( 3, "angles.left", "angles:string", "string", "Left axis including roll. At zero this is +Y." );
		SBCatalog.Pure( 3, "angles.up", "angles:string", "string", "Up axis including pitch and roll. At zero this is +Z." );
		SBCatalog.Pure( 3, "angles.in_cone", "angles:string eye:string target:string half_angle:number", "bool", "Target inside a closed view cone of half-angle 0..180 degrees. False at eye; no visibility trace." );
		SBCatalog.Pure( 3, "angles.compose", "parent:string local:string", "string", "Combine parent and local rotations into world pitch,yaw,roll degrees; roll zero at vertical poles." );
		SBCatalog.Pure( 3, "angles.relative", "parent:string world:string", "string", "World rotation expressed in the parent frame, in degrees; roll zero at vertical poles." );
		SBCatalog.Pure( 3, "transform.rotate", "angles:string vector:string", "string", "Local direction to world using pitch,yaw,roll degrees, no translation. Empty on overflow." );
		SBCatalog.Pure( 3, "transform.unrotate", "angles:string vector:string", "string", "World direction to local axes, no translation. Empty on overflow." );
		SBCatalog.Pure( 3, "transform.to_world", "angles:string origin:string point:string", "string", "Rotate a local point then add the frame origin. Empty outside world limits." );
		SBCatalog.Pure( 3, "transform.to_local", "angles:string origin:string point:string", "string", "World point relative to an oriented frame, or empty outside point limits." );

		SBCatalog.Pure( 3, "bounds.from_center", "center:string half_size:string", "string", "Axis-aligned box from center and positive half-sizes. Empty for invalid extents." );
		SBCatalog.Pure( 3, "bounds.center", "value:string", "string", "Midpoint of draft or shape extents, not a mass centroid." );
		SBCatalog.Pure( 3, "bounds.size", "value:string", "string", "Full XYZ spans of a shape or draft; empty if a span exceeds point range." );
		SBCatalog.Pure( 3, "bounds.enclosing", "value:string", "string", "Smallest axis-aligned box around a draft or shape. Empty if flat or outside point limits." );
		SBCatalog.Pure( 3, "bounds.corners", "box:string", "string", "Eight box vertices as a draft: floor then ceiling, each counterclockwise from minimum XY." );
		SBCatalog.Pure( 3, "bounds.bounding_sphere", "box:string", "string", "Enclose a box around its rounded center, rounding the radius outward. Empty if too large." );
		SBCatalog.Pure( 3, "bounds.expand", "shape:string margin:number", "string", "Move box faces or sphere radius outward; negative shrinks. Empty on collapse or overflow." );
		SBCatalog.Pure( 3, "bounds.translate", "shape:string offset:string", "string", "Translate a box, sphere or prism including draft heights. Empty outside point limits." );
		SBCatalog.Pure( 3, "bounds.union", "a:string b:string", "string", "Enclosing box of two drafts or volumes. Empty if flat or outside point limits." );
		SBCatalog.Pure( 3, "bounds.intersection", "a:string b:string", "string", "Shared box of two axis-aligned boxes. Empty if shared volume is zero." );
		SBCatalog.Pure( 3, "bounds.overlaps", "a:string b:string", "bool", "Test two boxes or spheres in any combination, including touching." );
		SBCatalog.Pure( 3, "bounds.signed_distance", "shape:string point:string", "number", "Distance to box or sphere surface. Negative inside and zero on the boundary." );
		SBCatalog.Pure( 3, "bounds.closest", "shape:string point:string", "string", "Closest point in a solid box or sphere, unchanged for interior points." );
		SBCatalog.Pure( 3, "bounds.segment_hit", "shape:string start:string end:string", "string", "First closed segment hit on a box or sphere. Start if already inside; empty on miss." );
		SBCatalog.Pure( 3, "bounds.volume", "shape:string", "number", "Box, sphere or prism volume in cubic units. Rejects results beyond the numeric limit." );
		SBCatalog.Pure( 3, "bounds.surface_area", "shape:string", "number", "Surface area of a box, sphere or prism including all caps." );

		SBCatalog.Pure( 3, "path3.length", "points:string", "number", "3D arc length of an open space draft of 1..32 points. Coincident steps add zero." );
		SBCatalog.Pure( 3, "path3.ascent", "points:string", "number", "Cumulative uphill travel along a draft, ignoring descents." );
		SBCatalog.Pure( 3, "path3.sample", "points:string fraction:number", "string", "Point at an arc-length fraction clamped to 0..1 along the open path." );
		SBCatalog.Pure( 3, "path3.point_at", "points:string distance:number", "string", "Point at a travel distance in world units, clamped to the path ends." );
		SBCatalog.Pure( 3, "path3.tangent", "points:string fraction:number", "string", "Unit direction at clamped arc fraction. Incoming edge at corners; empty for zero length." );
		SBCatalog.Pure( 3, "path3.resample", "points:string count:int", "string", "Sample 2..32 evenly spaced distances including endpoints. A stationary path repeats its point." );
		SBCatalog.Pure( 3, "path3.nearest_index", "points:string point:string", "int", "Zero-based index of the nearest waypoint; first wins ties." );
		SBCatalog.Pure( 3, "path3.closest", "points:string point:string", "string", "Closest point on the open polyline, not just its vertices. First wins ties." );
		SBCatalog.Pure( 3, "path3.distance", "points:string point:string", "number", "Minimum 3D distance to any point along the open path." );
		SBCatalog.Pure( 3, "path3.progress", "points:string point:string", "number", "Arc fraction at the nearest path position. Earliest on ties, zero for a stationary path." );
		SBCatalog.Pure( 3, "path3.look_ahead", "points:string point:string distance:number", "string", "From nearest path position advance by signed world units, clamping at endpoints." );
		SBCatalog.Pure( 3, "path3.reverse", "points:string", "string", "Reverse a nonempty waypoint draft, retaining repeated points." );
		SBCatalog.Pure( 3, "path3.bezier", "points:string t:number", "string", "Evaluate a Bezier curve with 1..32 control points and t clamped to 0..1." );
		SBCatalog.Pure( 3, "path3.catmull_rom", "points:string t:number", "string", "Uniform spline through the waypoints with repeated endpoints. Clamped parameter, empty on overshoot outside world limits." );
		SBCatalog.Pure( 3, "path3.area", "points:string", "number", "Unsigned enclosed XY area. Polygon calls require a simple space.prism outline, without repeating the first corner." );
		SBCatalog.Pure( 3, "path3.perimeter", "points:string", "number", "Simple XY polygon perimeter including the closing edge. Ignores heights." );
		SBCatalog.Pure( 3, "path3.winding", "points:string", "int", "Simple XY polygon winding: +1 counterclockwise, -1 clockwise viewed from above." );
		SBCatalog.Pure( 3, "path3.convex", "points:string", "bool", "Whether a simple XY polygon is convex. Straight continuation along an edge is allowed." );
		SBCatalog.Pure( 3, "path3.centroid", "points:string", "string", "Area centroid of a simple XY polygon at Z=0. May lie outside concave footprints." );
	}
}
