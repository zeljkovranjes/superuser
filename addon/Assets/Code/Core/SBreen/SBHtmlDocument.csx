/// <summary>Small display grammar shared by the VM and the UI. No DOM, script, styling or resource loading.</summary>
public sealed class SBHtmlDocument
{
	public List<SBHtmlRun> Runs = new List<SBHtmlRun>();
	public List<string> Links = new List<string>();
	public string Error = "";
	public string Title = "";
	public string Meta = "";
	public int Headings;

	string _block = "p";
	int _ordered;
	int _link = -1;
	int _bold;
	int _italic;
	int _code;
	bool _space;
	bool _head;
	bool _titleRead;
	bool _metaRead;
	List<string> _hidden = new List<string>();

	public static SBHtmlDocument Read( string source, string meta = "" )
	{
		var doc = new SBHtmlDocument();
		if ( source.Length > SBVm.MaximumText ) doc.Error = "HTML exceeds 4096 characters.";
		else doc.Scan( source, meta );
		return doc;
	}

	// Authoring mode reports malformed input. Remote HTML extraction remains tolerant and unstyled.
	public static SBHtmlDocument Local( string source, SBReaderMarkup markup )
	{
		var doc = new SBHtmlDocument();
		if ( string.IsNullOrWhiteSpace( source ) ) doc.Error = "Enter some local HTML.";
		else if ( source.Length > SBVm.MaximumText ) doc.Error = "HTML exceeds 4096 characters.";
		else doc.Scan( source, "", markup );
		if ( doc.Error == "" ) doc.Error = markup.Finish();
		if ( doc.Error == "" && doc.Runs.Count == 0 ) doc.Error = "Add some visible text to the page.";
		return doc;
	}

	void Scan( string source, string meta, SBReaderMarkup markup = null )
	{
		var tags = 0;
		var at = 0;
		while ( at < source.Length && Error == "" )
		{
			var start = at;
			while ( at < source.Length )
			{
				if ( source[at] == '<' && at + 1 < source.Length )
				{
					var next = source[at + 1];
					if ( next == '!' || next == '/' || next == '?' || next >= 'A' && next <= 'Z' || next >= 'a' && next <= 'z' ) break;
				}
				at++;
			}
			if ( start < at && !_head && _hidden.Count == 0 ) Text( source.Substring( start, at - start ) );
			if ( at == source.Length || Error != "" ) break;
			if ( ++tags > 128 ) { Error = "HTML exceeds 128 tags."; break; }
			if ( at + 4 <= source.Length && string.CompareOrdinal( source, at, "<!--", 0, 4 ) == 0 )
			{
				var stop = source.IndexOf( "-->", at + 4, System.StringComparison.Ordinal );
				if ( stop < 0 ) { if ( markup is not null ) Error = "Unclosed HTML comment."; break; }
				at = stop + 3;
				continue;
			}
			var end = TagEnd( source, at + 1 );
			if ( end < 0 ) { if ( markup is not null ) Error = "Missing > or closing quote."; break; }
			at++;
			var close = source[at] == '/';
			if ( close ) at++;
			start = at;
			while ( at < end && source[at] != '/' && !char.IsWhiteSpace( source[at] ) ) at++;
			var tag = at - start <= 16 ? source.Substring( start, at - start ).ToLowerInvariant() : "";
			var attributes = at;
			at = end + 1;
			if ( markup is not null )
			{
				Error = markup.Tag( tag, close, source[end - 1] == '/' );
				if ( Error != "" ) break;
			}
			// Raw text ends only at its own closing tag, never at a similar prefix or a quoted '>'.
			if ( !close && (tag == "script" || tag == "style" || tag == "textarea" || tag == "iframe" || tag == "title") )
			{
				var stop = RawEnd( source, at, tag );
				if ( stop < 0 ) { if ( markup is not null ) Error = "Missing closing tag: " + tag + "."; break; }
				if ( tag == "style" && markup is not null )
				{
					Error = markup.Parse( source.Substring( at, stop - at ) );
					if ( Error != "" ) break;
				}
				if ( tag == "title" && !_titleRead && _hidden.Count == 0 )
				{
					Title = Fold( SBHtmlEntities.Decode( source.Substring( at, stop - at ) ) );
					_titleRead = true;
				}
				at = stop;
				continue;
			}
			if ( tag == "form" || tag == "template" || tag == "noscript" || tag == "object" || tag == "svg" || tag == "math"
				|| tag == "button" || tag == "select" || tag == "video" || tag == "audio" || tag == "canvas" )
			{
				if ( !close )
				{
					if ( _hidden.Count == 8 ) { Error = "HTML containers exceed eight levels."; break; }
					_hidden.Add( tag );
				}
				else if ( _hidden.Count != 0 && _hidden[_hidden.Count - 1] == tag ) _hidden.RemoveAt( _hidden.Count - 1 );
				continue;
			}
			if ( _hidden.Count != 0 ) continue;
			if ( tag == "meta" && !close && !_metaRead && meta != "" )
			{
				var key = Attribute( source, attributes, end, "name" );
				if ( key == "" ) key = Attribute( source, attributes, end, "property" );
				if ( key.Length == meta.Length && key.StartsWith( meta, System.StringComparison.OrdinalIgnoreCase ) )
				{
					Meta = Fold( Attribute( source, attributes, end, "content" ) );
					_metaRead = true;
				}
			}
			if ( tag == "head" ) _head = !close;
			if ( tag == "body" ) _head = false;
			if ( _head ) continue;
			if ( tag == "a" )
			{
				_link = -1;
				if ( close ) continue;
				var url = Attribute( source, attributes, end, "href" );
				if ( SBWebPolicy.Host( url ) == "" ) continue;
				if ( Links.Count == SBVm.MaximumItems ) { Error = "HTML exceeds 32 links."; break; }
				_link = Links.Count;
				Links.Add( url );
			}
			else Mark( tag, close );
		}
	}

	static int TagEnd( string source, int start )
	{
		var quote = '\0';
		for ( var i = start; i < source.Length; i++ )
		{
			var c = source[i];
			if ( quote != '\0' ) { if ( c == quote ) quote = '\0'; continue; }
			if ( c == '>' ) return i;
			if ( c == '<' ) return -1;
			if ( c == '"' || c == '\'' ) quote = c;
		}
		return -1;
	}

	static int RawEnd( string source, int at, string tag )
	{
		var close = "</" + tag;
		while ( at < source.Length )
		{
			var pos = source.IndexOf( close, at, System.StringComparison.OrdinalIgnoreCase );
			if ( pos < 0 ) return -1;
			at = pos + close.Length;
			if ( at < source.Length && (source[at] == '>' || char.IsWhiteSpace( source[at] )) ) return pos;
		}
		return -1;
	}

	// An attribute must be a separate token, not part of another attribute's name or quoted value.
	static string Attribute( string source, int at, int end, string key )
	{
		var value = "";
		var found = false;
		var count = 0;
		while ( at < end )
		{
			while ( at < end && char.IsWhiteSpace( source[at] ) ) at++;
			if ( at == end || at == end - 1 && source[at] == '/' ) break;
			if ( ++count > 32 ) return "";
			var start = at;
			while ( at < end && source[at] != '=' && !char.IsWhiteSpace( source[at] ) ) at++;
			if ( start == at ) return "";
			var match = at - start == key.Length && source.Substring( start, key.Length ).ToLowerInvariant() == key;
			if ( match && found ) return "";
			if ( match ) found = true;
			while ( at < end && char.IsWhiteSpace( source[at] ) ) at++;
			if ( at == end || source[at] != '=' ) continue;
			at++;
			while ( at < end && char.IsWhiteSpace( source[at] ) ) at++;
			if ( at == end ) return "";
			var quote = source[at];
			if ( quote == '"' || quote == '\'' )
			{
				start = ++at;
				while ( at < end && source[at] != quote ) at++;
				if ( at == end ) return "";
				if ( match ) value = source.Substring( start, at - start );
				at++;
				if ( at < end && !char.IsWhiteSpace( source[at] ) && source[at] != '/' ) return "";
			}
			else
			{
				start = at;
				while ( at < end && !char.IsWhiteSpace( source[at] ) ) at++;
				if ( match ) value = source.Substring( start, at - start );
			}
		}
		return SBHtmlEntities.Decode( value );
	}

	void Mark( string tag, bool close )
	{
		var change = close ? -1 : 1;
		if ( tag == "strong" || tag == "b" ) _bold = Math.Max( 0, _bold + change );
		else if ( tag == "em" || tag == "i" ) _italic = Math.Max( 0, _italic + change );
		else if ( tag == "code" || tag == "kbd" ) _code = Math.Max( 0, _code + change );
		else if ( tag == "td" || tag == "th" ) _space = true;
		else if ( tag == "br" ) { if ( _block == "" ) _block = "p"; }
		else if ( tag == "hr" && !close )
		{
			_block = "hr";
			Append( "" );
			_block = "p";
		}
		else if ( tag == "p" || tag == "section" || tag == "article" || tag == "div" || tag == "main" || tag == "header" || tag == "footer"
			|| tag == "li" || tag == "ol" || tag == "ul" || tag == "blockquote" || tag == "pre" || tag == "tr" || tag == "body"
			|| tag.Length == 2 && tag[0] == 'h' && tag[1] >= '1' && tag[1] <= '6' )
		{
			if ( tag == "ol" || tag == "ul" ) _ordered = !close && tag == "ol" ? 1 : 0;
			_block = close ? "p" : tag;
			_bold = 0;
			_italic = 0;
			_code = _block == "pre" ? 1 : 0;
			_link = -1;
		}
	}

	static string Fold( string value )
	{
		var start = 0;
		StringBuilder output = null;
		for ( int i = 0; i < value.Length; i++ )
		{
			if ( !char.IsWhiteSpace( value[i] ) ) continue;
			if ( value[i] == ' ' && (i + 1 == value.Length || !char.IsWhiteSpace( value[i + 1] )) ) continue;
			output ??= new StringBuilder();
			output.Append( value, start, i - start ).Append( ' ' );
			while ( i + 1 < value.Length && char.IsWhiteSpace( value[i + 1] ) ) i++;
			start = i + 1;
		}
		if ( output is not null ) value = output.Append( value, start, value.Length - start ).ToString();
		return SBChatText.Clean( value, SBVm.MaximumText ).Trim();
	}

	void Text( string raw )
	{
		var value = SBHtmlEntities.Decode( raw );
		var text = Fold( value );
		if ( text == "" ) { _space = true; return; }
		if ( _block == "" && (_space || char.IsWhiteSpace( value[0] )) ) text = " " + text;
		_space = char.IsWhiteSpace( value[value.Length - 1] );
		Append( text );
	}

	void Append( string text )
	{
		if ( Runs.Count == SBVm.MaximumItems ) { Error = "HTML exceeds 32 formatted runs."; return; }
		var run = new SBHtmlRun();
		run.Block = _block;
		run.Text = text;
		run.Bold = _bold > 0;
		run.Italic = _italic > 0;
		run.Code = _code > 0;
		run.Link = _link;
		if ( _block == "li" && _ordered > 0 ) run.Number = _ordered++;
		if ( _block.Length == 2 && _block[0] == 'h' && _block != "hr" )
		{
			run.Heading = _block[1] - '0';
			Headings++;
		}
		Runs.Add( run );
		_block = "";
	}
}
