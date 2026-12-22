/// <summary>Editable source, never native scripts. The same compiler checks starters, drafts and installed modules.</summary>
public static class SBStudioTemplates
{
	public static void Add( SuperuserDropdown menu )
	{
		menu.Add( "", SuperuserLocale.Text( "Templates" ) );
		menu.AddGroup( SuperuserLocale.Text( "Commands and events" ) );
		menu.Add( "hello", SuperuserLocale.Text( "Basic Command" ) );
		menu.Add( "perfwatch", SuperuserLocale.Text( "Frame watch" ) );
		menu.Add( "playercare", SuperuserLocale.Text( "Player Action" ) );
		menu.Add( "chatfilter", SuperuserLocale.Text( "Chat Filter" ) );
		menu.Add( "banwave", SuperuserLocale.Text( "Ban Wave Queue" ) );
		menu.Add( "helloguard", SuperuserLocale.Text( "Command Interceptor" ) );
		menu.AddGroup( SuperuserLocale.Text( "Interface" ) );
		menu.Add( "mychat", SuperuserLocale.Text( "Custom Chatbox" ) );
		menu.Add( "roster", SuperuserLocale.Text( "Custom Scoreboard" ) );
		menu.Add( "pickdemo", SuperuserLocale.Text( "Custom Asset Pickers" ) );
		menu.Add( "composer", SuperuserLocale.Text( "Split-Pane Rich Editor" ) );
		menu.Add( "handbook", SuperuserLocale.Text( "Tabbed Overlay" ) );
		menu.Add( "website", SuperuserLocale.Text( "HTML and Web Pages" ) );
	}

	static string Header( string id, string title, string description )
	{
		return "module \"" + id + "\" {\n\ttitle: \"" + title + "\",\n\tdescription: \"" + description + "\",\n\tauthor: \"Server staff\"\n}\n\n";
	}

	public static string Source( string id )
	{
		switch ( id )
		{
			case "perfwatch":
				return "module \"perfwatch\" { title: \"Frame watch\" }\n"
					+ "settings { limit: number = 35 }\n"
					+ "on(\"permissions\")() {\n"
					+ "\tpermission.declare(\"perfwatch.inspect\", \"Inspect load\", \"Check player and module load\", \"admin\");\n"
					+ "\tpermission.declare(\"perfwatch.freeze\", \"Freeze pile\", \"Freeze a selected pile with Performance access\", \"admin\");\n"
					+ "}\n"
					+ "on(\"start\")() {\n"
					+ "\tprofiler.threshold(\"spikeMs\", settings.limit);\n"
					+ "\tprofiler.action(\"player\", \"Check load\", \"load\");\n"
					+ "\tprofiler.action(\"cluster\", \"Stop pile\", \"pile\");\n"
					+ "\tprofiler.action(\"module\", \"Check frame\", \"frame\");\n"
					+ "\ttimers.every(1, \"sample\");\n"
					+ "}\n"
					+ "on(\"timer\")(key) {\n"
					+ "\tprofiler.metric(\"change\", profiler.read(\"frameMs\", 0) - profiler.read(\"frameMs\", 1));\n"
					+ "}\n"
					+ "on(\"profiler.spike\")(ms, awake) {\n"
					+ "\tprofiler.metric(\"hitch\", ms);\n"
					+ "\tlet cause = profiler.detail(\"cause\", 0);\n\tprint(\"Measured: {cause}\");\n"
					+ "}\n"
					+ "on(\"profiler.health\")(previous, current) { print(\"Health: {previous} to {current}\"); }\n"
					+ "command \"load\"(target:player) {\n"
					+ "\tperm:\"perfwatch.inspect\", immunity:true;\n"
					+ "\tlet awake = profiler.read(\"awake\", 0);\n"
					+ "\thud.notify(caller, \"{target.name} · Server awake: {awake}\", 5);\n"
					+ "}\n"
					+ "command \"frame\"(id:string) {\n"
					+ "\tperm:\"perfwatch.inspect\";\n"
					+ "\tlet now = profiler.read(\"frameMs\", 0);\n"
					+ "\thud.notify(caller, \"{id} · Host frame: {now} ms\", 5);\n"
					+ "}\n"
					+ "command \"pile\"(point:string) {\n"
					+ "\tperm:\"perfwatch.freeze\";\n"
					+ "\tif (!profiler.freeze(point)) { print(\"Select a live pile with Performance action access.\"); }\n"
					+ "}\n";
			case "hello":
				return Header( id, "Hello", "Send a personal welcome to a player." )
					+ "settings {\n\tgreeting: string = \"Welcome,\" @label(\"Greeting\")\n}\n\n"
					+ "command \"hello\" (target: player) {\n\tperm: \"hello.send\", description: \"Welcome a player\";\n"
					+ "\tchat.sendTo(target, [chat.span(settings.greeting + \" \" + target.name)]);\n\tprint(\"Welcomed \" + target.name);\n}\n";
			case "playercare":
				return Header( id, "Player Care", "Send a rules reminder from a player profile." )
					+ "settings {\n\treminder: string = \"Please read the server rules.\" @label(\"Reminder\")\n}\n\n"
					+ "command \"remindrules\" (target: player) {\n\tperm: \"playercare.remind\", immunity: true;\n"
					+ "\tchat.sendTo(target, [chat.badge(\"Staff\", color: \"info\"), chat.span(settings.reminder)]);\n}\n\n"
					+ "ui.playerAction(\"Send reminder\", command: \"remindrules\", perm: \"playercare.remind\");\n";
			case "chatfilter":
				return Header( id, "Chat Filter", "Remove an exact phrase from chat." )
					+ "settings {\n\tblocked: string = \"spam\" @label(\"Blocked message\")\n}\n\n"
					+ "on(\"chat.send\", priority: 20) (msg) {\n\tif (msg.text == settings.blocked) {\n\t\tmsg.cancel();\n\t}\n}\n";
			case "banwave":
				return Header( id, "Ban Wave Queue", "Stage reasons for review. Approve one queued player per staff action." )
					+ "command \"queueban\" (target: player, reason: string) {\n\tperm: \"banwave.queue\", immunity: true;\n"
					+ "\tkv.set(\"queue_\" + target.id, reason);\n\tprint(\"Queued \" + target.name + \": \" + reason);\n}\n\n"
					+ "// Only an authorized caller can approve a queued ban.\n"
					+ "command \"approveban\" (target: player, length: duration) {\n\tperm: \"banwave.approve\", immunity: true;\n"
					+ "\tlet key = \"queue_\" + target.id;\n\tlet reason = kv.get(key);\n\tif (reason != \"\") {\n\t\tkv.set(\"pending_\" + caller.id, key);\n\t\tbans.ban(target, length, reason);\n\t} else {\n\t\tprint(\"No queued ban for \" + target.name);\n\t}\n}\n\n"
					+ "// Keep the queue entry if the host denies the action.\n"
					+ "on(\"command.after\") (name, caller, outcome) {\n\tif (name == \"approveban\") {\n\t\tlet pending = \"pending_\" + caller.id;\n"
					+ "\t\tlet key = kv.get(pending);\n\t\tif (key != \"\") {\n\t\t\tif (outcome == \"success\") { kv.delete(key); }\n\t\t\tkv.delete(pending);\n\t\t}\n\t}\n}\n\n"
					+ "command \"unqueueban\" (target: player) {\n\tperm: \"banwave.approve\", immunity: true;\n\tkv.delete(\"queue_\" + target.id);\n}\n";
			case "helloguard":
				return "// Save the Basic Command template first. It provides /hello.\n"
					+ "module \"helloguard\" {\n\ttitle: \"Welcome Guard\",\n\tauthor: \"Server staff\", requires: \"hello\",\n"
					+ "\tdescription: \"Pause /hello and log command outcomes.\"\n}\n\n"
					+ "settings {\n\tpaused: bool = false @label(\"Pause welcomes\")\n}\n\n"
					+ "on(\"command.before\", priority: 10) (name, caller) {\n\tif (name == \"hello\" && settings.paused) {\n\t\tevent.cancel();\n\t}\n}\n\n"
					+ "on(\"command.after\") (name, caller, outcome) {\n\tif (name == \"hello\") {\n\t\tprint(outcome);\n\t}\n}\n";
			case "pickdemo":
				return Header( id, "Picker Examples", "Select local assets, sounds, visible players or custom groups." )
					+ "settings { sounds:string=\"\"; picks:string=\"\"; models:string=\"\" }\nui.page(\"Picker Examples\");\n"
					+ "ui.asset_picker(\"Blocked Models\", \"models\", \"models\");\n"
					+ "ui.asset_picker(\"Sounds\", blockedItems:\"sounds\", allowManualId:false,\n"
					+ "\titems:[{id:\"bell\",label:\"Bell\",subtitle:\"Door chime\",icon:\"notifications\",tags:[\"ring\"]},\n"
					+ "\t       {id:\"siren\",label:\"Siren\",badge:\"Locked\",disabled:true}]);\n"
					+ "ui.asset_picker(\"Recipients\", blockedItems:\"picks\", getItems:\"recipients\", filterItem:\"visible\",\n"
					+ "\ttabs:[{id:\"all\",label:\"Everyone\"},{id:\"online\",label:\"Online\"},{id:\"picked\",label:\"Selected\"}], extendTabs:false,\n"
					+ "\taddLabel:\"Select\",removeLabel:\"Remove\",selectedLabel:\"Selected\",accent:\"success\",\n"
					+ "\tallowManualId:true,manualIdPlaceholder:\"Enter a group key\",validateManualId:\"valid\",formatManualItem:\"group\");\nui.end();\n\n"
					+ "picker.getItems \"recipients\"(query,tab,context) {\n"
					+ "\tlet rows = [{id:\"team\",label:\"Whole team\",subtitle:context.key,icon:\"groups\",category:\"group\",tags:[\"crew\"],badge:\"Group\",meta:{kind:\"group\"}},\n"
					+ "\t            {id:\"private\",label:\"Private group\",icon:\"lock\",disabled:true}];\n"
					+ "\tlet count = people.count();\n\tlet i = 0;\n\twhile i < count && i < 30 {\n\t\tlet p = people.at(i);\n"
					+ "\t\trows = [rows,{id:p.id,label:p.name,subtitle:p.rank,icon:\"person\",category:\"online\",meta:{kind:\"person\"}}];\n"
					+ "\t\ti = i + 1;\n\t}\n\treturn rows;\n}\n"
					+ "picker.filterItem \"visible\"(item,query,tab,selected) {\n"
					+ "\tif tab == \"online\" && item.meta.kind != \"person\" { return false; }\n"
					+ "\tif tab == \"picked\" && !picker.contains(selected,item.id) { return false; }\n"
					+ "\treturn picker.contains(item.tags,query) || text.contains(text.lower(item.label + \" \" + item.id),text.lower(query));\n}\n"
					+ "picker.validateManualId \"valid\"(raw) {\n\treturn {ok:text.validKey(raw),error:\"Enter a lowercase group key.\"};\n}\n"
					+ "picker.formatManualItem \"group\"(raw) {\n\treturn {id:raw,label:\"Group: \" + text.slice(raw,0,100),icon:\"groups\",badge:\"Custom\",meta:{kind:\"group\"}};\n}\n";
			case "roster":
				return Header( id, "Custom Scoreboard", "Show player ranks and connection quality." )
					+ "ui.scoreboard(\"{server}\", columns: \"avatar,name,rank,ping\",\n\taccent: \"#91c9ff\", density: \"compact\", sort: \"rank\", width: 680);\n"
					+ "ui.layoutPreset(\"{server}\", preset: \"Original\", theme: \"native\");\n"
					+ "ui.page(\"Scoreboard\", \"grid\", perm: \"" + id + ".manage\");\n\tui.layoutEditor(perm: \"" + id + ".manage\");\nui.end();\n";
			case "mychat":
				return Header( id, "Custom Chatbox", "Rank colors, a staff channel and an adjustable fade." )
					+ "settings {\n\tbadge: enum(\"accent\", \"info\", \"ok\", \"warn\") = \"accent\" @label(\"Rank color\")\n\tfade: int = 8 @label(\"Fade after seconds\") @range(2, 30)\n}\n\n"
					+ "chat.channel(\"admin\", prefix: \"@\", perm: \"mychat.admin\", color: settings.badge);\n"
					+ "ui.chatbox(anchor: \"bottom-left\", width: 420, maxHeight: 300,\n\tbackground: \"matte\", border: settings.badge, fade: settings.fade,\n"
					+ "\ttabs: \"All,Admin\", avatar: true, switcher: true, counter: true);\n\n"
					+ "on(\"chat.send\", priority: 10) (msg) {\n\tmsg.setSegments([chat.badge(msg.sender.rank, color: settings.badge),\n\t\tmsg.segments]);\n}\n";
			case "composer":
				return Header( id, "Split-Pane Rich Editor", "Edit a notice and see the formatted result alongside it." )
					+ "ui.overlay(\"composer\", \"Compose notice\", size: \"lg\");\n\tui.splitPane();\n"
					+ "\t\tui.richTextEditor(\"# Welcome\", bind: \"body\");\n\t\tui.richText(\"# Welcome\", bind: \"body\");\n\tui.end();\nui.end();\n";
			case "handbook":
				return Header( id, "Tabbed Overlay", "Welcome players with rules and support information." )
					+ "ui.overlay(\"handbook\", \"Server handbook\", size: \"md\", acceptDelay: 5);\n\tui.tabs([\"Rules\", \"Support\"]);\n"
					+ "\t\tui.richText(\"## Be respectful\\n- No griefing\\n- Ask before building on another plot\");\n"
					+ "\t\tui.richText(\"## Need help?\\nOpen a report to reach **staff**.\");\n\tui.end();\nui.end();\n";
			case "website":
				return "module \"website\" {\n\ttitle: \"HTML and Web Pages\",\n\tauthor: \"Server staff\",\n\tpermissions: [\"ui.web_view\"]\n}\n\n"
					+ "ui.page(\"Community\");\n"
					+ "\tui.html(\"<h2>Community hub</h2><p>Find <strong>maps</strong> and <a href='https://sbox.game'>games</a>.</p>\");\n"
					+ "\tui.webView(\"https://sbox.game\", fallbackTitle: \"Community site\",\n\t\tfallbackText: \"Copy the address if the site is unavailable.\");\nui.end();\n\n"
					+ "command \"community\"() {\n\tperm: \"website.community\";\n\tpages.begin(\"Community\", 0);\n"
					+ "\tui.web_view(\"https://sbox.game\", \"## Community hub\\nVisit sbox.game for maps and games.\");\n\tpages.show();\n}\n";
		}
		throw new Exception( "Unknown sBreen template." );
	}
}
