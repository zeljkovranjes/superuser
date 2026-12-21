/// <summary>Pure chat, command-text and wrapping helpers. Bounded single-pass scans on scalars only.</summary>
public static class SBChatToolsCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 16, "chattext.clean", "text:string max_len?:int", "string", "Strip chat controls, line breaks, bidi overrides and unpaired surrogates up to max_len (0 to 1024, default 1024), keeping spacing." );
		SBCatalog.Pure( 16, "chattext.sanitize_lines", "text:string max_breaks?:int", "string", "Clean chat controls and unpaired surrogates while preserving up to max_breaks (0 to 16, default 5) line breaks within 1024 units." );
		SBCatalog.Pure( 16, "chattext.is_command", "text:string prefixes?:string", "bool", "Check if trimmed-start chat starts with a prefix character (default !/) followed by a non-whitespace character." );
		SBCatalog.Pure( 16, "chattext.is_whisper_like", "text:string", "bool", "Check if chat text looks like a private or module-qualified command such as /pm, !dm, /whisper, /asay, /report or /mod.cmd." );
		SBCatalog.Pure( 16, "chattext.channel_prefix", "text:string", "string", "Extract a leading single-character chat channel prefix (@#$%&*+-.:;=?^_|~) followed by non-whitespace, or empty if absent." );
		SBCatalog.Pure( 16, "chattext.strip_prefix", "text:string prefixes?:string", "string", "Remove one leading command or channel prefix character (default !/@#$%&*+-.:;=?^_|~) and following whitespace, trimmed." );
		SBCatalog.Pure( 16, "chattext.mentions", "text:string", "string", "Extract up to 32 unique @handle mentions (1 to 32 letter, digit, _ or - characters at boundaries) as a text.pack row." );
		SBCatalog.Pure( 16, "chattext.mention_count", "text:string", "int", "Count valid @handle mention occurrences in chat text." );
		SBCatalog.Pure( 16, "chattext.has_mention", "text:string handle:string", "bool", "Case-insensitive check for @handle at a valid mention boundary. Leading @ in handle is optional." );
		SBCatalog.Pure( 16, "chattext.emote_count", "text:string", "int", "Count valid :code: shortcodes and recognized Unicode emotes in a single pass." );
		SBCatalog.Pure( 16, "chattext.expand_emotes", "text:string", "string", "Replace known :code: shortcodes at valid boundaries with Unicode emotes. Unknown codes stay literal." );
		SBCatalog.Pure( 16, "chattext.strip_tags", "text:string", "string", "Remove recognized inline ^0-^9 and [effect] markup tags and unescape [[ and ^^ in a single pass." );
		SBCatalog.Pure( 16, "chattext.visible_length", "text:string", "int", "Count visible Unicode code points, ignoring controls, bidi overrides, zero-width characters and unpaired surrogates." );
		SBCatalog.Pure( 16, "chattext.is_shouting", "text:string min_letters?:int percent?:int", "bool", "Check for caps spam: at least min_letters (default 6) cased letters and at least percent (default 70) uppercase." );
		SBCatalog.Pure( 16, "chattext.repeated_words", "text:string", "int", "Count consecutive identical case-insensitive whitespace-separated words." );
		SBCatalog.Pure( 16, "chattext.quote_line", "sender:string body:string max_len?:int", "string", "Format a single-line reply excerpt (Sender: excerpt...) clamped to max_len (16 to 256, default 88). Empty if body is blank." );
		SBCatalog.Pure( 16, "chattext.me_action", "sender:string action:string", "string", "Format a clean /me action line (* Sender action) within 1024 characters. Empty if action is blank." );
		SBCatalog.Pure( 16, "chattext.say_split", "text:string max_chunk?:int", "string", "Split normalized chat text into up to 32 word-bounded chunks of at most max_chunk (32 to 1024, default 256) units as text.pack." );

		SBCatalog.Pure( 16, "cmdtext.valid", "line:string", "bool", "Validate command syntax: balanced quotes around complete tokens, valid escapes, no controls except tab, up to 64 tokens of 512 units." );
		SBCatalog.Pure( 16, "cmdtext.split", "line:string", "string", "Tokenize a quoted command line into a text.pack row of up to 32 unquoted tokens. Fails on syntax errors." );
		SBCatalog.Pure( 16, "cmdtext.count", "line:string", "int", "Count parsed quoted or unquoted tokens in a valid command line (up to 64)." );
		SBCatalog.Pure( 16, "cmdtext.arg", "line:string index:int", "string", "Read a zero-based unquoted token from a valid command line, or empty if absent." );
		SBCatalog.Pure( 16, "cmdtext.rest", "line:string index:int", "string", "Return the raw command text from zero-based token index through the end, preserving quotes and spacing." );
		SBCatalog.Pure( 16, "cmdtext.name", "line:string", "string", "Extract the lowercase command verb after leading whitespace and optional / or !, or empty if absent." );
		SBCatalog.Pure( 16, "cmdtext.args_line", "line:string", "string", "Return the raw argument text after the command verb and separating whitespace, or empty if none." );
		SBCatalog.Pure( 16, "cmdtext.quote", "value:string", "string", "Double-quote and escape a token only if empty or containing whitespace, quotes or backslashes." );
		SBCatalog.Pure( 16, "cmdtext.unquote", "token:string", "string", "Trim whitespace, strip one matching outer quote pair and unescape \\\\ and matching quotes. Fails on malformed syntax." );
		SBCatalog.Pure( 16, "cmdtext.join", "row:string start?:int", "string", "Join text.pack tokens from start (default 0) into a round-trip-safe quoted command line." );
		SBCatalog.Pure( 16, "cmdtext.has_flag", "line:string flag:string ignore_case?:bool", "bool", "Check for flag or flag=value before any -- separator in a valid command line." );
		SBCatalog.Pure( 16, "cmdtext.flag_value", "line:string flag:string fallback?:string", "string", "Read the value of flag=value or flag followed by a non-flag token before --, or fallback (default empty) if absent." );
		SBCatalog.Pure( 16, "cmdtext.strip_flags", "line:string", "string", "Remove tokens starting with - before any -- separator and return remaining positional tokens re-quoted." );
		SBCatalog.Pure( 16, "cmdtext.match_choice", "input:string choices:string", "string", "Match input against a text.pack row of choices ignoring case: exact wins, then unique prefix; empty on miss or ambiguity." );
		SBCatalog.Pure( 16, "cmdtext.match_score", "query:string candidate:string", "int", "Score command/argument match quality: 100 exact, 90 case-insensitive, 75 prefix, 50 segment prefix, 25 substring, 0 miss." );
		SBCatalog.Pure( 16, "cmdtext.suggest", "query:string candidates:string", "string", "Pick the highest-scoring candidate from a text.pack row using cmdtext.match_score, or empty on miss." );
		SBCatalog.Pure( 16, "cmdtext.parse_kv", "line:string", "string", "Extract key=value pairs (with optional quoted values) into a dict.valid JSON object of up to 32 unique keys." );

		SBCatalog.Pure( 16, "wrap.lines", "text:string width:int max_lines?:int", "string", "Word-wrap text to width (1 to 256), preserving paragraphs and splitting long words safely, into a text.pack row of up to max_lines (1 to 32)." );
		SBCatalog.Pure( 16, "wrap.paragraph", "text:string width:int indent?:int", "string", "Word-wrap paragraphs to width (1 to 256) with optional leading indent (0 to 16 spaces), breaking oversized words safely." );
		SBCatalog.Pure( 16, "wrap.hanging", "prefix:string text:string width:int", "string", "Wrap text after prefix within width (up to 256), aligning continuation lines under the start of text." );
		SBCatalog.Pure( 16, "wrap.bullet_list", "row:string width:int marker?:string", "string", "Format a text.pack row as a hanging-indent bullet list wrapped to width (up to 256), using marker (default - )." );
		SBCatalog.Pure( 16, "wrap.numbered_list", "row:string width:int start?:int", "string", "Format a text.pack row as an aligned hanging-indent numbered list from start (default 1) wrapped to width (up to 256)." );
		SBCatalog.Pure( 16, "wrap.box", "text:string width:int title?:string", "string", "Wrap text inside an ASCII box of total width (8 to 128) with an optional title in the top border." );
		SBCatalog.Pure( 16, "wrap.rule", "width:int label?:string fill?:string", "string", "Create a horizontal divider of exact width (1 to 256) using a 1-character fill (default -), optionally centering label." );
		SBCatalog.Pure( 16, "wrap.key_value", "key:string value:string width:int fill?:string", "string", "Format a key and value row of exact width (4 to 256) padded with fill (default .) and spaces." );
		SBCatalog.Pure( 16, "wrap.columns", "left:string right:string width:int gap?:int", "string", "Wrap left and right texts side by side into two columns totaling width (10 to 256) with gap (1 to 8, default 2), up to 32 rows." );
		SBCatalog.Pure( 16, "wrap.table_row", "cells:string widths:string", "string", "Format packed cells to packed signed integer widths (abs 1 to 64, negative right-aligns, up to 16 columns) joined by |." );
		SBCatalog.Pure( 16, "wrap.indent", "text:string spaces:int", "string", "Prefix each non-empty line with spaces (0 to 32) spaces, normalizing line endings to LF." );
		SBCatalog.Pure( 16, "wrap.dedent", "text:string", "string", "Remove common leading whitespace shared by all non-empty lines, normalizing line endings to LF." );
		SBCatalog.Pure( 16, "wrap.center_lines", "text:string width:int", "string", "Wrap text to width (1 to 256) and center each line with leading spaces within width." );
		SBCatalog.Pure( 16, "wrap.join_human", "row:string conjunction?:string", "string", "Join packed items into natural list text (A, B, and C) using conjunction (default and)." );
		SBCatalog.Pure( 16, "wrap.truncate_middle", "text:string width:int marker?:string", "string", "Fit text into width (0 to 4096) by preserving start and end around marker (default …) without splitting surrogate pairs." );
	}
}
