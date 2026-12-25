/// <summary>Local, immediate-mode drawing. No scene queries, host events, commands, storage or player handles.</summary>
public static class SBPreviewCatalog
{
	public static bool Allows( string name )
	{
		if ( name.StartsWith( "math." ) || name.StartsWith( "text." ) || SBArchiveCatalog.Preview( name ) ) return true;
		if ( name.StartsWith( "preview." ) )
		{
			var spec = SBCatalog.Find( name );
			return spec is not null && (spec.Context == "preview" || spec.Context == "preview.stream" || spec.Context == "preview.frame");
		}
		switch ( name )
		{
			case "space.point": case "space.isPoint": case "space.x": case "space.y": case "space.z": case "space.distance":
			case "space.append": case "space.remove": case "space.at": case "space.count": case "space.kind": case "space.points":
			case "space.floor": case "space.ceiling": case "space.radius": case "space.box": case "space.turn": case "space.sphere": case "space.prism":
			case "space.valid": case "space.contains": return true;
		}
		return false;
	}

	public static void Load()
	{
		SBCatalog.Event( "preview.frame", "delta:number action:string value:number", "Redraw a private client surface. Real seconds since last frame, open on first frame, then a button, switch or scrub key and value, or empty action. Only pure calls, archive reads and preview operations." );
		SBCatalog.Event( "preview.stream", "key:string", "After preview.frame, draw each local stream (up to 128). Shares only preview state, not VM locals." );
		SBCatalog.Event( "preview.point", "key:string index:int", "Draw an item requested by preview.each after the stream handler returns. Newest first, up to 32 per stream and 128 total per frame." );
		SBCatalog.Add( "preview.order", "prefix:string", "void", "preview.frame", "Draw streams beginning with this prefix first this frame. Retains the archive order within each group." );
		SBCatalog.Add( "preview.each", "key:string start:number end:number", "void", "preview.stream", "Request preview.point for this stream within inclusive timestamps. Last request wins. Never dispatches recursively." );
		SBCatalog.Add( "preview.get", "key:string", "string", "preview", "Read a private value or empty text. State is discarded on close." );
		SBCatalog.Add( "preview.set", "key:string value:scalar", "void", "preview", "Set a private text value. Up to 256 keys (1–96 characters), 32768 characters total." );
		SBCatalog.Add( "preview.close", "", "void", "preview", "Close this surface and release its snapshot and scene." );
		SBCatalog.Add( "preview.key", "key:string", "bool", "preview", "True while the focused canvas holds w, a, s, d, q, e, space or shift. No global keyboard access." );
		SBCatalog.Add( "preview.pressed", "key:string", "bool", "preview", "True on the frame the focused surface receives h, space, left, right, 1, 2 or 3. Escape always closes the surface." );
		SBCatalog.Add( "preview.clock", "seconds:number", "string", "preview", "Format elapsed seconds as mm:ss.s, rounded to tenths. Negative values show zero." );
		SBCatalog.Add( "preview.dragX", "", "number", "preview", "Horizontal left drag in canvas pixels this frame." );
		SBCatalog.Add( "preview.dragY", "", "number", "preview", "Vertical left drag in canvas pixels this frame." );
		SBCatalog.Add( "preview.clear", "from:string to:string", "string", "preview", "The point closest to the second one that a camera can reach from the first without passing a wall of the live map. The second point itself on any other map." );
		SBCatalog.Add( "preview.wheel", "", "number", "preview", "Wheel delta over this canvas this frame." );
		SBCatalog.Add( "preview.alpha", "color:string amount:number", "string", "preview", "Replace the alpha of #rrggbb or #rrggbbaa with a fraction from 0 to 1." );
		SBCatalog.Add( "preview.card", "key:string title:string avatar:string dot:string tag:string tone:string detail:string collapsed:bool", "void", "preview", "Show a compact identity card. Avatar is the current archive target or empty. Optional content uses empty text. Dot is hex; tag tone is success, warning, danger, info or muted. The disclosure sends key and the new collapsed state (1 or 0)." );
		SBCatalog.Add( "preview.group", "zone:string", "void", "preview", "Place following controls in the left, center (default) or right dock group. Omit controls to hide the dock." );
		SBCatalog.Add( "preview.icon", "key:string icon:string hint:string active?:bool tone?:string", "void", "preview", "Show a named icon with a tooltip. Supports UI icons plus play, pause, skip-previous and skip-next. Include active for a toggle (changed value 1 or 0). Optional primary or danger tone." );
		SBCatalog.Add( "preview.segments", "key:string index:int labels:string hints?:string", "void", "preview", "Choose between up to eight comma-separated labels with optional matching tooltips. Both index and changed value are zero-based." );
		SBCatalog.Add( "preview.readout", "text:string secondary?:string", "void", "preview", "Show a monospace dock value and optional secondary text." );
		SBCatalog.Add( "preview.exit", "hint:string", "void", "preview", "Place the native close button in the dock with this tooltip. Escape remains available even when no controls are shown." );
		SBCatalog.Add( "preview.button", "key:string label:string", "void", "preview", "Show an action button. Up to 24 controls per frame." );
		SBCatalog.Add( "preview.switch", "key:string label:string enabled:bool", "void", "preview", "Show a switch. Changed value is 1 or 0." );
		SBCatalog.Add( "preview.scrub", "key:string current:number min:number max:number", "void", "preview", "Show a scrubber between two ordered limits. Changed value is in original units." );
		SBCatalog.Add( "preview.mark", "time:number color:string label:string", "void", "preview", "Place a marker on the scrubber with a literal tooltip. Color is hex, danger, warning, info, cyan, success or muted. Up to 128 visible markers." );
		SBCatalog.Add( "preview.marks", "key:string", "void", "preview", "Bind an archive stream of packed label and color pairs to the scrubber. Reads up to 128 rows in timestamp order across bindings. Tooltips include the time from archive start." );
		SBCatalog.Add( "preview.scenery", "mapKey?:string", "void", "preview", "Show the drawn parts of a map in the private scene. An empty key means the current map; a game.mapKey means the map with that fingerprint, opened from its file if it is on this computer. See archive.map." );
		SBCatalog.Add( "preview.label", "text:string color?:string", "void", "preview", "Show a plain text label on the private HUD." );
		SBCatalog.Add( "preview.camera", "point:string pitch:number yaw:number fov:number", "void", "preview", "Place the isolated camera. Angles in degrees; field of view 10 to 150. Points and angles use space.point; scale takes three comma-separated decimal numbers up to ±1024." );
		SBCatalog.Add( "preview.avatar", "key:string model:string point:string angles:string scale:string clothes?:string graph?:string", "void", "preview", "Show a local rig with exact scale. Clothes are up to 20 semicolon-separated local meshes, or an outfit from observe.read. Graph is a local animation graph; without one the players' current graph is used. Missing rig uses Citizen or Human. No package fetch." );
		SBCatalog.Add( "preview.animate", "key:string state:string next?:string mix?:number", "void", "preview", "Apply an animation state from observe.read to an avatar, or a blend of two from 0 to 1. Values a state leaves out are zero." );
		SBCatalog.Add( "preview.survey", "key:string", "void", "preview", "Show the sight.survey rows in this stream as plain floors and walls while preview.scenery has no map to show." );
		SBCatalog.Add( "preview.paint", "key:string tint:string skin?:string", "void", "preview", "Give a preview.model a hex color and a material group for this frame, as in an observe.entity visual." );
		SBCatalog.Add( "preview.model", "key:string model:string point:string angles:string scale:string actor?:string bone?:string", "void", "preview", "Show a mounted local model. Optional avatar key and bone make this a bone-relative transform. Missing assets are skipped." );
		SBCatalog.Add( "preview.param", "key:string name:string value:number", "void", "preview", "Set an avatar animation float, integer holdtype_handedness or boolean b_* or hit (0/1)." );
		SBCatalog.Add( "preview.pose", "key:string name:string value:string", "void", "preview", "Set an avatar animation vector (space.point) or enum name." );
		SBCatalog.Add( "preview.advance", "key:string delta:number", "void", "preview", "Step the avatar graph by 0 to 0.25 seconds. Default frozen. A negative delta means a jump in time: the pose settles in place." );
		SBCatalog.Add( "preview.line", "start:string end:string color:string width?:number dash?:number", "void", "preview", "World line in #rrggbb or #rrggbbaa. Width and optional dash length in pixels." );
		SBCatalog.Add( "preview.ring", "point:string radius:number color:string width?:number", "void", "preview", "Horizontal circle with a world radius." );
		SBCatalog.Add( "preview.box", "point:string mins:string maxs:string angles:string color:string scale?:string", "void", "preview", "Oriented wire bounds with local corners and optional nonuniform scale." );
		SBCatalog.Add( "preview.beam", "start:string end:string color:string width:number", "void", "preview", "World beam with a soft outline." );
		SBCatalog.Add( "preview.dot", "point:string radius:number color:string", "void", "preview", "Solid projected marker with a pixel radius." );
		SBCatalog.Add( "preview.text", "point:string label:string color:string", "void", "preview", "Project a plain text world label." );
		SBCatalog.Add( "preview.curve", "start:string control:string end:string color:string width?:number", "void", "preview", "Quadratic world curve through a control handle." );
	}
}
