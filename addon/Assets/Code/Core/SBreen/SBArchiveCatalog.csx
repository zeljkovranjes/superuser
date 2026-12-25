/// <summary>Immutable time ranges from module-private scalar rings. Only the requesting viewer receives the selected streams.</summary>
public static class SBArchiveCatalog
{
	public static bool Uses( string name ) => name.StartsWith( "archive." );
	public static bool Metadata( string name ) => name == "archive.title" || name == "archive.event" || name == "archive.target" || name == "archive.badge"
		|| name == "archive.start" || name == "archive.end" || name == "archive.created" || name == "archive.bytes";
	public static bool Preview( string name ) => Metadata( name ) || name == "archive.current" || name == "archive.cursor" || name == "archive.streams" || name == "archive.key"
		|| name == "archive.count" || name == "archive.index" || name == "archive.at" || name == "archive.time" || name == "archive.motion" || name == "archive.map";

	public static void Load()
	{
		SBCatalog.Add( "buffer.shift", "key:string", "string", "any", "Take the oldest sample, or empty if missing. Releases the key when drained." );
		SBCatalog.Add( "buffer.spatial", "pattern:string field:int", "bool", "any", "Before pushing, index a text.pack field containing a point. Up to 8 prefixes or single-* patterns, one field per matching key." );
		SBCatalog.Add( "buffer.near", "pattern:string field:int center:string radius:number since:number limit?:int until?:number", "string", "any", "Comma-separated keys with an indexed point in range in the inclusive time window. Use the same pattern and field as buffer.spatial. Excludes keys containing comma or *. First 1–96 (default 96), at most 4096 characters. Empty on miss or scan quota (262144 reserved slots, refills 524288/s)." );
		SBCatalog.Add( "archive.limit", "count:int days:int megabytes:int", "bool", "any", "Set this module's durable retention policy: 1–128 entries, 1–365 days and 1–64 MiB. Applies immediately, evicting oldest first. Required before the first save." );
		SBCatalog.Add( "archive.save", "title:string event:string target:string start:number end:number keys:string badge?:string group?:string fields?:string events?:string", "string", "any", "Commit an inclusive range of current samples. Comma-separated exact keys or up to 128 trailing-* prefixes; empty selects all. Title up to 160, related event ID up to 96 or empty, target Steam ID or empty, badge up to 64. For ui.records: group up to 48, fields packed with text.pack (8 values of 96 characters), events names a saved stream of packed labels and optional colors. Returns ID or empty on failure, no samples, over 512 streams or over 4 MiB." );
		SBCatalog.Add( "archive.size", "", "int", "command", "Visible saved ranges in this module. Requires staff, module permission and audit access." );
		SBCatalog.Add( "archive.id", "index:int", "string", "command", "Visible archive ID at zero-based offset, newest first. Empty on miss." );
		SBCatalog.Add( "archive.title", "id:string", "string", "command", "Title for a visible range. During preview, only the current range is visible." );
		SBCatalog.Add( "archive.event", "id:string", "string", "command", "Optional related event ID." );
		SBCatalog.Add( "archive.target", "id:string", "string", "command", "Optional subject Steam ID." );
		SBCatalog.Add( "archive.badge", "id:string", "string", "command", "Optional short label." );
		SBCatalog.Add( "archive.start", "id:string", "number", "command", "Inclusive beginning of the saved time range." );
		SBCatalog.Add( "archive.end", "id:string", "number", "command", "Inclusive end of the saved time range." );
		SBCatalog.Add( "archive.created", "id:string", "int", "command", "Save time in UTC seconds." );
		SBCatalog.Add( "archive.bytes", "id:string", "int", "command", "Stored stream payload size in bytes." );
		SBCatalog.Add( "archive.open", "id:string offset?:number cue?:string", "bool", "command", "Open a private preview for this staff caller only. Requires module permission and audit access. Initial offset in seconds from the start, or from the first sample of the named cue stream, clamped to the saved range. Returns false if a requested cue is missing." );
		SBCatalog.Add( "archive.delete", "id:string", "bool", "command", "Delete one visible range. Requires staff, module permission and audit access." );
		SBCatalog.Add( "archive.purge", "", "int", "command", "Delete this module's entire archive as owner. Returns number removed, -1 if refused." );
		SBCatalog.Add( "archive.current", "", "string", "preview", "Current private range ID." );
		SBCatalog.Add( "archive.cursor", "", "number", "preview", "Initial offset requested by archive.open, in seconds from the start. Defaults to zero." );
		SBCatalog.Add( "archive.streams", "", "int", "preview", "Number of nonempty streams in this range." );
		SBCatalog.Add( "archive.key", "index:int", "string", "preview", "Stream key at zero-based offset, empty on miss." );
		SBCatalog.Add( "archive.count", "key:string", "int", "preview", "Sample count in the selected range." );
		SBCatalog.Add( "archive.index", "key:string at:number", "int", "preview", "Last chronological sample at or before this time; -1 on miss." );
		SBCatalog.Add( "archive.at", "key:string index:int", "string", "preview", "Sample text by chronological index, empty on miss. Ties retain insertion order." );
		SBCatalog.Add( "archive.motion", "key:string field:int at:number", "string", "preview", "Interpolated feet and view angles from packed motion.path samples in this text.pack field, as a text.pack of two points. Empty outside the samples or across a gap." );
		SBCatalog.Add( "archive.map", "", "string", "preview", "How the map this range was recorded on is shown: live, file, loading, survey for a saved outline, or none when it is not available here. Empty before preview.scenery." );
		SBCatalog.Add( "archive.time", "key:string index:int", "number", "preview", "Sample time by chronological index, zero on miss." );
	}
}
