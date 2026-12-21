/// <summary>Pure HUD pixel layout, scaling, anchors, clipping, columns and cursor hit testing. No color, text, world geometry or animation.</summary>
public static class SBHudMathCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 11, "hudmath.screen_scale", "size:number screen_w:number base_w?:number", "number", "Scale a HUD pixel size proportionally to screen width against a positive base width (default 640)." );
		SBCatalog.Pure( 11, "hudmath.scale", "size:number screen_w:number screen_h:number base_w:number base_h:number mode?:string", "number", "Scale a pixel size from reference dimensions to screen dimensions using fit (default), cover, width or height." );
		SBCatalog.Pure( 11, "hudmath.snap_pixel", "value:number scale?:number", "number", "Snap a pixel coordinate or thickness to physical pixels at positive UI scale (default 1), rounding ties away from zero." );
		SBCatalog.Pure( 11, "hudmath.aspect_size", "known:number aspect_w:number aspect_h:number target?:string", "number", "Compute width from height (target width, default) or height from width (target height) for a positive aspect ratio." );
		SBCatalog.Pure( 11, "hudmath.safe_zone", "screen_w:number screen_h:number overscan:number", "string", "Build a centered safe-zone rect inside (0,0,screen_w,screen_h) inset by an overscan fraction in [0, 0.45]." );
		SBCatalog.Pure( 11, "hudmath.clamp_axis", "pos:number size:number view_start:number view_size:number", "number", "Clamp a nonnegative 1D span inside [view_start, view_start + view_size], pinning to view_start if oversized." );
		SBCatalog.Pure( 11, "hudmath.flip_axis", "anchor_pos:number item_size:number gap:number view_start:number view_size:number prefer_after?:bool", "number", "Place a tooltip or menu span beside anchor_pos with nonnegative gap, flipping sides on overflow and clamping to view." );
		SBCatalog.Pure( 11, "hudmath.scroll_clamp", "scroll:number viewport:number content:number", "number", "Clamp scroll offset into [0, max(0, content - viewport)] for nonnegative viewport and content sizes." );
		SBCatalog.Pure( 11, "hudmath.scroll_thumb_size", "viewport:number content:number track:number min_thumb?:number", "number", "Compute scrollbar thumb length along nonnegative track, clamped to [min_thumb, track] (default min_thumb 12)." );
		SBCatalog.Pure( 11, "hudmath.scroll_thumb_pos", "scroll:number viewport:number content:number track:number thumb_size:number", "number", "Compute scrollbar thumb offset along track for the current scroll position, or 0 when content fits." );
		SBCatalog.Pure( 11, "hudmath.scroll_into_view", "scroll:number viewport:number item_pos:number item_size:number padding?:number", "number", "Adjust scroll offset minimally so [item_pos, item_pos + item_size] plus nonnegative padding is visible in viewport." );

		SBCatalog.Pure( 11, "rect.valid", "r:string", "bool", "True for a valid x,y,w,h pixel rect string with finite VM numbers and nonnegative width and height." );
		SBCatalog.Pure( 11, "rect.make", "x:number y:number w:number h:number", "string", "Build a canonical x,y,w,h pixel rect string. Width and height must be nonnegative." );
		SBCatalog.Pure( 11, "rect.field", "r:string name:string", "number", "Read x, y, w, h, left, top, right, bottom, cx, cy, area, perimeter or aspect (requires h > 0) from a rect." );
		SBCatalog.Pure( 11, "rect.translate", "r:string dx:number dy:number", "string", "Shift a rect by (dx, dy) pixels without changing its width or height." );
		SBCatalog.Pure( 11, "rect.inset", "r:string left:number top?:number right?:number bottom?:number", "string", "Adjust edges inward (positive) or outward (negative) using 1, 2, 3 or 4 margins, clamping width and height to >= 0." );
		SBCatalog.Pure( 11, "rect.resize_anchor", "r:string width:number height:number anchor?:string", "string", "Resize a rect to nonnegative width and height while holding a 9-point anchor fixed (default top_left)." );
		SBCatalog.Pure( 11, "rect.anchor", "container:string width:number height:number anchor:string margin_x?:number margin_y?:number", "string", "Place a nonnegative (width, height) rect inside container at a 9-point anchor with inward edge margins." );
		SBCatalog.Pure( 11, "rect.align_outside", "target:string width:number height:number side:string gap?:number align?:number", "string", "Place a rect outside target on top, bottom, left or right with gap and cross-axis alignment in [0, 1] (default 0.5)." );
		SBCatalog.Pure( 11, "rect.fit", "content_w:number content_h:number container:string mode?:string anchor?:string", "string", "Fit positive content dimensions inside container using contain (default), cover, stretch or scale_down at an anchor." );
		SBCatalog.Pure( 11, "rect.subrect", "r:string nx:number ny:number nw:number nh:number", "string", "Extract a child rect at normalized fractions (nx, ny, nw, nh) of r, with nonnegative nw and nh." );
		SBCatalog.Pure( 11, "rect.clip", "r:string bounds:string", "string", "Scissor-clip r to its intersection with bounds, returning 0,0,0,0 when disjoint or touching only on an edge." );
		SBCatalog.Pure( 11, "rect.clamp", "r:string bounds:string", "string", "Move r without resizing so it stays inside bounds, pinning to bounds origin when wider or taller." );
		SBCatalog.Pure( 11, "rect.union", "a:string b:string", "string", "Return the smallest bounding rect enclosing both a and b." );
		SBCatalog.Pure( 11, "rect.intersects", "a:string b:string", "bool", "True when two rects share positive overlap area; touching edges alone return false." );
		SBCatalog.Pure( 11, "rect.inside", "inner:string outer:string", "bool", "True when inner lies completely inside outer, inclusive of shared edges." );
		SBCatalog.Pure( 11, "rect.contains", "r:string px:number py:number", "bool", "Cursor hit test using half-open [x, x + w) and [y, y + h). Always false for zero-area rects." );
		SBCatalog.Pure( 11, "rect.distance", "r:string px:number py:number", "number", "Euclidean pixel distance from cursor (px, py) to the nearest point of r (0 inside or on boundary)." );
		SBCatalog.Pure( 11, "rect.edge_hit", "r:string px:number py:number border:number", "string", "Hit-test cursor against positive resize border inside r: returns corner/edge name, inside, or empty text." );
		SBCatalog.Pure( 11, "rect.local_fraction", "r:string px:number py:number axis:string clamp?:bool", "number", "Convert cursor position along x or y into a [0, 1] fraction across positive rect size, or unclamped if clamp is false." );
		SBCatalog.Pure( 11, "rect.split", "r:string side:string size:number gap?:number", "string", "Slice nonnegative size from left, right, top or bottom with nonnegative gap, returning a 2-item text.pack of [taken, remaining]." );
		SBCatalog.Pure( 11, "rect.distribute", "r:string count:int axis:string gap?:number", "string", "Split r into 1–32 equal rects along x or y with nonnegative gap, returning a text.pack row." );
		SBCatalog.Pure( 11, "rect.columns", "r:string tracks:string gap?:number", "string", "Split r horizontally into 1–32 columns from comma-separated px, % or fr tracks with nonnegative gap, returning a text.pack row." );
		SBCatalog.Pure( 11, "rect.rows", "r:string tracks:string gap?:number", "string", "Split r vertically into 1–32 rows from comma-separated px, % or fr tracks with nonnegative gap, returning a text.pack row." );
		SBCatalog.Pure( 11, "rect.hit_index", "rects:string px:number py:number", "int", "Return the zero-based index of the first rect in a text.pack row (up to 32) containing (px, py), or -1 if none." );

		SBCatalog.Pure( 11, "grid.columns_fit", "width:number cell_w:number gap_x?:number min_cols?:int max_cols?:int", "int", "Count columns of positive cell_w with nonnegative gap_x fitting inside nonnegative width, clamped to [min_cols, max_cols]." );
		SBCatalog.Pure( 11, "grid.rows_for", "count:int cols:int", "int", "Compute rows needed for nonnegative count items across positive cols columns." );
		SBCatalog.Pure( 11, "grid.col", "index:int cols:int", "int", "Zero-based column index (index mod cols) for nonnegative index and positive cols." );
		SBCatalog.Pure( 11, "grid.row", "index:int cols:int", "int", "Zero-based row index (floor(index / cols)) for nonnegative index and positive cols." );
		SBCatalog.Pure( 11, "grid.index", "col:int row:int cols:int rows:int", "int", "Convert (col, row) to a zero-based row-major index in a positive cols by rows grid, or -1 if out of bounds." );
		SBCatalog.Pure( 11, "grid.content_rect", "x:number y:number cols:int rows:int cell_w:number cell_h:number gap_x?:number gap_y?:number", "string", "Compute the bounding pixel rect of a fixed-cell cols by rows grid." );
		SBCatalog.Pure( 11, "grid.cell", "r:string cols:int rows:int index:int gap_x?:number gap_y?:number", "string", "Compute the stretched cell rect for zero-based index inside r divided into cols by rows with nonnegative gaps." );
		SBCatalog.Pure( 11, "grid.span", "r:string cols:int rows:int col:int row:int col_span:int row_span:int gap_x?:number gap_y?:number", "string", "Compute a cell or multi-cell spanning rect inside r from (col, row) across col_span by row_span cells." );
		SBCatalog.Pure( 11, "grid.cells", "r:string cols:int rows:int count?:int gap_x?:number gap_y?:number", "string", "Pack up to 32 stretched cell rects in row-major order inside r for text.part iteration." );
		SBCatalog.Pure( 11, "grid.flow_cell", "r:string cell_w:number cell_h:number index:int gap_x?:number gap_y?:number", "string", "Compute a fixed-size auto-wrapping tile cell rect at zero-based index inside r (at least one column)." );
		SBCatalog.Pure( 11, "grid.hit_index", "r:string cols:int rows:int px:number py:number gap_x?:number gap_y?:number", "int", "Cursor hit test on a stretched cols by rows grid inside r, returning zero-based cell index or -1 if outside or in a gap." );
		SBCatalog.Pure( 11, "grid.flow_hit", "r:string cell_w:number cell_h:number count:int px:number py:number gap_x?:number gap_y?:number", "int", "Cursor hit test on a wrapping fixed-cell grid of count items inside r, returning zero-based index or -1 on miss or gap." );
		SBCatalog.Pure( 11, "grid.step", "index:int cols:int count:int direction:string wrap?:bool", "int", "Move zero-based selection index across count items in cols columns by left, right, up or down, optionally wrapping." );
		SBCatalog.Pure( 11, "grid.visible_first", "scroll_y:number cell_h:number gap_y:number cols:int", "int", "First zero-based item index visible at nonnegative scroll_y in a wrapping grid." );
		SBCatalog.Pure( 11, "grid.visible_last", "scroll_y:number viewport_h:number cell_h:number gap_y:number cols:int total:int", "int", "Last zero-based item index visible in [scroll_y, scroll_y + viewport_h) up to total - 1, or -1 if none." );
	}
}
