public static class SBViewWireTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var program = SBCompiler.Compile( "module \"roombook\" { title: \"Rooms\" }\n"
			+ "settings { room: string = \"North\" }\n"
			+ "ui.page(\"Overview\", perm: \"roombook.view\"); ui.tabs([\"Rooms\", \"Help\"]);\n"
			+ "ui.card(\"Room\"); ui.stat(\"Name\", value: settings.room); ui.end();\n"
			+ "ui.richText(\"# Help\"); ui.end(); ui.playerBadge(\"Staff\");\n"
			+ "ui.drawer(\"rules\", \"Rules\"); ui.richText(\"Rules\"); ui.end();\n"
			+ "ui.page(\"Second\"); ui.table([\"Room\", \"Group\"], [[\"East\", \"Staff\"], [\"West\", \"Guest\"]]);" );
		var settings = new Dictionary<string, string>();
		settings["settings.room"] = "South";
		var privateUi = SBCompiler.Compile( "module \"inventory\" { sidebar:false } settings { deny:string=\"\" } "
			+ "ui.window(\"items\",\"Items\"); ui.asset_picker(\"Items\",\"weapons\",\"deny\"); ui.end(); "
			+ "ui.playerBadge(\"Member\"); ui.stat(\"Count\",\"1\"); ui.page(\"Rules\"); ui.richText(\"Welcome\");" );
		var visible = SBViewWire.Tree( privateUi, settings );
		var preview = SBViewWire.Tree( privateUi, settings, true );
		if ( visible.Count != 1 || visible[0].Kind != "ui.playerBadge" || privateUi.Settings[0].ListUI != "asset_picker"
			|| preview.Count != 4 || !preview[0].Window || !preview[2].Page || preview[3].Title != "Rules" )
			failures.Add( "Sidebar opt-out must hide only standalone navigation, not settings, actions or Studio preview." );
		var first = SBViewWire.Tree( program, settings );
		settings["settings.room"] = "West";
		var next = SBViewWire.Tree( program, settings );
		if ( first.Count != 3 || first[1].Kind != "ui.playerBadge" || first[2].Title != "Second" || first[0].Id == first[2].Id )
			failures.Add( "An independent badge or second page was swallowed by the first page." );
		var tabs = first[0].Children[0];
		if ( tabs.Children[1].Index != 1 || tabs.Children[1].Kind != "ui.richText" || first[0].Children[1].Title != "Rules" )
			failures.Add( "Closing a nested container left the next tab or drawer under the wrong parent." );
		if ( tabs.Children[0].Children[0].Arg( "value", 1, "" ) != "South" || next[0].Children[0].Children[0].Children[0].Arg( "value", 1, "" ) != "West" )
			failures.Add( "A live setting changed the draft or a previous subscriber's snapshot." );
		if ( first[2].Children[0].Arg( "rows", 1, "" ) != "East,Staff;West,Guest" ) failures.Add( "Table row boundaries were lost." );

		var row = SuperuserJson.Parse( "{\"kind\":\"ui.page\",\"id\":\"sb.roombook.v0\",\"index\":0,\"args\":[\"0\",\"Rooms\"],\"children\":[{\"kind\":\"ui.badge\",\"id\":\"sb.roombook.v4\",\"index\":1,\"args\":[\"0\",\"West\"]}]}" );
		var page = SBViewWire.Read( row, "roombook", 0 );
		if ( page.Children[0].Index != 1 || page.Children[0].Arg( "text", 0, "" ) != "West" ) failures.Add( "Filtering a protected child shifted its sibling's tab." );
		if ( SBViewWire.Read( row, "other", 0 ) is not null ) failures.Add( "A page could be attached to a different module." );
		var children = row["children"] as JsonArray;
		children[0]["kind"] = JsonValue.Create( "ui.customPanel" );
		if ( SBViewWire.Read( row, "roombook", 0 ) is not null ) failures.Add( "An unapproved child component reached the renderer." );
		var action = SBCompiler.Compile( "module \"clinic\" {} command \"heal\"(target:player) { perm:\"clinic.use\" } ui.playerAction(\"Heal\", command:\"heal\");" );
		var buttonTarget = SBViewWire.Tree( action, settings )[0];
		if ( buttonTarget.Command != "clinic.heal" || buttonTarget.Command != action.Commands[0].QualifiedName )
			failures.Add( "A second module can capture an unqualified profile action." );
		var limit = new string( 'x', 48 ) + "." + new string( 'y', 48 );
		if ( !SuperuserKey.IsCommand( limit ) || SuperuserKey.IsValid( limit ) || SuperuserKey.IsCommand( limit + "x" ) )
			failures.Add( "The namespace separator must fit without widening permission keys." );
		var windows = "module \"catalog\" {} settings { deny:string = \"\" } ui.window(\"restrictions\", \"Models\", width:9000, height:7); ";
		var list = SBCompiler.Compile( windows + "ui.assetList(\"deny\", \"models\"); ui.end();" );
		var editor = SBViewWire.Tree( list, settings )[0];
		if ( !editor.Window || editor.Command != "" || editor.Title != "Models" || editor.WindowKey != "restrictions" || list.Settings[0].Catalog != "models"
			|| editor.Number( "width", 2, 640f, 360f, 1080f ) != 1080f || editor.Number( "height", 3, 460f, 220f, 800f ) != 220f )
			failures.Add( "An asset window lost its identity, settings binding or size bounds." );
		foreach ( var invalid in new List<string> { "ui.assetList(\"other.deny\",\"models\");", "ui.assetList(\"deny\",\"anything\");",
			"ui.assetList(\"deny\",\"models\"); ui.assetList(\"deny\",\"tools\");", "ui.window(\"nested\",\"Nested\");", "ui.assetList(\"deny\",settings.deny);" } )
		{
			var rejected = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", windows + invalid } } );
			if ( rejected.Program is not null ) failures.Add( "Unsafe catalog binding accepted: " + invalid );
		}
		Documents( failures );
		MicroControls( failures );
		ListBindings( failures );
		CustomPickers( failures );
		return failures;
	}

	static void Documents( List<string> failures )
	{
		var header = "module \"guidebook\" {} settings { body:string=\"Rules\"; format:enum(\"html\",\"markdown\")=\"html\"; url:string=\"\" } ";
		var program = SBCompiler.Compile( header + "ui.page(\"Guide\"); ui.html(settings.body, format:settings.format); ui.domainStatus(\"url\"); ui.end();" );
		var settings = new Dictionary<string, string> { { "settings.body", "## Help" }, { "settings.format", "markdown" } };
		var page = SBViewWire.Tree( program, settings )[0];
		var doc = page.Children[0];
		if ( doc.Arg( "content", 0, "" ) != "## Help" || doc.Arg( "format", -1, "" ) != "markdown"
			|| doc.Arg( "draftContent", -1, "" ) != "body" || doc.Arg( "draftFormat", -1, "" ) != "format" || doc.Command != "" )
			failures.Add( "Document content, format or local draft binding lost." );
		var encoded = SuperuserJson.Parse( "{\"kind\":\"ui.html\",\"id\":\"sb.guidebook.v1\",\"index\":0,\"args\":[\"0\",\"<b>Hello</b>\",\"bind\",\"local\"]}" );
		var decoded = SBViewWire.Read( encoded, "guidebook", 0 );
		if ( decoded is null || decoded.Arg( "bind", 1, "" ) != "local" || decoded.Arg( "content", 0, "" ) != "<b>Hello</b>" )
			failures.Add( "HTML document did not survive client projection." );
		encoded["kind"] = JsonValue.Create( "ui.webView" );
		if ( SBViewWire.Read( encoded, "guidebook", 0 ) is not null ) failures.Add( "A non-URL arrived as a web destination." );
		foreach ( var invalid in new List<string> { "ui.html(\"ok\",bind:settings.body);", "ui.html(\"ok\", format:\"script\");", "ui.domainStatus(\"missing\");",
			"ui.domainStatus(\"url\", trusted:true);", "ui.webView(\"https://sbox.game\");" } )
		{
			var rejected = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", header + invalid } } );
			if ( rejected.Program is not null ) failures.Add( "Unsafe document binding accepted: " + invalid );
		}
	}

	static void MicroControls( List<string> failures )
	{
		var header = "module \"motionlab\" { title:\"Motion Lab\" } command \"demo\"(value:string?) { perm:\"motionlab.test\"; print(value) } ";
		var program = SBCompiler.Compile( header
			+ "ui.page(\"Control lab\"); "
			+ "ui.pillNav([\"Choices\",\"Numbers\",\"Feedback\",\"Actions\"]); "
			+ "ui.stack(); "
			+ "ui.rubberSegment(\"Audience\",[\"All\",\"Visitors\",\"Staff\"],\"Visitors\",\"audience\"); "
			+ "ui.jellyRadio(\"Detail\",[\"Low\",\"Normal\",\"High\"],\"Normal\",\"detail\"); "
			+ "ui.glideSelect(\"Map\",[\"Construct\",\"City\",\"Flatgrass\"],\"City\",\"map\"); "
			+ "ui.mentionDeck(\"Mention\",[[\"alpha\",\"Morgan\",\"Staff\"],[\"beta\",\"Ali\",\"Player\"]],\"people\",value:[\"beta\"]); "
			+ "ui.animatedList(\"Views\",[[\"events\",\"Activity\",\"inbox\",\"Last hour\"],[\"maps\",\"Maps\",\"map\",\"Favorites\"],[\"modules\",\"Modules\",\"module\"],[\"ranks\",\"Ranks\",\"lock\"],[\"settings\",\"Settings\",\"settings\"]],\"maps\",\"views\",maxHeight:128); "
			+ "ui.end(); "
			+ "ui.stack(); "
			+ "ui.wakeSlider(\"Mix\",3.5,\"mix\",-1,10,0.5,bars:32,showValue:true); "
			+ "ui.scrubField(\"Radius\",12,\"radius\",0,100,1,unit:\"u\"); "
			+ "ui.cometDial(\"Pitch\",32,\"pitch\",0,100,1,unit:\"%\"); "
			+ "ui.codeSlots(\"Room code\",\"012\",\"code\"); "
			+ "ui.keyReveal(\"Guest pass\",\"example-value\",copyable:false); "
			+ "ui.end(); "
			+ "ui.stack(); "
			+ "ui.statusMark(\"Load project\",\"done\");ui.statusMark(\"Load maps\",\"running\",0.5);ui.statusMark(\"Scan\",\"running\");ui.statusMark(\"Apply\",\"pending\");ui.statusMark(\"Cache\",\"failed\"); "
			+ "ui.callChip(\"Search\",\"all maps\",\"running\");ui.callChip(\"Fetch\",\"local\",\"error\",command:\"demo\");ui.latticeLoader(\"Loading\"); "
			+ "ui.squishSwitch(\"Enabled\",false,\"enabled\");ui.bellToggle(\"Notify me\",false,\"bell\",count:3);ui.pulseHeart(\"Follow\",false,\"heart\",count:7);ui.peekRating(\"Rating\",3,\"rating\"); "
			+ "ui.end(); "
			+ "ui.stack(); "
			+ "ui.dock();ui.button(\"Map\",\"demo\",icon:\"map\");ui.button(\"Edit\",\"demo\",icon:\"edit\");ui.button(\"Save\",\"demo\",icon:\"check\");ui.end(); "
			+ "ui.holdButton(\"Hold to confirm\",\"demo\",durationMs:700);ui.slideCommit(\"Slide to confirm\",\"demo\");ui.fuseButton(\"Archive\",\"demo\",durationMs:1200); "
			+ "ui.end();ui.end();ui.end(); "
		);
		var tabs = SBViewWire.Tree( program, new Dictionary<string, string>() )[0].Children[0].Children;
		var fields = tabs[0].Children;
		if ( fields[0].Arg( "options", 1, "" ) != "All,Visitors,Staff" || fields[2].Arg( "bind", 3, "" ) != "map"
			|| fields[3].Arg( "items", 1, "" ) != "alpha,Morgan,Staff;beta,Ali,Player" || fields[4].Arg( "value", 2, "" ) != "maps" )
			failures.Add( "Choice fields lost a value, ID or bind name while flattening the page." );
		var wake = tabs[1].Children[0];
		if ( wake.Number( "step", 5, 1f, 0.001f, 10f ) != 0.5f || wake.Number( "min", 3, 0f, -100f, 100f ) != -1f
			|| tabs[1].Children[3].Arg( "value", 1, "" ) != "012" || tabs[1].Children[4].Arg( "copyable", -1, "" ) != "false" )
			failures.Add( "A numeric grid, leading zero or key display policy changed during serialization." );
		var actions = tabs[3].Children;
		if ( tabs[2].Children[5].Command != "" || tabs[2].Children[6].Command != "motionlab.demo"
			|| actions[0].Children[2].Command != "motionlab.demo" || actions[1].Command != "motionlab.demo"
			|| actions[2].Command != "motionlab.demo" || actions[3].Command != "motionlab.demo" )
			failures.Add( "A display control invoked an action or a confirmation lost its module scope." );
		foreach ( var invalid in new List<string> {
			"ui.holdButton(\"Delete\",\"admin.ban\");",
			"ui.callChip(\"Run\",command:\"unknown\");",
			"ui.statusMark(\"Result\",\"success\");",
			"ui.latticeLoader(\"Pending\",\"bogus\");",
			"ui.wakeSlider(\"Mix\",step:0);",
			"ui.cometDial(\"Radius\",step:-1);",
			"ui.dock(); ui.input(\"Name\"); ui.end();",
			"ui.keyReveal(\"Test\",\"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx\");",
		} )
			if ( SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", header + invalid } } ).Program is not null )
				failures.Add( "A control accepted an unsafe command, invalid state or invalid layout: " + invalid );
	}

	static void CustomPickers( List<string> failures )
	{
		var head = "module \"loadout\" {} settings { ids:string=\"\" } ";
		var start = "ui.asset_picker(\"Pick\",blockedItems:\"ids\",";
		var source = "items:[{id:\"bell\",label:\"Desk bell\",category:\"sound\",subtitle:\"Reception\",tags:[\"Chime\"],"
			+ "thumbnail:\"https://example.com/x.png\",icon:\"notifications\",badge:\"New\",meta:{kind:\"ring\"}},"
			+ "{id:\"locked\",label:\"Locked\",disabled:true}]";
		var program = SBCompiler.Compile( head + start + source + ",allowManualId:false,tabs:[{id:\"sound\",label:\"Sounds\"}],extendTabs:true);" );
		var definition = program.Settings[0].Definition( program.Id );
		var picker = new SBPickerRun( definition, "", null );
		foreach ( var query in new List<string> { "DESK", "bell", "eCep", "CHIME" } )
		{
			var page = picker.Browse( query, "sound" );
			var results = page["items"] as JsonArray;
			if ( results.Count != 1 || results[0]["id"].ToString() != "bell" || results[0]["icon"].ToString() != "notifications"
				|| results[0]["thumbnail"] is not null || results[0]["meta"] is not null || results[0]["badge"].ToString() != "New" )
				failures.Add( "Picker search, local-only image fallback or private metadata projection failed: " + query );
		}
		if ( picker.Refusal( "LOCKED", "", "" ) is null || picker.Refusal( "bell,missing", "", "" ) is null || picker.Refusal( "bell", "", "" ) is not null )
			failures.Add( "A direct picker accepted a disabled or unknown ID or refused a listed item." );
		if ( SBPickerItem.Image( "icons/bell.png" ) == "" || SBPickerItem.Image( "../secret.png" ) != "" || SBPickerItem.Image( "//server/icon.jpg" ) != "" )
			failures.Add( "A picker accepted an unsafe texture or rejected a local image." );

		var callbacks = "picker.getItems \"build\"(query,tab,context) { let rows=[]; let i=0; while i<2 { "
			+ "rows=[rows,{id:\"slot\"+i,label:query+tab+i,subtitle:context.key,tags:[\"Sound\"],meta:{kind:\"ring\"}}]; i=i+1 } return rows } "
			+ "picker.filterItem \"match\"(item,q,tab,selected) { if tab==\"chosen\" { return picker.contains(selected,item.id) } "
			+ "return item.meta.kind==\"ring\" && picker.contains(item.tags,\"SOUND\") && text.contains(item.label,q) } "
			+ "picker.validateManualId \"valid\"(raw) { return {ok:text.validKey(raw),error:\"Use a key\"} } "
			+ "picker.formatManualItem \"format\"(raw) { return {id:raw,label:text.upper(raw),category:\"custom\"} } ";
		var full = start + "getItems:\"build\",filterItem:\"match\",validateManualId:\"valid\",formatManualItem:\"format\","
			+ "tabs:[{id:\"ring\",label:\"Rings\"},{id:\"chosen\",label:\"Chosen\"}],addLabel:\"Select\",removeLabel:\"Drop\","
			+ "selectedLabel:\"Selected\",manualIdPlaceholder:\"Group ID\",accent:\"success\"); ";
		var dynamicProgram = SBCompiler.Compile( head + "ui.page(\"Loadout\");" + full + "ui.end(); " + callbacks );
		var dynamicSetting = dynamicProgram.Settings[0].Definition( dynamicProgram.Id );
		var run = new SBPickerRun( dynamicSetting, "slot0,extra", null );
		var page1 = run.Browse( "A", "ring" );
		var page2 = run.Browse( "B", "chosen" );
		if ( page1["items"][0]["label"].ToString() != "Aring0" || page1["items"][0]["subtitle"].ToString() != "loadout.ids"
			|| page1["counts"][0].ToString() != "2" || page1["counts"][1].ToString() != "2" || page2["items"][0]["label"].ToString() != "Bchosen0"
			|| page2["items"][1]["label"].ToString() != "EXTRA" || !page2["items"][1]["manual"].GetValue<bool>() )
			failures.Add( "Dynamic items lost query, tab, context, counts, selected set or manual formatting." );
		if ( run.Refusal( "slot1,bad id", "", "" ) != "Use a key" || run.Refusal( "group", "", "" ) is not null || run.Refusal( "", "", "" ) is not null )
			failures.Add( "Authoritative validation failed for manual entry, whole-list replacement or removal." );
		var legacy = SBCompiler.Compile( head + "ui.asset_picker(\"Tools\",\"tools\",\"ids\",filterItem:\"filter\"); "
			+ "picker.filterItem \"filter\"(item,q,t,s) { return t==\"all\" && item.id==q }" );
		var catalog = new SBPickerRun( legacy.Settings[0].Definition( legacy.Id ), "", null );
		var batch = SuperuserJson.Parse( "{\"items\":[{\"id\":\"a\",\"label\":\"One\"},{\"id\":\"b\",\"label\":\"Two\"}]}" );
		var filtered = catalog.Catalog( "b", batch["items"] as JsonArray, false );
		if ( filtered["masks"][0].ToString() != "0" || filtered["masks"][1].ToString() != "1" )
			failures.Add( "Built-in catalog filtering ignored the supplied query or tab." );

		foreach ( var bad in new List<string> {
			start + "items:[],assetSource:\"models\");", start + "items:[],getItems:\"build\");" + callbacks,
			start + "items:[{label:\"Missing ID\"}]);", start + "items:[{id:\"a\",label:\"A\",disabled:\"no\"}]);",
			start + "items:[{id:\"x\",label:\"X\",meta:{foo:true}}]);", start + "items:[{id:\"x\",label:\"X\",tags:[settings.ids]}]);",
			start + "items:[{id:\"a\",label:\"A\"},{id:\"A\",label:\"B\"}]);", start + "items:[],filterItem:\"build\");" + callbacks,
			start + "items:[],tabs:[{id:\"all\",label:\"All\"}],extendTabs:true);", start + "items:[],accent:\"url(x)\");",
			"picker.getItems \"bad\"(q,t,c) { if false { kv.set(\"a\",\"b\") } return [] }",
			"picker.getItems \"bad\"(q,t,c) { return [{id:settings.ids,label:\"x\"}] }",
			"picker.filterItem \"bad\"(item,q,t,s) { return people.count()>0 }",
			"picker.filterItem \"bad\"(item,q,t,s) { if false { return item.label } return true }",
			"picker.validateManualId \"bad\"(raw) { return {ok:raw} }", "picker.formatManualItem \"bad\"() { return {id:\"x\",label:\"x\"} }",
			"on(\"join\")(p) { let item={id:p.id,label:p.name} }" } )
		{
			if ( SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", head + bad } } ).Program is not null )
				failures.Add( "Unsafe picker declaration or callback compiled: " + bad );
		}
		var loop = SBCompiler.Compile( head + start + "getItems:\"loop\"); picker.getItems \"loop\"(q,t,c) { while true {} return [] }" );
		var bounded = new SBPickerRun( loop.Settings[0].Definition( loop.Id ), "", null );
		var stopped = false;
		try { bounded.Browse( "", "all" ); }
		catch ( Exception error ) { stopped = error.Message.Contains( "budget" ); }
		if ( !stopped ) failures.Add( "A provider escaped the VM instruction limit." );
	}

	static void ListBindings( List<string> failures )
	{
		var code = "module \"policies\" {} ";
		var declarations = "settings { deny:string=\"one, two,one\" @label(\"Old\") @description(\"Old help\") @group(\"Old group\"); "
			+ "allow:string=\"\"; assets:string=\"\" @description(\"Pick here\") @group(\"Files\"); active:bool=true } "
			+ "command \"change\"(item:string) { perm:\"policies.change\"; print(item) } "
			+ "command \"clear\"() { perm:\"policies.clear\" } ";
		var plain = "ui.rule_list(id:\"ids\", label:\"Denied\", description:\"Enter IDs\", placeholder:\"ID\", items:\"deny\", onAdd:\"change\", onRemove:\"change\", onReset:\"clear\"); ";
		var tools = "ui.rule_list(\"tools\", \"Allowed\", \"Tools\", \"Tool ID\", \"registered_tools\", \"allow\"); ";
		var assets = "ui.asset_picker(blockedItems:\"assets\", title:\"Objects\", assetSource:\"prefabs\", onToggle:\"change\", onClear:\"clear\", allowManualId:false); ";
		var program = SBCompiler.Compile( code + plain + tools + assets + declarations );
		var values = new Dictionary<string, string>();
		if ( SBViewWire.Tree( program, values ).Count != 0 ) failures.Add( "Top-level list bindings created a sidebar page." );
		var rules = program.Settings[0].Definition( program.Id );
		if ( rules.Kind != "list" || rules.ListUI != "rule_list" || rules.Catalog != "" || rules.Group != "Lists" || rules.Default != "one,two"
			|| rules.Title != "Denied" || rules.Description != "Enter IDs" || rules.Placeholder != "ID" || rules.OnAdd != "change"
			|| rules.OnRemove != "change" || rules.OnReset != "clear" || program.Settings[1].Catalog != "registered_tools" )
			failures.Add( "A rules tab lost its local binding, defaults, callbacks or display metadata." );
		var picker = program.Settings[2].Definition( program.Id );
		if ( picker.Kind != "list" || picker.ListUI != "asset_picker" || picker.Catalog != "prefabs" || picker.Title != "Objects"
			|| picker.Description != "Pick here" || picker.Group != "Files" || picker.OnToggle != "change" || picker.OnClear != "clear" || picker.AllowManualId )
			failures.Add( "A picker lost its original group and help, source, manual-entry policy or callbacks." );
		if ( !program.Permissions.Contains( "policies.change" ) || !program.Permissions.Contains( "policies.clear" )
			|| !program.Capabilities.Contains( "ui.rule_list" ) || !program.Capabilities.Contains( "ui.asset_picker" )
			|| !program.Capabilities.Contains( "console.print" ) || !program.Capabilities.Contains( "commands.register" ) )
			failures.Add( "Settings-only list callbacks lost their normal permission or capability checks." );
		var nested = SBCompiler.Compile( code + declarations + "ui.window(\"lists\",\"Lists\"); ui.card(); " + tools + plain + assets + "ui.end(); ui.end();" );
		var views = SBViewWire.Tree( nested, values )[0].Children[0].Children;
		if ( views.Count != 3 || views[0].Arg( "items", 5, "" ) != "allow" || views[1].Arg( "items", 5, "" ) != "deny"
			|| views[2].Arg( "blockedItems", 2, "" ) != "assets" || views[2].Command != "" )
			failures.Add( "Nested list editors lost their order or became ordinary command buttons." );
		foreach ( var source in new List<string> { "weapons", "prefabs", "entities", "models", "tools", "inputs" } )
		{
			var pick = SBCompiler.Compile( code + "settings { deny:string=\"\" } ui.asset_picker(\"Items\", \"" + source + "\", \"deny\");" );
			var setting = pick.Settings[0].Definition( pick.Id );
			if ( setting.Catalog != source || !setting.AllowManualId || setting.OnToggle != "" || pick.Commands.Count != 0 )
				failures.Add( "Picker requires callbacks, manual entry is disabled or source changed: " + source );
		}

		var path = new string( 'a', 256 );
		var longList = code + "settings { deny:string=\"" + path + ",second\" } ";
		var bind = "ui.rule_list(\"rules\",\"Rules\",\"\",\"ID\",items:\"deny\");";
		var longRules = SBCompiler.Compile( longList + bind );
		if ( longRules.Settings[0].Default != path + ",second" ) failures.Add( "A rule-list default was shortened to the text setting limit." );
		foreach ( var invalidDefault in new List<string> { longList, longList.Replace( path, path + "a" ) + bind } )
			if ( SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", invalidDefault } } ).Program is not null )
				failures.Add( "A plain text value or individual rule exceeded its own limit." );

		var rule = "ui.rule_list(\"ids\",\"IDs\",\"\",\"ID\",";
		var asset = "ui.asset_picker(\"Items\",\"models\",";
		var invalid = new List<string> {
			rule + "items:settings.allow);", rule + "items:\"other.deny\");", rule + "items:\"active\");", rule + "items:\"missing\");",
			rule + "items:\"deny\",autocompleteSource:\"tools\");", rule + "items:\"deny\",autocompleteSource:settings.allow);",
			rule + "\"deny\",onRemove:\"policies.change\");", rule + "\"deny\",onReset:\"change\");", rule + "\"deny\",onAdd:\"clear\");",
			rule + "\"deny\",onAdd:settings.allow);", rule + "\"deny\",onRemove:\"missing\");", rule + "\"deny\",onAdd:\"change;quit\");",
			"command \"opt\"(item:string?) { perm:\"policies.change\" } " + rule + "\"deny\",onAdd:\"opt\");",
			"command \"extra\"(item:string, amount:int?) { perm:\"policies.change\" } " + rule + "\"deny\",onAdd:\"extra\");",
			"command \"wrong\"(item:player) { perm:\"policies.change\" } " + asset + "\"assets\",onToggle:\"wrong\");",
			asset + "\"assets\",onClear:\"change\");", asset + "\"assets\",allowManualId:settings.active);", asset + "\"assets\",allowManualId:\"false\");",
			asset + "\"other.assets\");", asset + "settings.allow);", asset + "\"active\");", "ui.asset_picker(\"Items\",\"registered_tools\",\"assets\");",
			plain + "ui.end();", plain + rule + "\"allow\");", plain + asset + "\"deny\");", "ui.assetList(\"assets\",\"models\"); " + assets
		};
		foreach ( var body in invalid )
		{
			var rejected = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", code + declarations + body } } );
			if ( rejected.Program is not null ) failures.Add( "Accepted unsafe list editor: " + body );
		}
	}
}
