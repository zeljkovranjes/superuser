/// <summary>String destinations in the language ABI. Game values are supplied by the current host,
/// never guessed from Sandbox. Only closed protocol vocabularies live in the compiler.</summary>
public static class SBStudioChoices
{
	public const string Free = "free";
	// Scalars, payloads, opaque runtime values and display copy. New key names must be classified.
	const string Text = " a acceleration action actor addLabel after angles assignments avatar axis b bag ballots before body bone bounds box box_a box_b"
		+ " c candidate candidates cells center chances check choices clickCopy closing clothes columns conjunction container content control counts current"
		+ " d data decision delimiter description detail details diff direction display doneLabel dot durationsRow empty emptyHint end entry eye fallback fallbackText"
		+ " fallbackTitle family feet fill find first flag folder footer forward fragment from half_size handle header hint hints hover html initial inner input inputs"
		+ " item items keys label labels lapsRow left line local manualIdPlaceholder marker mask maxs mediaHosts message mins new_origin normal note noun object"
		+ " observed offset old_origin onLabel one opening opponents options origin other outer p0 p1 parent part parts path pattern phrase pivot placeholder played"
		+ " point points predicted prefix prefixes profile query r rates_bps ratings ready reason recipe rects removeLabel replacement right row rows samples scale"
		+ " scores search second secondary selectedLabel sender separator shape singular size slots source source_box source_id splitsRow start step step_x step_y"
		+ " subtitle summary surface_normal surface_point symbol target targetSplitsRow target_box text thresholds thumbnail tiebreak times timestampsRow tip title to"
		+ " token totals tracks undoLabel unit up url v0 v1 value values vector velocity velocity_a velocity_b version weekdays weights widths wins wish_dir world zone zones ";

	public static string Source( string name, string context, string key, string type )
	{
		if ( type == "scalar" && name == "gui.run" ) return "command.argument";
		if ( type == "scalar" && name == "ui.colorPicker" && key == "value" ) return "game.colours";
		if ( type == "map" ) return "game.maps";
		if ( type == "duration" ) return "duration";
		if ( type != "string" ) return "";
		if ( context == "event" ) return Free; // outputs, not input literals
		if ( name == "profiler.freeze" || name == "profiler.alert" ) return Free;
		if ( Options( name, key ) != "" ) return "options";
		if ( context == "pure" ) return Pure( name, key );
		var source = Exact( name, key );
		if ( source != "" ) return source;
		if ( key == "command" || key == "give" || key == "onAdd" || key == "onRemove" || key == "onToggle" || key == "onReset" || key == "onClear" ) return "game.commands";
		if ( key == "perm" || key == "permission" ) return "game.permissions";
		if ( key == "bind" ) return "local.bind";
		if ( key == "setting" || key == "blockedItems" ) return "game.settings";
		if ( key == "surface" ) return "surface";
		if ( key == "style" && name.StartsWith( "gui." ) || key == "frames" || key == "class" ) return "style";
		if ( key == "icon" || key == "emptyIcon" ) return "game.icons";
		if ( key == "tone" ) return "tone";
		if ( key == "color" || key == "subtitleColor" || key == "foreground" || key == "background" || key == "borderColor" || key == "rowColor" || key == "gradient" || key == "border" || key == "bg" || key == "accent" ) return "game.colours";
		if ( key == "model" || key == "model_path" ) return "game.models";
		if ( key == "mapKey" ) return "game.maps";
		if ( key == "wheelKey" ) return "game.keys";
		if ( key == "rank" ) return "game.ranks";
		if ( key == "channel" ) return "game.channels";
		if ( key == "pin" ) return "pins";
		if ( key == "reference" ) return "game.exports";
		if ( key == "table" || key == "column" || key == "variant" ) return key;
		if ( key == "field" ) return Field( name );
		if ( key == "key" || key == "id" ) return Identifier( name, key );
		if ( key == "getItems" || key == "filterItem" || key == "validateManualId" || key == "formatManualItem" ) return "local." + key;
		if ( key == "actions" || key == "bannerAction" || key == "add" || key == "bulk" || key == "toolbar" || key == "review" || key == "dangerActions" ) return "actions";
		if ( key == "archive" || key == "linked" || key == "jump" ) return "game.commands";
		if ( key == "event" || key == "eventSource" || key == "events" ) return "local.event";
		if ( key == "journal" || key == "category" ) return "local.category";
		if ( key == "topic" ) return "local.topic";
		if ( key == "badge" ) return "local.badge";
		if ( key == "preset" ) return "local.layout";
		if ( key == "name" || key == "group" || key == "menu" || key == "tag" || key == "type" || key == "cue" || key == "status" || key == "style" || key == "trigger" || key == "css" ) return "local." + key;
		if ( key == "weapon" ) return "game.weapons";
		if ( key == "inspect" || key == "confirm" || key == "dangerMenu" || key == "storage" || key == "filters" || key == "fields" || key == "icons" || key == "groups" || key == "tones" || key == "emptyTab" ) return "local." + key;
		return Text.Contains( " " + key + " " ) ? Free : "";
	}

	static string Exact( string name, string key )
	{
		switch ( name + ":" + key )
		{
			case "gui.replaces:area": return "game.panels";
			case "game.property:component": case "game.property:name":
			case "stats.expose:component": case "stats.expose:property": return "game.properties";
			case "gui.style:css": case "gui.css:declarations": return "stylesheet";
			case "gui.tint:low": case "gui.tint:high": case "gui.styled:ink": return "game.colours";
			case "gui.preset:json": case "gui.schema:fields": case "gui.route:equals": case "gui.bind:ink": case "gui.bind:rank": case "gui.title:key":
			case "gui.bind:missing": case "gui.format:template": case "gui.format:missing":
			case "gui.use:design": case "gui.read:design": case "gui.number:design": case "gui.flag:design": case "gui.route:design": return Free;
			case "ui.badge:color": return "tone";
			case "ui.duration:value": return "duration";
			case "rule.matches:value": return "game.all";
			case "gui.surface:key": case "bind.key:id": return "key";
			case "gui.surface:id": return "surface";
			case "bind.key:key": case "ui.keyBind:value": return "game.keys";
			case "game.require:id": return "game.games";
			case "exports.trusts:modules": return "modules";
			case "ui.tab:surface": case "ui.contextAction:surface": return "slots";
			case "ui.chatbox:label": case "ui.scoreboard:label": case "hooks.player:reference": return "labels";
			case "ui.assetList:name": case "ui.domainStatus:name": case "ui.rule_list:items": case "presets.set:key": return "game.settings";
			case "ui.playerTag:name": case "label.show:key": case "ui.scoreboard:custom": return "local.label";
			case "ui.variant:id": case "contact.lookup:kind": case "records.toggle:type": case "records.set:type": case "records.enabled:type": return "variant";
			case "ui.attribute:id": case "records.set:key": return "local.attribute";
			case "chat.channel:id": return "game.channels";
			case "permission.declare:key": case "hasPerm:key": case "people.hasPerm:key": case "people.mayAct:key": return "game.permissions";
			case "ranks.color:id": case "ranks.title:id": case "ranks.exists:id": return "game.ranks";
			case "text.locale:value": case "text.languageName:value": return "game.languages";
			case "addons.is_installed:ident": return "game.addons";
			case "contact.sound:path": return "game.sounds";
			case "contact.disarm:items": case "contact.disarmExcept:items": case "combat.catalog:id": return "game.weapons";
			case "ownership.removeModel:token": return "game.models";
			case "chat.gradient:from": case "chat.gradient:to": return "game.colours";
			case "editor.bind:action": case "editor.key:action": return "game.actions";
			case "presets.save:name": case "presets.load:name": case "presets.set:name": return "local.preset";
			case "styles.set:key": case "styles.get:key": return "local.preset";
			case "ui.settings:group": return "local.settingsGroup";
			case "ui.readerEditor:pages": case "ui.readerEditor:display": case "ui.readerEditor:behavior": return "local.settingsGroup";
			case "ui.readerEditor:revision": case "ui.readerEditor:style": case "ui.html:bind": return "game.settings";
			case "ui.stylePreset:title": return "local.preset";
			case "ui.input:name": case "ui.toggle:name": case "ui.select:name": case "ui.colorPicker:name": case "ui.table:filter": return "local.bind";
			case "ui.playerBadge:text": case "ui.badge:text": case "chat.badge:text": return "local.badge";
			case "ui.readerEditor:notify": case "ui.callChip:argument": return Free;
			case "archive.save:keys": case "archive.save:events": case "archive.open:cue": return "local.buffer";
			case "ui.live:field": return "sync:visible";
			case "ui.chatbox:font": return "local.font";
			case "stats.select:id": case "stats.import:id": case "stats.copy:id": case "stats.delete:id": return "local.profile";
		}
		return "";
	}

	static string Identifier( string name, string key )
	{
		if ( name.StartsWith( "gui." ) ) return key == "id" ? "local.element" : "local.state";
		if ( name.StartsWith( "sync." ) ) return "local.state";
		if ( name.StartsWith( "stats." ) && key == "id" ) return "game.weapons";
		if ( name.StartsWith( "contact." ) ) return "local.attribute";
		if ( name.StartsWith( "archive." ) && key == "key" ) return "local.buffer";
		if ( name == "ui.input" || name == "ui.toggle" || name == "ui.select" || name == "ui.colorPicker" ) return "local.bind";
		if ( name == "editor.bind" ) return "editor.keys";
		if ( name == "hooks.emit" ) return "local.topic";
		var dot = name.IndexOf( '.' );
		return "local." + (dot < 0 ? name : name.Substring( 0, dot ));
	}

	static string Field( string name )
	{
		var scope = name.EndsWith( ".server" ) || name.EndsWith( "Server" ) ? "server" : "player";
		if ( name.StartsWith( "sync." ) ) return "sync:" + scope;
		if ( name.StartsWith( "data." ) ) return scope;
		return name.StartsWith( "stats." ) ? "local.stats" : "";
	}

	static string Pure( string name, string key )
	{
		if ( key == "color" || key == "foreground" || key == "background" || key == "light" || key == "dark" || key == "accent" || key == "base" && name.StartsWith( "palette." ) || (key == "from" || key == "to") && (name.StartsWith( "palette." ) || name.StartsWith( "color." )) || name == "color.named" ) return "game.colours";
		if ( key == "ident" ) return "game.addons";
		if ( key == "path" && name.StartsWith( "propcalc." ) ) return "game.models";
		if ( key == "pool" || key == "recent" || key == "blocked" || key == "current" && name == "round.next_rotation" ) return "game.maps";
		if ( key == "item" || key == "output_item" ) return "local.item";
		if ( key == "key" ) return "local.dictionary";
		if ( key == "name" && name == "html.meta" ) return "local.meta";
		return Text.Contains( " " + key + " " ) ? Free : "";
	}

	public static string Options( string name, string key )
	{
		if ( name == "profiler.read" && key == "field" ) return string.Join( " ", SUPerfWindow.Fields );
		if ( name == "profiler.threshold" && key == "key" ) return "spikeMs warningPct alerts cooldownSec scanSec clusterSize fastSpeed";
		if ( name == "profiler.action" && key == "row" ) return "player cluster model module";
		if ( name == "profiler.detail" && key == "field" ) return "cause owner cluster model module";
		if ( name == "ui.scoreboard" || name == "ui.layoutPreset" ) return Board( key );
		if ( key == "field" ) return Fields( name );
		if ( name.StartsWith( "units." ) ) return Units( name );
		if ( key == "catalog" ) return name == "ui.assetList" ? "weapons entities models tools inputs" : "weapons";
		if ( key == "mode" && name.StartsWith( "sight." ) ) return "solid world visibility tool grip floor map walls ladder water";
		if ( key == "mode" && name.StartsWith( "trajectory.platform" ) ) return "once pingpong loop circuit";
		if ( key == "direction" && name.StartsWith( "build." ) || key == "face" ) return "front back left right up down";
		if ( key == "axis" && (name.StartsWith( "build." ) || name == "zonecalc.split_box") ) return "x y z";
		if ( key == "axis" && name.StartsWith( "rect." ) ) return "x y";
		if ( key == "anchor" && name.StartsWith( "rect." ) ) return "top_left top_center top_right center_left center center_right bottom_left bottom_center bottom_right";
		if ( key == "side" && name.StartsWith( "rect." ) ) return "top bottom left right";
		if ( key == "format" && name.StartsWith( "ui." ) ) return name == "ui.html" ? "html markdown plain" : "html markdown";
		if ( key == "tone" && name.StartsWith( "editor." ) ) return "normal primary muted mono active disabled";
		if ( key == "tone" && name.StartsWith( "preview." ) ) return "primary danger";
		if ( name == "preview.paint" && key == "tint" ) return "game.colours";
		if ( name == "preview.animate" || name == "preview.paint" || name == "preview.avatar" && key == "graph" ) return Free;
		if ( key == "scope" && name.StartsWith( "styles." ) ) return "rank player preset";
		if ( key == "size" && name.StartsWith( "ui." ) ) return "sm md lg full";
		if ( key == "stat" && name.EndsWith( ".movement" ) ) return "walk run crouch jump acceleration deceleration" + (name == "game.movement" ? " speed horizontal vx vy vz" : "");
		switch ( name + ":" + key )
		{
			case "fmt.align:side": return "left center right";
			case "samples.scale:mode": return "floor round";
			case "math.spring:component": return "position velocity";
			case "math.ease:curve": return "quad cubic quart quint sine circ expo back elastic bounce";
			case "trajectory.ease_point:curve": return "linear quad cubic quart quint sine circ expo back smootherstep";
			case "math.ease:direction": case "trajectory.ease_point:direction": return "in out inOut";
			case "palette.theme:name": return "superuser status classic ranks hud";
			case "palette.ramp:space": case "palette.stops:space": return "rgb hsv hsl";
			case "palette.harmony:scheme": return "complementary analogous triadic split tetradic monochrome";
			case "hudmath.scale:mode": return "fit cover width height";
			case "rect.field:name": return "x y w h left top right bottom cx cy area perimeter aspect";
			case "rect.fit:mode": return "contain cover stretch scale_down";
			case "grid.step:direction": return "up down left right";
			case "build.align_boxes:mode": return "min max center before after";
			case "bracket.matches:format": return "single double round_robin";
			case "scene.list:kind": return "cameras pushes network nearby tree bodies connected links";
			case "text.is:kind": return "upper lower control space highSurrogate lowSurrogate";
			case "chat.timestamp:format": return "HH:mm HH:mm:ss";
			case "editor.strip:anchor": return "top bottom";
			case "gui.surface:anchor": return "top-left top top-right left center right bottom-left bottom bottom-right";
			case "gui.surface:layer": return "hud panel nameplate world";
			case "gui.sound:cue": return "click hover";
			case "gui.box:drag": return "move resize";
			case "gui.shape:kind": return "rect circle line";
			case "gui.field:kind": return "text multiline number automatic toggle color optionalColor slider choice tabs icons icon layer action prompt confirm note designs liveDesigns targetChoice template role requiredRole permission player person target team symbol stat import export";
			case "gui.region:part": return "frame toolbar tools layers inspector canvas screen footer section";
			case "gui.chatPreview:sample": return "conversation roles media wide tall small loading failed";
			case "gui.bind:format": case "gui.format:format": return "plain whole decimal percent time";
			case "gui.showIf:test": return "present truthy equals contains below above belowKey";
			case "gui.follow:point": return "head chest feet left right origin";
			case "gui.flip:side": return "left right";
			case "gui.project:key": return "x y width height distance aimed clear scale";
			case "gui.title:kind": return "role player stat";
			case "gui.info:key": return "presets saved published name source active status dirty sharedDirty unsaved unpublished usage liveUsage undo redo chatbox canForget used maximum";
			case "gui.edit:action": return "set copy move remove clear new load live undo redo reset save rename delete publish release apply default update forget";
		}
		return HostOptions( name + ":" + key );
	}

	static string HostOptions( string slot )
	{
		switch ( slot )
		{
			case "menu.context:kind": return "prop player";
			case "contact.ghost:family": return "prop npc entity";
			case "ui.row:align": return "start end center stretch";
			case "chat.channel:prefix": return "@ # $ % & * + - . : ; = ? ^ _ | ~";
			case "ownership.guard:action": return "physgun tool use damage";
			case "ownership.share:access": case "ownership.grant:access": return "all physgun tool use";
			case "ownership.expire:action": return "remove unlock";
			case "physics.ghost:phase": return "spawn thrown held";
			case "physics.limit:metric": return "awake speed";
			case "physics.watch:signal": return "impact transfer overlap";
			case "rule.matches:mode": return "tool exempt path prefab exact";
			case "permission.declare:rank": return "player moderator admin";
			case "evidence.problem:severity": return "amber red";
			case "ui.collection:scope": return "server map";
			case "ui.attribute:kind": return "text color toggle number select list assets sound";
			case "ui.chart:kind": return "line bar donut";
			case "ui.live:scope": return "player server";
			case "ui.validation:rule": return "required equals notEqual min max";
			case "ui.asset_picker:assetSource": return "weapons prefabs entities models tools inputs";
			case "ui.asset_picker:accent": return "neutral success error info warning";
			case "ui.rule_list:autocompleteSource": return "registered_tools";
			case "ui.chatbox:anchor": return "top-left bottom-left platform";
			case "ui.callout:type": return "info warn danger rule";
			case "ui.records:layout": return "feed summary inspector";
			case "ui.zoneMap:shape": return "figure radial grid";
			case "ui.button:style": case "ui.playerAction:style": return "primary ghost danger";
			case "ui.latticeLoader:pattern": return "orbit sweep";
			case "ui.glideSelect:placement": return "bottom top";
			case "ui.statusMark:status": return "pending running done failed";
			case "ui.callChip:status": return "idle running done error";
			case "ui.latticeLoader:status": return "working done error";
			case "buffer.stat:stat": return "sum mean min max median deviation";
		}
		return "";
	}

	static string Board( string key )
	{
		switch ( key )
		{
			case "theme": return "native sandbox custom";
			case "density": return "compact cozy";
			case "sort": return "native name prefix rank kills deaths ping team playtime steamid ratio custom";
			case "mode": return "hold toggle tap";
			case "cursor": return "auto right smart";
			case "group": return "none team rank friends";
			case "prefixes": return "auto rank plain";
			case "left": case "right": return "card menu profile none";
			case "font": return "Inter Roboto Poppins Arial Consolas";
		}
		return "";
	}

	static string Units( string name )
	{
		switch ( name )
		{
			case "units.length": return "u ft yd mi mm cm m km";
			case "units.area": return "u2 ft2 yd2 cm2 m2 km2 ha acre";
			case "units.volume": return "u3 ft3 cm3 m3 L USgal";
			case "units.speed": return "u/s ft/s m/s km/h mph kt";
			case "units.mass": return "g kg t oz lb";
			case "units.acceleration": return "u/s2 ft/s2 m/s2 g";
			case "units.force": return "kg*u/s2 N kN lbf";
			case "units.energy": return "kg*u2/s2 J kJ Wh kWh ft*lbf";
		}
		return "";
	}

	static string Fields( string name )
	{
		switch ( name )
		{
			case "ui.entry": return "id summary details actor status subtitle";
			case "motion.read": return "ping tick body position velocityZ groundVelocity gravity speed jump jumpDown leftDown rightDown finite ladder water mode vehicle physics noclip allowed changes noclipAt movedAt";
			case "combat.read": return "id path package class category kind name owner origin direction end aiming scoped usesAmmo usesClip1 usesClip2 clip1 clip2 ammo1 ammo2 max1 max2 reloading delay secondaryDelay automatic secondaryAutomatic reloadTime range radius pellets damage headMultiplier penetration speed spreadBase spreadGrowth spreadCurrent spreadScale spreadRecovery adsScale recoil recoilYaw primaryDown secondaryDown";
			case "combat.catalog": return "icon mount mountTitle";
			case "combat.model": return "path source mins maxs position rotation scale hold fallback relative";
			case "combat.hit": return "origin position amount impulse bone boneLocal victim attacker instigator weapon target source shooter";
			case "combat.pull": return "shooter weapon weaponName target zone damage distance moving airborne turn throughWorld kill opening explosive shot ttk hit inContact flags record";
			case "combat.pullNum": return "damage distance turn ttk zone flags";
			case "combat.group": return "shooter weapon weaponName explosive totals allTotals zones zoneTotals openZones followZones killTurns killVictims victims victimHits victimHeads";
			case "combat.groupNum": return "shots openingShots contactShots contactOpeningShots hits openingHits damage distanceSum movingHits movingHeadHits throughWorldHits kills ttkSum ttkCount victimCount";
			case "gripState.read": return "object body hover hand handBody active pulling point offset range carrying allowCarry throwSpeed";
			case "gripState.event": return "mass maxMass body cancelled";
			case "vehicle.read": return "drive physics center allowed speed sprint seat sitting vehicle";
			case "spawnInfo.read": return "source package title path weapon name characters size";
			case "toolInfo.removed": return "name owner selectable";
			case "scene.read": return "root parent body name path owner creator simulator player position rotation scale finite mins maxs velocity thrown motion active mass prefab world map jail noclip flung driven camera";
			case "scene.model": return "path source position rotation scale mins maxs";
			case "scene.bounds": return "mins maxs";
			case "scene.visual": return "kind class object prefab active";
			case "observe.read": return "body maxHealth position rotation facing graph animation outfit appearance scale scaleRaw clothing weapon weaponModel weaponPosition weaponRotation weaponScale weaponScaleRaw weaponRelative weaponVisual weaponHold tool held beam pulling beamStart contact";
			case "observe.entity": return "name owner player prop model position rotation scale scaleRaw velocity mins maxs modelPosition modelRotation modelScale modelScaleRaw thrown visual";
			case "observe.detail": return "eye angles damage mins maxs shot weapon bone pelletIndex";
			case "evidence.field": return "category target name at summary details actor status note reviewer clip screenshot banned";
		}
		return "";
	}
}
