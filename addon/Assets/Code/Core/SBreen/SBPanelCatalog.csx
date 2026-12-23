/// <summary>Admin-only declarations. Actions always enter the ordinary command review flow.</summary>
public static class SBPanelCatalog
{
	public static void Load()
	{
		SBCatalog.View( "ui.table", "columns:list rows:rows title?:string @search?:bool @sort?:int @descending?:bool @bind?:string @actions?:string @bulk?:string @query?:string @inspect?:string @badge?:int @empty?:string @emptyIcon?:string @emptyHint?:string @filter?:string", "Sortable table, 20 rows/page, up to 200 rows and 16 columns. Use query: with on(\"ui.query\") for host rows, badge: for a tone column and inspect: for profile tabs. search:true adds filtering. sort is zero-based. bind receives the selected first cell or row ID. actions and bulk: up to four comma-separated Label:command pairs each. Bulk checks up to 32 IDs (512 characters)." );
		SBCatalog.View( "ui.chart", "label:string kind:string values:list labels?:list tone?:string", "Plot line or bar (1–32 numbers, ±1 billion), or donut (1–6 nonnegative slices, positive total). Use numbers or synced server.field / player.field names. Missing or invalid values show an empty state. One label per value." );
		SBCatalog.View( "ui.progress", "label:string value:number maximum?:number tone?:string @bind?:string", "Progress from zero to maximum (default 100, up to 1 billion). Optionally follow a local field; invalid or empty readings show no progress." );
		SBCatalog.View( "ui.live", "label:string field:string scope?:string @bind?:string", "Read a declared synced field in this module: server (default) or player (yourself). Unavailable values are blank. Optionally bind up to 512 characters locally." );
		var input = "label:string value?:string bind?:string";
		SBCatalog.View( "ui.date", input, "Edit a Gregorian YYYY-MM-DD date (years 0001–9999). Leave blank or supply a valid date; invalid edits block review." );
		SBCatalog.View( "ui.duration", input, "Enter a positive length with s, m, h, d, w or perm (up to 19 characters). Invalid edits block review." );
		SBCatalog.View( "ui.keyBind", input, "Capture one permitted key into a local field; Escape cancels. This never installs a shortcut or changes the menu key." );
		SBCatalog.View( "ui.playerPicker", "label:string bind:string", "Pick an online player from the permitted roster (eight suggestions). Binds their ID locally, blank if unselected. Review checks the target again." );
		SBCatalog.View( "ui.rankPicker", "label:string bind:string", "Pick a rank ID from the permitted Ranks list. Blank without access. Never grants a rank." );
		SBCatalog.View( "ui.tree", "label:string items:rows bind?:string", "Choose a local ID from up to 64 [id,label] or [id,label,parentId] rows. Parents precede children, eight levels at most." );
		SBCatalog.View( "ui.breadcrumbs", "items:list bind?:string", "Show a path of 1–8 distinct labels (48 characters each). Click to bind the chosen label. Starts at the last crumb." );
		SBCatalog.View( "ui.accordion", "title:string open?:bool", "Fold a group of controls, initially closed unless open:true. Close with ui.end(). Up to eight nested containers." );
		SBCatalog.View( "ui.when", "bind:string equals:scalar", "Show children while a local field matches this value (up to 512 characters). Close with ui.end(). Display only; use perm: for access control." );
		SBCatalog.View( "ui.validation", "bind:string message:string rule?:string value?:scalar", "Block review with a message (1–160 characters) when a visible rule fails. required (default), equals, notEqual, min or max. Give a value for every rule except required." );
		SBCatalog.View( "ui.confirm", "label:string command:string message:string", "Ask inline before opening a local command for review. Message: 1–160 characters. Cancel sends nothing." );
		SBCatalog.View( "ui.toast", "label:string message:string tone?:string", "Click to show a local, module-labelled notification (1–160 characters) for four seconds, six for warnings and errors." );
		SBCatalog.View( "ui.emptyState", "message:string", "Show a native empty state with 1–160 characters of plain text." );
	}
}
