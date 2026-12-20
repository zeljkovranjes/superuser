/// <summary>Plain text only. No regular expressions, markup, object lookup or executable templates.</summary>
public static class SBWordsCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 1, "words.count", "value:string", "int", "Count nonempty whitespace-separated tokens, keeping punctuation." );
		SBCatalog.Pure( 1, "words.at", "value:string index:int", "string", "Read a zero-based whitespace token, or empty text if absent." );
		SBCatalog.Pure( 1, "words.start", "value:string index:int", "int", "UTF-16 offset of a zero-based whitespace token, or -1 if absent." );
		SBCatalog.Pure( 1, "words.rest", "value:string index:int", "string", "From a zero-based whitespace token through the end, preserving spacing. Empty if absent." );
		SBCatalog.Pure( 1, "words.replace", "value:string index:int replacement:string", "string", "Replace one zero-based whitespace token, preserving separators. Missing token leaves text unchanged." );
		SBCatalog.Pure( 1, "words.line_count", "value:string", "int", "Count lines separated by LF, CR or CRLF. Empty text is one line; trailing empty lines count." );
		SBCatalog.Pure( 1, "words.line", "value:string index:int", "string", "Read a zero-based line without its CR, LF or CRLF ending. Empty if absent." );
		SBCatalog.Pure( 1, "words.replace_line", "value:string index:int replacement:string", "string", "Replace one zero-based line, keeping its original ending. Missing line leaves text unchanged." );
		SBCatalog.Pure( 1, "words.normalize", "value:string", "string", "Make a trimmed single line with single spaces, stripping chat controls and stray surrogates." );
		SBCatalog.Pure( 1, "words.longest_run", "value:string", "int", "Count the longest consecutive run of the same Unicode character, case sensitive. Empty gives zero." );
		SBCatalog.Pure( 1, "words.limit_runs", "value:string limit:int", "string", "Reduce consecutive repeats of each Unicode character to at most limit (1 to 4096)." );
		SBCatalog.Pure( 1, "words.caps_percent", "value:string", "int", "Rounded uppercase percentage among upper/lowercase UTF-16 letters, zero if none." );
		SBCatalog.Pure( 1, "words.wrap", "value:string width:int", "string", "Reflow whitespace tokens with spaces and LF at a UTF-16 width of 1 to 4096. Long tokens stand alone." );

		SBCatalog.Pure( 1, "match.prefix", "value:string part:string ignore_case?:bool", "bool", "Check a nonempty literal prefix. Ordinal, case sensitive by default." );
		SBCatalog.Pure( 1, "match.suffix", "value:string part:string ignore_case?:bool", "bool", "Check a nonempty literal suffix. Ordinal, case sensitive by default." );
		SBCatalog.Pure( 1, "match.equal", "a:string b:string", "bool", "Compare two complete strings ignoring case, without trimming or locale rules." );
		SBCatalog.Pure( 1, "match.find", "value:string part:string start:int ignore_case?:bool", "int", "Find a literal at or after a UTF-16 offset. Case sensitive by default; -1 for empty, absent or invalid offset." );
		SBCatalog.Pure( 1, "match.count", "value:string part:string ignore_case?:bool", "int", "Count non-overlapping literal occurrences (part up to 128 units). Empty counts zero; case sensitive by default." );
		SBCatalog.Pure( 1, "match.word", "value:string phrase:string", "int", "First UTF-16 offset of a case-insensitive literal (up to 128 units) bounded by non-word characters. Letters, digits and _ are word characters. Empty or missing gives -1." );
		SBCatalog.Pure( 1, "match.redact", "value:string phrase:string", "string", "Mask whole matches as in match.word with one * per UTF-16 unit. Empty phrase changes nothing." );
		SBCatalog.Pure( 1, "match.between", "value:string opening:string closing:string", "string", "Text between the first literal opening and next closing, case sensitive, no nesting. Empty for missing or empty markers." );

		SBCatalog.Pure( 1, "names.display", "value:string", "string", "Clean a player label to one line of at most 48 UTF-16 units, using Player if blank. Display only." );
		SBCatalog.Pure( 1, "names.initials", "value:string", "string", "Up to three uppercase initials from letter/digit runs after a leading team tag. Empty if none." );
		SBCatalog.Pure( 1, "names.tag", "value:string", "string", "Read a leading [team] tag on a cleaned name: 1 to 16 letters, digits, _ or -. Empty if absent." );
		SBCatalog.Pure( 1, "names.untagged", "value:string", "string", "Clean the name and remove one leading [team] tag recognized by names.tag, plus following spaces." );
		SBCatalog.Pure( 1, "names.key", "value:string", "string", "Fold common look-alikes, punctuation and repeats like server name matching (first 128 units, up to 32 kept). Not an identity." );
		SBCatalog.Pure( 1, "names.similar", "a:string b:string", "bool", "Check folded names for equality, containment or small edits using server rules. False below three folded letters; never proof of identity." );

		SBCatalog.Pure( 1, "fmt.fixed", "value:number places:int", "string", "Decimal with a dot and 0 to 6 fractional digits. Round ties away from zero." );
		SBCatalog.Pure( 1, "fmt.grouped", "value:number places?:int", "string", "Comma-group thousands and show 0 to 6 decimal places (default 0), independent of locale." );
		SBCatalog.Pure( 1, "fmt.signed", "value:number places?:int", "string", "Display a change with + or - and 0 to 6 decimal places (default 0). Rounded zero has no sign." );
		SBCatalog.Pure( 1, "fmt.percent", "ratio:number places?:int", "string", "Display a ratio as a percentage with 0 to 6 decimal places (default 0). Scaled value must fit VM range." );
		SBCatalog.Pure( 1, "fmt.compact", "value:number", "string", "Shorten scores with K, M, B, T or Q for powers of 1000, keeping at most one decimal place." );
		SBCatalog.Pure( 1, "fmt.bytes", "bytes:int", "string", "Show nonnegative byte counts in B through TiB, using 1024 per unit and at most one decimal place." );
		SBCatalog.Pure( 1, "fmt.ordinal", "position:int", "string", "English ordinal for a nonnegative position, including 11th, 12th and 13th." );
		SBCatalog.Pure( 1, "fmt.plural", "count:int one:string other:string", "string", "Display count and the supplied singular for 1 or -1, otherwise the supplied plural." );
		SBCatalog.Pure( 1, "fmt.template", "pattern:string a:scalar b?:scalar c?:scalar d?:scalar", "string", "Insert literal values {0} to {3} once per slot. Use {{ and }} for braces. Missing slots and malformed braces are errors; no evaluation." );
		SBCatalog.Pure( 1, "fmt.bar", "ratio:number width:int", "string", "Plain # and - progress bar, nearest filled cell at a width of 1 to 64. Ratio clamps to 0 through 1." );
		SBCatalog.Pure( 1, "fmt.ellipsis", "value:string width:int", "string", "Fit a label into 0 to 4096 UTF-16 units including a trailing ellipsis when clipped. Never split a surrogate pair." );
		SBCatalog.Pure( 1, "fmt.align", "value:string width:int side:string", "string", "Pad with spaces to a minimum UTF-16 width of 0 to 4096. Use left, center or right. Never truncate." );
		SBCatalog.Pure( 1, "fmt.chat_clip", "value:string limit:int", "string", "Clean and clip one chat line to 0 to 1024 UTF-16 units without splitting a surrogate pair. No ellipsis." );
	}
}
