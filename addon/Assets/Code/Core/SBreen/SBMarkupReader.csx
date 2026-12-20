/// <summary>Strict parser, not a browser. Only the resulting local node tree reaches the renderer.</summary>
public sealed class SBMarkupReader
{
	SBMarkupSchema _schema;
	SBMarkup _document = new SBMarkup();
	string _input;
	int _at;
	int _nodes;
	int _rowNodes;
	int _bindings;
	string _firstRowSlot;
	HashSet<string> _used = new HashSet<string>();
	Dictionary<string, List<SBMarkupNode>> _targets = new Dictionary<string, List<SBMarkupNode>>();
	public string Source = "HTML";
	public int ErrorOffset = -1;

	public SBMarkupReader( SBMarkupSchema schema )
	{
		_schema = schema;
	}

	public SBMarkup Read( string html, string css )
	{
		_input = html;
		if ( html.Length > SBMarkup.MaxHtml ) Fail( SBMarkup.MaxHtml, "Use at most 4096 HTML characters." );
		Skip();
		_document.Root = Element( 1, false );
		Skip();
		if ( _at != html.Length ) Fail( _at, "Wrap the layout in one root element." );
		if ( _schema.HasRows && _document.Row is null ) Fail( _at, "Add <rows> containing one row template." );
		Source = "CSS";
		_input = css;
		_at = 0;
		if ( css.Length > SBMarkup.MaxCss ) Fail( SBMarkup.MaxCss, "Use at most 4096 CSS characters." );
		Styles();
		return _document;
	}

	void Fail( int offset, string message )
	{
		ErrorOffset = offset;
		int line = 1;
		int start = 0;
		for ( int i = 0; i < offset; i++ )
		{
			if ( _input[i] != '\n' && _input[i] != '\r' ) continue;
			if ( _input[i] == '\r' || i == 0 || _input[i - 1] != '\r' ) line++;
			start = i + 1;
		}
		throw new Exception( Source + " " + line + ":" + (offset - start + 1) + ": " + message );
	}

	char Peek() => _at < _input.Length ? _input[_at] : '\0';
	static bool Space( char c ) => c == ' ' || c == '\r' || c == '\n' || c == '\t';
	static bool Letter( char c ) => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c == '_';

	void Skip()
	{
		while ( Space( Peek() ) ) _at++;
	}

	bool Take( char c )
	{
		if ( Peek() != c ) return false;
		_at++;
		return true;
	}

	void Need( char c )
	{
		if ( !Take( c ) ) Fail( _at, "Expected '" + c + "'." );
	}

	string Name()
	{
		var start = _at;
		if ( !Letter( Peek() ) ) Fail( _at, "Expected a name starting with a letter or underscore." );
		while ( _at < _input.Length )
		{
			var c = _input[_at];
			if ( !Letter( c ) && c != '-' && (c < '0' || c > '9') ) break;
			_at++;
		}
		if ( _at - start > 32 ) Fail( start, "Names can be at most 32 characters." );
		return _input.Substring( start, _at - start );
	}

	static bool Label( string tag ) => tag == "span" || tag == "label" || tag == "p" || tag == "strong"
		|| tag == "small" || tag == "h1" || tag == "h2" || tag == "h3";

	static bool Tag( string tag ) => Label( tag ) || tag == "div" || tag == "main" || tag == "section" || tag == "article"
		|| tag == "aside" || tag == "header" || tag == "footer" || tag == "rows" || tag == "slot";

	SBMarkupNode Node( string tag, bool row )
	{
		if ( ++_nodes > 80 ) Fail( _at, "Use at most 80 elements and text blocks." );
		if ( row && ++_rowNodes > 32 ) Fail( _at, "Use at most 32 elements and text blocks in a row." );
		var node = new SBMarkupNode { Tag = tag };
		if ( tag != "" ) Target( tag, node );
		return node;
	}

	// Classes exist only in this lookup, never on an engine panel or in a global stylesheet.
	void Target( string selector, SBMarkupNode node )
	{
		if ( !_targets.ContainsKey( selector ) ) _targets[selector] = new List<SBMarkupNode>();
		_targets[selector].Add( node );
	}

	SBMarkupNode Element( int depth, bool row )
	{
		var start = _at;
		if ( depth > 8 ) Fail( start, "Nest elements at most eight levels deep." );
		if ( !Take( '<' ) ) Fail( start, "Expected an element, for example <div>…</div>." );
		var tag = Name();
		if ( !Tag( tag ) ) Fail( start, "Unsupported element <" + tag + ">. Use layout elements, labels or a host slot." );
		if ( tag == "rows" && (!_schema.HasRows || row || depth == 1 || _document.Row is not null) )
			Fail( start, "A single <rows> is allowed inside a list layout, never inside a row." );
		var node = Node( tag, row );
		Attributes( node, row );
		if ( tag == "slot" && node.Slot is null ) Fail( start, "A slot needs a name supplied by the host." );
		if ( Take( '/' ) )
		{
			if ( tag != "slot" ) Fail( _at - 1, "Only <slot name=\"…\"/> can close itself." );
			Need( '>' );
			return node;
		}
		Need( '>' );
		Skip();
		if ( tag == "rows" )
		{
			var at = _at;
			_document.Row = Element( depth + 1, true );
			_document.Row.Repeated = true;
			if ( Label( _document.Row.Tag ) || _document.Row.Tag == "slot" ) Fail( at, "Wrap row contents in a container such as <div>." );
			Skip();
		}
		else if ( Label( tag ) ) Text( node, row );
		else if ( tag != "slot" )
		{
			while ( _at < _input.Length && !Closing() )
			{
				if ( Peek() == '<' ) node.Append( Element( depth + 1, row ) );
				else
				{
					var child = Node( "", row );
					Text( child, row );
					node.Append( child );
				}
				Skip();
			}
		}
		if ( !Closing() ) Fail( _at, "Expected </" + tag + ">." );
		_at += 2;
		var close = _at;
		if ( Name() != tag ) Fail( close, "Expected </" + tag + ">." );
		Skip();
		Need( '>' );
		return node;
	}

	bool Closing() => Peek() == '<' && _at + 1 < _input.Length && _input[_at + 1] == '/';

	void Attributes( SBMarkupNode node, bool row )
	{
		var classes = 0;
		while ( Space( Peek() ) )
		{
			Skip();
			if ( Peek() == '>' || Peek() == '/' ) return;
			var start = _at;
			var key = Name();
			if ( key != "class" && (node.Tag != "slot" || key != "name") ) Fail( start, "Only class and a slot's name are permitted." );
			Skip();
			Need( '=' );
			Skip();
			var quote = Peek();
			if ( !Take( '"' ) && !Take( '\'' ) ) Fail( _at, "Quote the attribute value." );
			if ( key == "class" )
			{
				if ( classes > 0 ) Fail( start, "Use one class attribute with space-separated names." );
				Skip();
				while ( true )
				{
					if ( ++classes > 4 ) Fail( _at, "Use at most four classes per element." );
					Target( "." + Name(), node );
					Skip();
					if ( Peek() == quote ) break;
				}
			}
			else
			{
				if ( node.Slot is not null ) Fail( start, "Duplicate slot name attribute." );
				var at = _at;
				node.Slot = Name();
				if ( !_schema.Allows( node.Slot, row, true ) ) Fail( at, "Unknown slot '" + node.Slot + "' in this scope." );
				if ( !_used.Add( (row ? "row:" : "root:") + node.Slot ) ) Fail( at, "Use the '" + node.Slot + "' slot only once per template." );
				if ( row )
				{
					var exclusive = _schema.ExclusiveRowSlot;
					if ( _firstRowSlot is not null && (node.Slot == exclusive || _firstRowSlot == exclusive) )
						Fail( at, "Use '" + exclusive + "' alone, or choose individual row slots." );
					_firstRowSlot ??= node.Slot;
				}
			}
			Need( quote );
		}
	}

	void Text( SBMarkupNode node, bool row )
	{
		var start = _at;
		var literal = start;
		while ( _at < _input.Length && Peek() != '<' )
		{
			if ( Peek() == '}' ) Fail( _at, "Unexpected '}'. Use {{key}} for host data." );
			if ( !Take( '{' ) ) { _at++; continue; }
			if ( ++_bindings > 32 ) Fail( _at - 1, "Use at most 32 text substitutions." );
			node.Parts ??= new List<string>();
			node.Parts.Add( Literal( literal, _at - 1 ) );
			Need( '{' );
			Skip();
			var at = _at;
			var key = Name();
			if ( !_schema.Allows( key, row, false ) ) Fail( at, "Unknown text key '" + key + "' in this scope." );
			node.Parts.Add( key );
			Skip();
			Need( '}' );
			Need( '}' );
			literal = _at;
		}
		var end = _at;
		while ( end > literal && Space( _input[end - 1] ) ) end--;
		if ( end - start > 512 ) Fail( start + 512, "Limit each text block to 512 characters." );
		var tail = Literal( literal, end );
		if ( node.Parts is null ) node.Literal = tail;
		else node.Parts.Add( tail );
	}

	string Literal( int start, int end )
	{
		var raw = _input.Substring( start, end - start ).Replace( '\n', ' ' ).Replace( '\r', ' ' ).Replace( '\t', ' ' );
		var clean = SBChatText.Clean( raw, raw.Length );
		if ( clean != raw )
		{
			var index = 0;
			while ( index < clean.Length && clean[index] == raw[index] ) index++;
			Fail( start + index, "Remove hidden or directional controls from this text." );
		}
		return raw.Replace( "&lt;", "<" ).Replace( "&gt;", ">" ).Replace( "&quot;", "\"" ).Replace( "&apos;", "'" ).Replace( "&amp;", "&" );
	}

	void Styles()
	{
		// Class declarations win over tags. Within a specificity tier, source order wins.
		var tags = new Dictionary<string, Dictionary<string, string>>();
		int selectors = 0;
		int declarations = 0;
		Skip();
		while ( _at < _input.Length )
		{
			var rules = new List<string>();
			while ( true )
			{
				Skip();
				if ( ++selectors > 64 ) Fail( _at, "Use at most 64 selectors." );
				var at = _at;
				var selector = Take( '.' ) ? "." + Name() : Name();
				if ( selector[0] != '.' && !Tag( selector ) ) Fail( at, "Use an element name or .class selector." );
				if ( _targets.ContainsKey( selector ) && !rules.Contains( selector ) ) rules.Add( selector );
				Skip();
				if ( !Take( ',' ) ) break;
			}
			if ( !Take( '{' ) ) Fail( _at, "Expected '{' after an element name or .class. No nested or global selectors." );
			Skip();
			while ( !Take( '}' ) )
			{
				if ( _at == _input.Length ) Fail( _at, "Expected '}' to finish this rule." );
				if ( ++declarations > 128 ) Fail( _at, "Use at most 128 style declarations." );
				var start = _at;
				var name = Name();
				Skip();
				Need( ':' );
				Skip();
				var at = _at;
				while ( _at < _input.Length && Peek() != ';' && Peek() != '}' ) _at++;
				var value = _input.Substring( at, _at - at ).TrimEnd();
				var problem = SBMarkupCss.Problem( name, value );
				if ( problem != "" ) Fail( problem == "unsupported" ? start : at, problem == "unsupported"
					? "Unsupported CSS property '" + name + "'." : name + ": " + problem );
				if ( name == "font-family" && (value[0] == '"' || value[0] == '\'') ) value = value.Substring( 1, value.Length - 2 );
				if ( name == "background" && !value.StartsWith( "linear-gradient(" ) ) name = "background-color";
				foreach ( var selector in rules )
				{
					if ( selector[0] == '.' ) Apply( selector, name, value, true );
					else
					{
						if ( !tags.ContainsKey( selector ) ) tags[selector] = new Dictionary<string, string>();
						tags[selector][name] = value;
					}
				}
				Take( ';' );
				Skip();
			}
			Skip();
		}
		foreach ( var tag in tags.Keys )
			foreach ( var property in tags[tag].Keys ) Apply( tag, property, tags[tag][property], false );
	}

	void Apply( string selector, string name, string value, bool replace )
	{
		foreach ( var node in _targets[selector] )
		{
			node.Style ??= new Dictionary<string, string>();
			if ( replace || !node.Style.ContainsKey( name ) ) node.Style[name] = value;
		}
	}
}
