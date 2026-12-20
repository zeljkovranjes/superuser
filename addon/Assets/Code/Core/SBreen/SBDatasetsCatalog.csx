public static class SBDatasetsCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 2, "list.index", "row:string value:string", "int", "First zero-based exact match in a text.pack row, or -1 if absent." );
		SBCatalog.Pure( 2, "list.occurrences", "row:string value:string", "int", "Count exact field matches in a packed row, including empty fields." );
		SBCatalog.Pure( 2, "list.set", "row:string index:int value:scalar", "string", "Replace an existing zero-based packed field with scalar text. Invalid indices fail." );
		SBCatalog.Pure( 2, "list.insert", "row:string index:int value:scalar", "string", "Insert scalar text before a zero-based field. The end position is allowed, up to 32 fields." );
		SBCatalog.Pure( 2, "list.remove", "row:string index:int", "string", "Delete one existing zero-based field from a packed row. Invalid indices fail." );
		SBCatalog.Pure( 2, "list.slice", "row:string start:int length:int", "string", "Extract a zero-based packed range. The whole range must fit; zero length is allowed." );
		SBCatalog.Pure( 2, "list.concat", "left:string right:string", "string", "Combine two packed rows in order, retaining repeats. Maximum 32 fields and 4096 characters." );
		SBCatalog.Pure( 2, "list.reverse", "row:string", "string", "Reverse the order of packed fields without reversing their text." );
		SBCatalog.Pure( 2, "list.sort", "row:string", "string", "Sort packed fields in ascending ordinal text order, not numeric order." );
		SBCatalog.Pure( 2, "list.unique", "row:string", "string", "Keep the first occurrence of each distinct packed field, case-sensitive." );
		SBCatalog.Pure( 2, "list.union", "left:string right:string", "string", "Distinct packed fields from either row, in first-seen order from left to right." );
		SBCatalog.Pure( 2, "list.intersection", "left:string right:string", "string", "Distinct packed fields present in both rows, in left-side order." );
		SBCatalog.Pure( 2, "list.difference", "left:string right:string", "string", "Distinct packed fields only in the left row, in first-seen order." );
		SBCatalog.Pure( 2, "list.join", "row:string separator:string", "string", "Join packed fields for display without escaping. Use csv.format for quoted data." );
		SBCatalog.Pure( 2, "list.split", "value:string delimiter:string", "string", "Pack fields separated by one UTF-16 unit, retaining empty fields. No quote processing." );

		SBCatalog.Pure( 2, "dict.valid", "data:string", "bool", "Check for a bounded JSON object with unique keys and only string values. Start with {}." );
		SBCatalog.Pure( 2, "dict.get", "data:string key:string fallback?:string", "string", "Read a string dictionary key exactly, using fallback or empty text only when absent." );
		SBCatalog.Pure( 2, "dict.set", "data:string key:string value:scalar", "string", "Store a scalar as a string in a JSON dictionary. Replace in place or append a new key." );
		SBCatalog.Pure( 2, "dict.values", "data:string", "string", "Pack dictionary values in json.keys order. Fails if the packed result exceeds 4096 characters." );
		SBCatalog.Pure( 2, "dict.zip", "keys:string values:string", "string", "Build a string dictionary from equal-length packed rows. Duplicate keys fail." );
		SBCatalog.Pure( 2, "dict.select", "data:string keys:string", "string", "Project a dictionary in packed key order. Missing or repeated keys fail." );
		SBCatalog.Pure( 2, "dict.merge", "left:string right:string", "string", "Overlay string dictionaries. Right-side values win; new keys follow existing keys." );
		SBCatalog.Pure( 2, "dict.rename", "data:string key:string replacement:string", "string", "Rename an existing dictionary key in place. The new key must be unused." );
		SBCatalog.Pure( 2, "dict.increment", "data:string key:string delta:number", "string", "Add to a plain decimal string counter, starting missing keys at zero. Invalid counters fail." );

		SBCatalog.Pure( 2, "json.valid", "data:string", "bool", "Check JSON with unique keys, valid Unicode, eight nesting levels and 32 values below the root. Numbers: 32 characters, exponent ±32, magnitude up to 1e15." );
		SBCatalog.Pure( 2, "json.kind", "data:string", "string", "Get object, array, string, number, boolean or null. Invalid JSON fails." );
		SBCatalog.Pure( 2, "json.count", "data:string", "int", "Count direct object members or array elements. Scalars fail." );
		SBCatalog.Pure( 2, "json.keys", "data:string", "string", "Pack decoded object keys in source order. Use text.part to read them." );
		SBCatalog.Pure( 2, "json.has", "data:string key:string", "bool", "Test for an exact object key, including members whose value is null." );
		SBCatalog.Pure( 2, "json.get", "data:string key:string", "string", "Get a raw JSON object member by exact key. Empty text means absent; null remains JSON null." );
		SBCatalog.Pure( 2, "json.at", "data:string index:int", "string", "Read a raw JSON array element. The zero-based index must exist." );
		SBCatalog.Pure( 2, "json.pointer", "data:string path:string", "string", "Read raw JSON at /items/0/name. Escape ~ as ~0 and / as ~1; empty path means root, missing paths return empty text." );
		SBCatalog.Pure( 2, "json.text", "data:string", "string", "Decode a JSON string including escapes. Other JSON types fail." );
		SBCatalog.Pure( 2, "json.number", "data:string", "number", "Read a JSON number, including bounded exponents, with VM rounding to 12 decimal places. No string coercion." );
		SBCatalog.Pure( 2, "json.boolean", "data:string", "bool", "Read JSON true or false. Strings, numbers and null fail." );
		SBCatalog.Pure( 2, "json.encode", "value:scalar", "string", "Encode a scalar as JSON, quoting and escaping text while preserving number and boolean types." );
		SBCatalog.Pure( 2, "json.array", "row:string", "string", "Convert packed text fields to an array of JSON strings. An empty row becomes []." );
		SBCatalog.Pure( 2, "json.list", "data:string", "string", "Pack an array of JSON strings for text.part. Mixed types or nested elements fail." );
		SBCatalog.Pure( 2, "json.set", "data:string key:string fragment:string", "string", "Insert or replace an object member with one validated JSON value. Use json.encode for plain text." );
		SBCatalog.Pure( 2, "json.remove", "data:string key:string", "string", "Delete an exact object key, leaving absent keys unchanged. Works on string dictionaries too." );
		SBCatalog.Pure( 2, "json.append", "data:string fragment:string", "string", "Append one validated JSON value to an array. Combined depth and item limits still apply." );
		SBCatalog.Pure( 2, "json.replace_at", "data:string index:int fragment:string", "string", "Replace an existing zero-based array element with one validated JSON value." );
		SBCatalog.Pure( 2, "json.remove_at", "data:string index:int", "string", "Remove one JSON array element by zero-based index. Invalid indices fail." );

		SBCatalog.Pure( 2, "csv.valid", "data:string", "bool", "Check rectangular comma-separated data, up to 32 cells. LF or CRLF lines, doubled quotes and quoted line breaks are supported." );
		SBCatalog.Pure( 2, "csv.rows", "data:string", "int", "Count CSV records including headers. Empty text has no rows; a final newline adds no extra row." );
		SBCatalog.Pure( 2, "csv.columns", "data:string", "int", "Count fields per CSV record. Empty data returns zero and uneven rows fail." );
		SBCatalog.Pure( 2, "csv.cell", "data:string row:int column:int", "string", "Decode a CSV cell by zero-based row and column, including headers. Invalid indices fail." );
		SBCatalog.Pure( 2, "csv.row", "data:string row:int", "string", "Pack the decoded fields of one existing zero-based CSV row for text.part." );
		SBCatalog.Pure( 2, "csv.column", "data:string column:int", "string", "Pack a zero-based CSV column in row order, including the header if present." );
		SBCatalog.Pure( 2, "csv.find", "data:string column:int value:string", "int", "First zero-based row with an exact value in the given zero-based column, including headers, or -1." );
		SBCatalog.Pure( 2, "csv.record", "data:string row:int", "string", "Convert a data row to a string dictionary using unique row-zero headers. First data row is 1." );
		SBCatalog.Pure( 2, "csv.format", "row:string", "string", "Encode one or more packed fields as a CSV line, quoting separators and doubling quotes. Does not neutralize spreadsheet formulas." );
		SBCatalog.Pure( 2, "csv.append", "data:string row:string", "string", "Append a matching packed row to CSV, inserting CRLF if needed. Start with empty text; 32 cells total." );
	}
}
