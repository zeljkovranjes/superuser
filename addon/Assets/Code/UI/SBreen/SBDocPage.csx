/// <summary>Reference pages use the compiler's actual parameter slots and Studio's compiled starter sources.</summary>
public sealed class SBDocPage
{
	public string Group;
	public string Title;
	public string Notes;
	public string Example;
	public string Keywords;
	public SBSpec Spec;
	static readonly SBChatLayout ChatDefaults = new SBChatLayout( new SBView() );
	static readonly JsonObject LayoutDefaults = DefaultLayout();

	static JsonObject DefaultLayout()
	{
		var view = new SBView { Kind = "ui.scoreboard" };
		view.Args["title"] = "{server}";
		return SBScoreboardLayout.Build( view ).Export();
	}

	SBDocPage( string group, string title, string notes, string example, SBSpec spec )
	{
		Group = group;
		Title = title;
		Notes = notes;
		Example = example;
		Spec = spec;
		Keywords = (title + " " + group + " " + notes + " " + (spec is null ? example : spec.Signature)).ToLowerInvariant();
	}

	static void Platform( List<SBDocPage> pages )
	{
		var group = "Building modules";
		pages.Add( new SBDocPage( group, "Data fields", "Player and server fields persist across module releases. Removing a field keeps its value; changing its type resets it to the new default. Declare up to 32 fields per scope. Values are int, number, bool or string (512 characters). Fields are private unless marked @sync. Audiences: owner, staff, everyone, none or perm:module.key. A withheld client value reads as zero, false or empty text.",
			"module \"visits\" {}\ndata player { count:int = 0 @sync(\"owner\") }\non(\"join\")(p) { data.add(p,\"count\",1) }\ngui.surface(\"visits\",layer:\"hud\",anchor:\"top\")\non(\"gui.render\")(s) { gui.text(sync.get(\"count\")) }", null ) );
		pages.Add( new SBDocPage( group, "Tables", "Each module owns up to 16 tables with 32 columns and 2048 rows each. Insert creates a new positive ID; find and next return zero on a miss. Use @index for frequent equality searches. Table and column names must be quoted literals.",
			"module \"property\" {}\ntable \"houses\" { owner:string @index price:int }\non(\"join\")(p) {\n    if db.find(\"houses\",\"owner\",p.id) == 0 {\n        let id = db.insert(\"houses\");\n        db.set(\"houses\",id,\"owner\",p.id);\n        db.set(\"houses\",id,\"price\",250);\n    }\n}", null ) );
		pages.Add( new SBDocPage( group, "Module calls", "Offer a literal topic with exports.answer in exports.request or exports.requestFor. Callers use exports.call or exports.callFor with a pinned module and topic, for example exports.call(\"prices@1.0.0+/today\", \"\"). The provider has no caller authority. Replies are text, up to 1024 characters; an unanswered request returns empty text.",
			"module \"prices\" {}\ndata server { amount:int = 10 }\non(\"exports.request\")(sender,topic,input) {\n    if topic == \"today\" { exports.answer(\"today\",text.string(data.server(\"amount\"))) }\n}", null ) );
		pages.Add( new SBDocPage( group, "Free-form HUD", "Use ui.* for themed admin pages and gui.* for independent surfaces. Declare surfaces outside admin containers. The server sends client handlers, not command bodies. Request up to 30 frames per second, or omit fps to redraw only on change. Server owners control overrides.",
			Starter( "HUD" ), null ) );
		pages.Add( new SBDocPage( group, "Custom chatbox", "Display approved messages from gui.chat. Send only the focused entry's submitted text inside gui.submit. This minimal chatbox displays the last line; server chat policy still applies.", Starter( "chatbox" ), null ) );
		pages.Add( new SBDocPage( group, "Key-bound panel", "Choose an unreserved default key. Players can change or disable it. Escape gives the cursor back. Bind and surface IDs are local to the module.", Starter( "keybind" ), null ) );
		pages.Add( new SBDocPage( group, "Nametag", "Attach a nameplate to a real player handle. A tag expires after 60 seconds in this example. The timer renews it every 30 seconds for up to 32 players. The server decides who may see it. Use gui.subject to read the current subject before drawing the plate.", Starter( "nametag" ), null ) );
		pages.Add( new SBDocPage( group, "C menu entry", "Add a command to the game context menu. Use the local command name, not a console line. The dispatcher checks permissions again when the command runs.", Starter( "C menu entry" ), null ) );
	}

	static string Starter( string key ) => "module \"samplekit\" {}\n" + new SBStudioSnippet( SBStudioSnippet.Template( key, "samplekit" ), "" ).Text;

	public static List<SBDocPage> All()
	{
		var pages = new List<SBDocPage>();
		pages.Add( new SBDocPage( "Quickstart", "Performance profiler", "Use Frame watch from Templates. Grant perfwatch.inspect or perfwatch.freeze to trusted staff. All actions require admin.performance.view; freeze also checks admin.performance.act, rank immunity and recorded player spawns. Only a player command with immunity: true or a single string command for a cluster centre, model path or module ID may be registered. Up to eight offers per module, labels up to 24 characters. A cluster command may call profiler.freeze(position) only for the staff selection that launched it.\n\nRead a sample with profiler.read(field, back). Zero is latest, 899 is oldest, -1 means unavailable. Frame time covers active scene work. Interval includes sleep. Scene is variable updates only. Owner and scene counts require a recent survey. Fields: " + string.Join( ", ", SUPerfWindow.Fields ) + ".\n\nUse profiler.metric(key, value) for up to four signed gauges, lowercase keys up to 24 characters, absolute values up to one billion. They are sampled once a second for charts, HUD and reports. Read your own gauge by key. Each module has 120 reads and 16 writes per second. profiler.detail(field, back) returns cause, owner, cluster, model or module from up to 48 captures, or empty text. Counts come from a nearby survey, not an exact snapshot of every object.\n\nUse profiler.threshold(key, value) for spikeMs (1–60000), warningPct (up to 1000) and alerts (1 on); zero disables each. Set scanSec (1–60), clusterSize (2–128), fastSpeed (1–100000) or cooldownSec (5–3600). profiler.alert(text) sets an 80-character prefix. The last active rule in load order wins. Stopping releases all rules, gauges and actions. Spike and health handlers run after sampling.", SBStudioTemplates.Source( "perfwatch" ), null ) );
		pages.Add( new SBDocPage( "Quickstart", "First command", "Open Studio and choose Player Action from Templates. This example adds a reminder setting, a command and a profile action. Grant playercare.remind to the staff rank that should use it.\n\nStart with main.sbreen. The compiler appends up to fifteen more .sbreen files in filename order. The project, including separators, must fit in 96 KiB of UTF-8. Use up to 128 UI declarations.", SBStudioTemplates.Source( "playercare" ), null ) );
		pages.Add( new SBDocPage( "Quickstart", "Edit and reload", "Preview shows the last valid draft. Check diagnostics before saving. Select an error to jump to its file and line.\n\nCtrl+Space opens suggestions. In quotes, type to filter known names or click the search button to browse the running game. Pick an event to insert its arguments. Tab and Shift+Tab move between snippet fields. Ctrl+F finds text. Ctrl+H replaces. Ctrl+Z undoes an edit. Ctrl+Shift+Z redoes it.\n\nCtrl+S saves and reloads. Ctrl+R also reloads from the editor, not from disk. The first save installs the draft on this server. For an existing local module, Studio saves valid edits after one second of inactivity. Changing the module ID requires a manual save. An invalid edit does not replace the running code. Publishing is separate.", "", null ) );
		pages.Add( new SBDocPage( "Language", "Module and settings", "Use one module declaration with a lowercase, non-reserved ID (up to 48 characters). Optional fields: title (defaults to the ID), version (1.0.0), author, description, enabled (true), sidebar (true), requires (comma-separated IDs). Versions have three decimal parts, each 0 to 999999, without leading zeros.\n\nDeclare up to 64 settings. Types: bool, int, number, string, enum(\"a\", \"b\"). Set a default with =. Add @label, @description, @group or a numeric @range(min, max). Read settings.key inside a handler.", SBStudioTemplates.Source( "hello" ), null ) );
		pages.Add( new SBDocPage( "Language", "Sidebar visibility", "Set sidebar: false to hide this module's shortcut, standalone pages and windows. Settings, Installed, commands and player actions still work. Studio previews still show the pages. Omit sidebar or set it to true to show the module again.", "module \"myrules\" { sidebar: false }\nsettings { limit: int = 10 }", null ) );
		pages.Add( new SBDocPage( "Language", "Command arguments", "Write command followed by a quoted name, typed parameters and a body. Declare a local name, such as heal. In module clinic, use /clinic.heal. The shortcut /heal works only while unique and never overrides a core command or alias. Use the local name in UI declarations. Command hooks receive the full name. Put perm: first. Use a literal permission starting with the module ID and a period. description and immunity are optional. immunity defaults to false. Host action checks still apply. Callers with an action's permission can use health, armor, god mode, slay, respawn, teleport, movement and prop actions on themselves, unless the command sets immunity: true. They can't kick, warn, gag, freeze or jail themselves, or undo that.\n\nTypes: player, duration, map, int, number, bool, string and enum. Put required arguments first. Use reason: string? for an optional value or amount: int = 10 for a default. Player arguments cannot have literal defaults.\n\nUse caller for the player running the command. Read name, id (Steam ID text) or rank from a player. For UI actions the first argument must be a player.", SBStudioTemplates.Source( "banwave" ), null ) );
		pages.Add( new SBDocPage( "Language", "Expressions and loops", "Use let for a local; = and += preserve its type. Conditions take a bool. Use if, else if, else, while and return. A for range evaluates its integer bounds once and stops before the end. break exits the nearest loop; continue skips to its next pass. Comments start with // or use /* ... */.\n\nDeclare up to eight local fn helpers directly inside a handler, before use. Pass values explicitly; no closures, recursion or side effects. Finish with return. All calls share the handler budget.\n\nOperators, lowest precedence first: ||, &&, == !=, < <= > >=, + -, * / %, then unary ! and -. Interpolate scalar expressions in text arguments. Write {{ or }} for literal braces.", "module \"arrivals\" {}\non(\"join\")(p) {\n    fn doubleIt(n:int):int { return n + n }\n    let sum = 0;\n    for i in 0..5 {\n        if i == 1 { continue } else if i == 4 { break }\n        sum += i;\n    }\n    print($\"{p.name}: {doubleIt(sum)}\");\n}", null ) );
		pages.Add( new SBDocPage( "Language", "Events and priority", "Use on with a literal event name. Give each argument a local name in the order shown. Type annotations are optional. Priority defaults to 0. Higher values run first, from 1000 to -1000. Event handlers cannot run command-only actions.\n\ncommand.before and command.after receive the canonical command name, not the raw arguments. Use event.cancel() only in a cancellable handler.", SBStudioTemplates.Source( "helloguard" ), null ) );
		Platform( pages );
		var signatures = SBCompiler.Signatures();
		pages.Add( new SBDocPage( "Language", "Ownership and event rules", "Use props.configure to subscribe to ownership and physics work. The host runs it again after settings change. @advanced(true) hides an option under advanced settings.\n\nIn a decision event, rule.deny stops the action. A script cannot bypass rank immunity or overrule another script. rule.matches reads your own list using the actor's rank. Match modes: path, prefab, exact, tool and exempt. Only exempt compares exact tool classes without wildcards.\n\nUse rule.admit in props.tool or props.batch. Limits apply per player and per module. Requested and created objects have separate counters. Higher priority runs first. Check exemptions and size before charging for a batch.",
			"module \"buildlimit\" {}\nsettings { batch: int = 16 @range(1, 64); }\non(\"props.batch\")(count) {\n    if count > settings.batch { rule.deny(\"Paste fewer objects.\"); }\n}", null ) );
		foreach ( var group in new List<string> { "Events", "Host API", "UI & Chatbox" } )
		{
			if ( group == "UI & Chatbox" )
			{
				pages.Add( new SBDocPage( group, "Spatial editor HUD", "Declare a spatial collection. Its managing client runs one callback per editor event. Only editor, math and text calls are available. HUD handlers share 8192 characters. Closing the editor discards all local values.\n\nUse editor.open for bindings. Available keys: B G H I J K L M N P U X Z and Tab. Rebind a default before reusing its key. Shortcuts run only while editing in the world. Use editor.shortcut for custom actions. Enter closes an open polygon before saving. Escape and Noclip always stay with the host.",
					"module \"bounds\" {}\nui.collection(\"plots\",\"Plot\",\"Rules\",spatial:true,perm:\"bounds.edit\"); ui.end();\non(\"editor.open\")() { editor.bind(\"reset\",\"h\"); }\non(\"editor.shortcut\")(action) { if action == \"reset\" { editor.setSnap(16); } }\non(\"editor.render\")() {\n    editor.strip(\"top\"); editor.label(editor.name());\n    editor.label(editor.count() + \" points\");\n    editor.strip(\"bottom\"); editor.key(\"reset\",\"Snap 16u\");\n}", null ) );
				pages.Add( new SBDocPage( group, "Panel extensions", "Use ui.tab on logs, ranks, bans, reports or players. ui.home adds a widget. ui.profileTab adds content to player profiles. These controls cannot replace built-in tabs. Duplicate labels get a number, not a new command ID.\n\nA context action opens your command with the row ID: audit entry, rank, punishment, report or Steam ID. For online players you can use a player argument instead. Profile buttons follow the same rule. Further inputs bind by argument name. The host checks permissions and immunity when the command runs.",
					"module \"desk\" {}\ncommand \"review\"(id:string) { perm:\"desk.review\"; print(id) }\nui.contextAction(\"reports\", \"Review\", \"review\");\nui.profileTab(\"History\", perm:\"desk.review\");\nui.button(\"Review player\", \"review\"); ui.end();", null ) );
				pages.Add( new SBDocPage( group, "Extend another module", "A page or tab can expose a named slot. Select that slot in ui.tab. A version such as 1.0.0+ accepts that release or a newer 1.x release; omit + to pin the exact version. For example, ui.tab(\"metrics@1.0.0/panels\", \"Breakdown\"); ui.stat(\"Mode\", \"Live\"); ui.end(); If the version or slot is missing, the extension cannot start. No slot gives access to its parent's controls or permissions. For behavior, use hooks.emit, hooks.read and on(\"hook:metrics@1.0.0/sample\").",
					"module \"metrics\" {}\nui.page(\"Performance\");\nui.slot(\"panels\");\nui.end();", null ) );
				pages.Add( new SBDocPage( group, "Use another module's player labels", "Pass label: to bind the tag before each player's name. Pick an exact version or a compatible range such as 1.0.0+ in Studio. Without label:, both layouts use the active default tag, if one exists. Default game chat keeps its own input.\n\nUse hooks.player(reference, player) to query editable source for that player. Unlike hooks.read, it never returns another sender's last signal. A missing query or version prevents startup. Keep chat content in msg.segments: never treat a player's message or name as style source.",
					"module \"taggedroster\" {}\nui.scoreboard(\"Players\", label:\"prefixes@1.0.0/tag\");\nui.chatbox(label:\"prefixes@1.0.0/tag\");\non(\"join\")(p) {\n    let source = hooks.player(\"prefixes@1.0.0/tag\", p);\n    print(source);\n}", null ) );
				pages.Add( new SBDocPage( group, "Create a player label", "The host queries label.resolve without caller authority. Look up the subject's current rank, then return a named source with label.show. ui.playerTag makes it the default. Plain letters follow the current rank color. Try [wave]Guide[/], [color=rank]Guide[/] or [gradient:#ff6161:#ffd651 speed=1]VIP[/]. Escape [ as [[ and ^ as ^^ for literal text.\n\nFor an editor, bind ui.assignments to one local style command with three required strings and the same permission. Check styles.mayAssign for player IDs. Saving an empty string removes the assignment. The source limit is 512 characters; display is limited to 64 glyphs.",
					"module \"teamlabels\" {}\non(\"label.resolve\")(p) {\n    let s = styles.get(\"rank\", p.rank);\n    if s == \"\" { s = p.rank; }\n    label.show(\"team\", s);\n}\nui.playerTag(\"team\");", null ) );
				pages.Add( new SBDocPage( group, "Custom log events", "logs.record appends a searchable Audit row, not a change to an existing entry. The host labels the source, actor and time. The key must be a lowercase ID up to 32 characters. Details are limited to 440 characters. Do not log private messages or credentials. The call returns false after 12 entries in 5 seconds or if the write fails.",
					"module \"arrival\" {}\non(\"join\")(p) { logs.record(\"welcome\", p.name, p) }\nui.tab(\"logs\", \"Arrivals\");\nui.richText(\"Search Audit for event.arrival.welcome.\"); ui.end();", null ) );
				pages.Add( new SBDocPage( group, "Page layout", "Declare controls at the top level. Open a layout container and call ui.end() to close it. Nest up to eight levels. Use literal permission and command names. Buttons can run only this module's commands. Bind fields to their argument names. The host controls typography, contrast and tint. No HTML, CSS or script injection.", SBStudioTemplates.Source( "handbook" ), null ) );
				pages.Add( new SBDocPage( group, "Chat delivery", "In chat.send, read msg.sender, msg.text, msg.channel and msg.segments. Preserve earlier formatting by including msg.segments. The chat log keeps the original text even when delivery is cancelled. Players with chatbox.color can start a line with #RRGGBB and a space. Other typed markup stays plain text.\n\nUse 1 to 32 segments. A gradient accepts up to 128 characters. The server owner selects the active provider. Disabling it restores default chat.", SBStudioTemplates.Source( "chatfilter" ), null ) );
			}
			foreach ( var sig in signatures )
			{
				var paren = sig.IndexOf( '(' );
				if ( paren < 0 ) continue;
				var name = sig.StartsWith( "on(\"" ) ? sig.Split( '"' )[1] : sig.Substring( 0, paren );
				var spec = SBCatalog.Find( name );
				if ( spec is null ) continue;
				var section = spec.Context == "event" ? "Events" : spec.Context == "view" || spec.Context == "picker" || name.StartsWith( "chat." ) || name.StartsWith( "msg." ) ? "UI & Chatbox" : "Host API";
				if ( section != group ) continue;
				var example = name == "ui.chatbox" ? "mychat" : name == "ui.scoreboard" || name == "ui.layoutPreset" || name == "ui.layoutEditor" ? "roster" : name == "ui.webView" || name == "ui.html" ? "website" : name == "ui.richTextEditor" ? "composer" : "";
				pages.Add( new SBDocPage( group, name, sig.Substring( sig.IndexOf( " - " ) + 3 ), example == "" ? "" : SBStudioTemplates.Source( example ), spec ) );
			}
		}
		pages.Add( new SBDocPage( "UI & Chatbox", "Roster layouts", "Use theme: native to follow the game, sandbox for the Sandbox replica or custom for your visual settings. Choose columns in display order: " + string.Join( ", ", SBScoreboardLayout.ColumnKeys() ) + ". Give a column a heading with kills:Frags. Use a local label.show export for custom, or leave it out. prefixes: auto uses the current player tag, falling back to role text and color. Use rank to skip tags, or plain to hide them.\n\nPut ui.layoutEditor directly inside a page with the same local perm:. Saving a preset does not change the public layout. Apply publishes it. Use up to eight read-only examples and twelve saved presets. Setting enabled to false hands control back to the game. Set allowEffects or allowMarkup to false to disable particles or templates without losing edits.",
			"module \"standings\" {}\non(\"label.resolve\")(p:player) { label.show(\"visits\", text.string(people.sessions(p))); }\nui.scoreboard(\"{server}\", columns:\"avatar,name,custom:Visits,ping\", custom:\"visits\", mode:\"tap\", cursor:\"smart\", search:true);\nui.page(\"Standings\", \"grid\", perm:\"standings.manage\");\nui.layoutEditor(perm:\"standings.manage\");\nui.end();", null ) );
		pages.Add( new SBDocPage( "UI & Chatbox", "HTML and CSS layouts", "Use ui.markup for a static panel. Scoreboard templates need one root and one <rows> containing a single row container. Use {{title}}, {{server}}, {{map}}, {{count}} and {{max}} outside rows, and {{name}}, {{rank}}, {{custom}} or {{ping}} inside. A slot inserts a trusted control. The columns slot outside rows makes the sort bar; inside it follows visual column order and replaces all other row slots. Use individual slots instead to position the avatar, prefix, name and actions yourself.\n\nStyle tags and .classes locally. Use flex layout, pixel spacing, typography, colors and gradients. No scripts, URLs, browser events or global selectors. Keep HTML and CSS under 4,096 characters each in the editor and each script literal within 2,048.",
			"module \"teams\" {}\nui.scoreboard(\"{server}\", html:\"<main><slot name='header'/><slot name='columns'/><rows><div><slot name='columns'/></div></rows></main>\", css:\"main { gap: 8px; } div { min-height: 40px; }\");", null ) );
		pages.Add( new SBDocPage( "Sandbox & Registry", "Execution limits", "Each handler has 5,000 steps, 128 host calls and a 64 KiB VM accounting budget. A string holds up to 4,096 characters. Collections hold up to 32 items. Budget exhaustion stops the handler and can stop the module. Callbacks such as gui.message, ui.query, hooks.request, http.response and exports.request isolate the failure. Deeply nested loops and calls also share a runtime stack limit; split complex expressions and keep loops shallow. Check the error in Installed.\n\nUse at most 16 pending timers per module, from 0.25 to 86,400 seconds each. Module storage accepts up to 128 keys (48 characters each), with up to 1,024 characters per value.\n\nNo eval, dynamic API lookup, direct files, unrestricted HTTP, console commands or rank changes. The host enforces caller permissions and immunity and logs moderation and world changes. Hardcoded Steam IDs are rejected.", "", null ) );
		pages.Add( new SBDocPage( "Sandbox & Registry", "Document permissions", "Only the joining player or command caller sees pages.show(). Use one document per tab. Close and Esc always work. A link requires a trusted HTTPS host and a click to confirm. External pages start off. A player can choose to load a static copy without scripts, frames or remote images. The local page works without the relay.\n\nSet permissions: [\"http.read\"] for http.get or http.head. These read public static files through the registry relay, never a player's browser. Use a literal HTTPS URL up to 512 bytes, without a query, fragment or redirect. Only an owner can add hosts in Settings > Web access. Each module shares a limit of 12 requests per minute across document reads and HTTP. A callback has no caller privileges.",
			"module \"handout\" { permissions:[\"ui.web_view\"] }\non(\"join\")(player) {\n    pages.begin(\"Rules\", 0);\n    ui.web_view(\"https://example.com/rules\", \"# Play fair\");\n    pages.show();\n}", null ) );
			pages.Add( new SBDocPage( "UI & Chatbox", "Windows and asset lists", "ui.window opens a separate window. Width and height are in pixels. ui.assetList edits a string setting in this module through the server's settings permissions. Use models, entities, tools, weapons or inputs. Open the list browser to search by name or path and filter by All, In list or Not listed. Each tab shows a live count. Models can also search sbox.game. Add or remove items on their cards, or choose Add by ID and press Enter to add one ID or path. Your module decides what the list does.",
				"module \"catalog\" {}\nsettings { deny:string = \"\" @label(\"Blocked models\"); }\nui.window(\"denylist\", \"Model list\", width:640, height:460);\nui.assetList(\"deny\", \"models\");\nui.end();", null ) );
		pages.Add( new SBDocPage( "UI & Chatbox", "Rule lists and blocked assets", "Bind each control to one string setting in this module. Top-level declarations go in Settings. Inside a page or window they also appear there. Adjacent rule lists share one editor. Omit autocompleteSource for plain input, or use registered_tools to suggest classes from the host. Enter or Tab adds the selected tool. Reset restores the setting's default.\n\nassetSource accepts weapons, prefabs, entities, models, tools or inputs. Set allowManualId:false to hide manual entry. The host saves changes through set and reset. Optional onAdd, onRemove and onToggle name a local command taking one string (the ID). onReset and onClear take no arguments. After saving, the command opens for review. It runs only if the admin confirms and has permission.",
			"module \"rules\" {}\nsettings { tools:string = \"\"; deny:string = \"\"; }\nui.rule_list(\"tools\", \"Exempt Tools\", \"Skip tool limits.\", \"Add tool...\", autocompleteSource:\"registered_tools\", items:\"tools\");\nui.asset_picker(\"Blocked Weapons\", assetSource:\"weapons\", blockedItems:\"deny\");", null ) );
		pages.Add( new SBDocPage( "UI & Chatbox", "Custom asset pickers", "Bind blockedItems to a string setting in this module. Choose exactly one source: assetSource, items or getItems. Only IDs are saved. Provide up to 32 items with unique trimmed IDs (1–256 characters, no commas or semicolons) and labels (1–128). Optional fields: subtitle, thumbnail (a mounted PNG, JPG, WebP or VTex path, never a URL), icon (Material symbol), category, tags (up to eight strings), badge, disabled (bool) and meta (up to eight named strings). A missing image falls back to the icon, then the standard icon.\n\nSearch matches label, ID, subtitle and tags ignoring case. tabs replaces the defaults. With extendTabs:true it appends to all, blocked and allowed, up to six tabs total. Other tab IDs match category unless you supply filterItem. Use addLabel, removeLabel, selectedLabel and accent (neutral, success, error, info or warning) to customize selection.",
			"module \"sounds\" {}\nsettings { picks:string=\"\" }\nui.asset_picker(\"Sounds\", blockedItems:\"picks\", allowManualId:false,\n    items:[{id:\"bell\",label:\"Bell\",category:\"alerts\",tags:[\"ring\"],icon:\"notifications\"}],\n    tabs:[{id:\"alerts\",label:\"Alerts\"}],extendTabs:true);", null ) );
		pages.Add( new SBDocPage( "UI & Chatbox", "Live picker callbacks", "Open Templates → Custom Asset Pickers for this complete example. Declare named callbacks with the exact arguments shown. Finish each with return. Build a list with [rows, item]. The provider receives search text, a tab ID, context.key (the full setting key) and context.selected (the current ID set). It runs on the host per tab for live counts. Only getItems can read the visible roster via people.count(), people.at(i) and player fields. All callbacks allow text, math and picker.contains. No commands, files, URLs, other settings or writes.\n\nfilterItem replaces both tab and search matching. Use picker.contains for tags or selected IDs. Missing item.meta fields read as empty strings. Custom filters on installed assets send bounded batches of catalog IDs and labels to the host. Filtering is display logic, not authorization.\n\nManual entry defaults to on. validateManualId returns {ok:bool,error?:string}. formatManualItem returns a display record with the original ID. The host checks new IDs before saving, including full-list changes. Custom sources reject disabled IDs and, with allowManualId:false, unknown IDs. Built-in catalogs are local: hiding manual entry is a UI option there and a supplied validator applies to every new ID. Standard VM limits apply per callback plus a shared request budget.",
			SBStudioTemplates.Source( "pickdemo" ), null ) );
		pages.Add( new SBDocPage( "Sandbox & Registry", "Versions and pins", "Only the latest Superuser build can publish. Each new module ID needs Registry owner approval after it compiles. A pending submission is not public and cannot be replaced until review ends. If rejected, you can submit again. Updates to published IDs go live automatically after compiler and permission checks.\n\nRelease numbers start at 1.0.0. The registry keeps the same release for unchanged source and sets the minimum install build from the APIs you use. The version field is for local development. Set description and changelog in the module header (1024 characters each). Released files and source comments are public to registry readers.\n\nInstall pins a reviewed release by SHA-256. Subscribe follows newer compatible releases on this server. Changes to permissions, capabilities or dependencies can pause updates. Unsubscribe to keep the installed version. Choose Versions to inspect, compare or restore a compatible release. Verification identifies an author, not a code review.", "", null ) );
		pages.Add( new SBDocPage( "Sandbox & Registry", "Module storage", "A module can change only its own fields. Since 0.1.17, kv values survive updates and rollbacks under the same module ID. Use kv.previous(key, version) only to migrate data saved by earlier versions of Superuser. Check old values before writing with kv.set. Missing keys read as empty strings.", "", null ) );
		pages.Add( new SBDocPage( "Language", "Dependencies and hooks", "Complete a quoted addons.matches argument to select a mounted tool or weapon with its exact revision. addons.optional and addons.available never require installation, including on the author's server. They return false when the requested revision is absent. Games need the features used by the script, not a specific game name unless game.require is present.\n\nhooks.emit exports a named value. Choose a module@version/key reference inside hooks.read or a hook:module@version/key event in on. Use 1.0.0+ for this release or newer within major version 1, or omit + to pin exactly. This also applies to requires, labels and slots. A hook carries text, never command authority.", "", null ) );
		pages.Add( new SBDocPage( "Sandbox & Registry", "Ratings and analytics", "Each registry account has one vote and a separate favorite. Stars appear at 25 votes. The score is (positive + 50) / (votes + 100). Star levels change at 0.20, 0.40, 0.60 and 0.80. Totals and percentages use actual votes. Publisher analytics count distinct registry accounts, not game players. Dates use UTC.", "", null ) );
		pages.Add( new SBDocPage( "Sandbox & Registry", "Local edits", "Open an installed project in Studio. Unsubscribe first if it follows updates. Choose Edit locally, then change a file. The first valid save switches this server to a local project with the same ID and separate saved fields. It does not publish your changes. Remove the local project and reinstall its original release to use the registry copy again.", "", null ) );
		return pages;
	}

	public string Capability()
	{
		if ( Spec.Context == "event" ) return "events." + Title;
		if ( Title == "print" ) return "console.print";
		if ( Title == "hasPerm" ) return "permissions.read";
		if ( Title.StartsWith( "tag." ) ) return "tag:" + Title.Substring( 4 );
		if ( Title.StartsWith( "kv." ) ) return "storage.kv";
		if ( Title == "bans.ban" ) return "bans.create";
		if ( Title == "ui.webView" ) return "ui.webview";
		return Title == "ui.end" ? "" : Title;
	}

	public string DefaultFor( int slot )
	{
		if ( Spec.Required[slot] ) return "Required";
		var key = Spec.Keys[slot];
		if ( Title == "ui.chatbox" )
		{
			var layout = ChatDefaults;
			if ( key == "anchor" ) return "bottom-left";
			if ( key == "margin" ) return layout.Margin.ToString();
			if ( key == "width" ) return layout.Width.ToString();
			if ( key == "maxHeight" ) return layout.Height.ToString();
			if ( key == "background" ) return layout.Background;
			if ( key == "opacity" ) return layout.Opacity.ToString();
			if ( key == "radius" ) return layout.Radius.ToString();
			if ( key == "font" ) return layout.Font;
			if ( key == "fontSize" ) return layout.Size.ToString();
			if ( key == "lineSpacing" ) return layout.Spacing.ToString();
			if ( key == "fade" ) return layout.Fade.ToString();
			if ( key == "placeholder" ) return layout.Placeholder;
			if ( key == "tabs" || key == "avatar" || key == "accents" || key == "counter" || key == "switcher" ) return "true";
		}
		if ( Title == "ui.scoreboard" || Title == "ui.layoutPreset" )
		{
			if ( key == "enabled" || key == "allowEffects" || key == "allowMarkup" ) return "true";
			if ( key == "custom" || key == "label" || key == "perm" ) return "Unset";
			var value = LayoutDefaults[key].GetValue<string>();
			return value.Length == 0 ? "Unset" : value;
		}
		if ( key == "gap" ) return "8";
		if ( key == "ratio" ) return "0.5";
		if ( key == "size" ) return "md";
		if ( key == "acceptDelay" ) return "0";
		if ( key == "dismissible" ) return "true";
		if ( key == "style" && Title.StartsWith( "ui." ) ) return "secondary";
		if ( key == "icon" && Title.StartsWith( "ui." ) ) return "module";
		if ( key == "format" ) return "HH:mm";
		return Spec.Types[slot] == "bool" ? "false" : "Unset";
	}
}
