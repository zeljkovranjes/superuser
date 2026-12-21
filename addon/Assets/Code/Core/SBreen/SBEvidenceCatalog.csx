/// <summary>Module-local incident journals, host gameplay recordings and staff notifications.</summary>
public static class SBEvidenceCatalog
{
	public static bool Uses( string name ) => name.StartsWith( "evidence." ) || name.StartsWith( "replay." )
		|| name == "events.evidence.message" || name == "presets.current";

	public static void Load()
	{
		SBCatalog.Add( "evidence.present", "title:string columns:string rows:string", "bool", "command", "Send a private sortable table only to the authorized audit reader invoking this command. Pack up to 8 headers with text.pack and up to 32 rows of equally many packed values, 4096 characters total." );
		SBCatalog.Event( "evidence.message", "sender:player topic:string value:int", "A rate-limited client signal to this module. Sender is authenticated; topic and value are untrusted. No command authority." );
		SBCatalog.Add( "evidence.post", "topic:string value:int", "bool", "command", "Post as the caller to this module's evidence.message queue. Use a lowercase key and a signed 16-bit value." );
		SBCatalog.Add( "evidence.dropped", "", "int", "any", "Messages refused by this module's inbox since load, excluding invalid packets." );
		SBCatalog.Add( "evidence.alert", "permission:string text:string id?:string subtitle?:string", "bool", "any", "Notify online staff holding a literal local permission when global chat alerts are on. Uses the message quota. Pass the latest evidence.append result directly and a subtitle (up to 48 characters) to record it on that entry only when staff were notified." );
		SBCatalog.Add( "evidence.problem", "permission:string key:string severity:string title:string details:string", "bool", "any", "Set an amber or red Home notice for a literal local permission. The key is local to this module." );
		SBCatalog.Add( "evidence.clear", "key:string", "bool", "any", "Clear this module's Home notice. Unloading also clears notices." );
		SBCatalog.Add( "evidence.append", "target:player category:string summary:string details?:string clip?:bool radius?:number", "string", "any", "Journal an observation of a visible player. Returns a local entry ID or empty on failure. Optionally attach a gameplay clip from running tracks, never a screenshot." );
		SBCatalog.Add( "evidence.count", "category?:string target?:string since?:int search?:string", "int", "command", "Count matching visible entries. Empty fields mean all. Target is an ID, since is UTC seconds. Requires staff and audit access." );
		SBCatalog.Add( "evidence.find", "index:int category?:string target?:string since?:int search?:string", "string", "command", "Newest-first entry ID at a zero-based offset, empty on miss. Same filters and access as evidence.count." );
		SBCatalog.Add( "evidence.field", "id:string field:string", "string", "command", "Staff with audit access: category, target, name, at, summary, details, actor, status, note, reviewer, clip, screenshot or banned. Screenshot status and ban presence require their own permissions." );
		SBCatalog.Add( "evidence.review", "id:string status:string note:string", "bool", "command", "Review a local entry as staff with audit access. Use a lowercase status key and up to 160 characters of plain text." );
		SBCatalog.Add( "evidence.remove", "id:string", "bool", "command", "Remove a local entry and its gameplay clip as an authorized staff member. Does not delete screenshots or audit history." );
		SBCatalog.Add( "evidence.linkBan", "id:string", "bool", "command", "Associate an existing active ban on this subject with this local entry. Requires ban access. Never creates a ban or returns ledger data." );
		SBCatalog.Add( "evidence.screenshot", "target:player id:string reason:string", "void", "command", "Request a screenshot for a matching local entry after the command succeeds. Requires an explicit player, immunity, staff, audit and screenshot access." );
		SBCatalog.Add( "evidence.openShot", "id:string", "bool", "command", "Open this entry's screenshot in the caller's native viewer. No image or screenshot identifier enters the VM." );
		SBCatalog.Add( "evidence.discard", "id:string", "bool", "command", "Discard this entry's screenshot as its taker or owner. Permissions and target immunity are rechecked." );
		SBCatalog.Add( "replay.record", "target:player enabled:bool", "bool", "any", "Start or release a rolling ten-second gameplay track. Never includes vanished players, hosts, or desktop images. Stops on leave, gate closure or unload." );
		SBCatalog.Add( "replay.frames", "target:player", "int", "any", "Recent movement frames in this module's live track, zero when absent." );
		SBCatalog.Add( "replay.trace", "target:player start:string end:string hit:bool", "bool", "any", "Record a shot or impact on an existing track using two valid points." );
		SBCatalog.Add( "replay.marker", "target:player label:string", "bool", "any", "Place a short timeline marker on an existing gameplay track." );
		SBCatalog.Add( "replay.wound", "target:player source:player", "bool", "any", "Record a damage participant on a live track for synchronized replay." );
		SBCatalog.Add( "replay.death", "target:player", "bool", "any", "Sample the current body one last time with a death marker, before it is removed." );
		SBCatalog.Add( "replay.save", "target:player id:string radius?:number", "bool", "command", "Attach a snapshot to a matching entry. Requires an explicit player, immunity and staff audit access. Include tracked damage participants and optional nearby observers." );
		SBCatalog.Add( "replay.open", "id:string", "bool", "command", "Open this entry's recording on the caller's current map with staff and audit permission. No raw recording enters the VM." );
		SBCatalog.Add( "replay.delete", "id:string", "bool", "command", "Remove only this entry's recording. Review notes remain." );
		SBCatalog.Add( "presets.current", "group?:string", "string", "command", "Current preset of this module, optionally restricted to a settings group. Empty for custom or no access." );
		SBCatalog.Add( "presets.save", "name:string", "void", "command", "Save this module's settings under a name through the caller's native preset command." );
		SBCatalog.Add( "presets.load", "name:string group?:string", "void", "command", "Load a saved or declared preset of this module through the caller's native command. Use previous for Undo." );
	}
}
