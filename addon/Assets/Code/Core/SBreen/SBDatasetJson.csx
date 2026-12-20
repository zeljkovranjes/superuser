/// <summary>A validated JSON token and its original span. Keep offsets, not overlapping copies of nested data.</summary>
public sealed class SBDatasetJson
{
	public const int MaximumDepth = 8;
	public string Kind;
	public string Value;
	public double Number;
	public List<SBDatasetJson> Children;
	public List<string> Keys;
	public int MemberStart;
	public int Start;
	public int End;
	public int Items;
	public int Depth;
	string _source;
	int _cursor;
	int _items;

	// The public dispatcher checks UTF-16 and input length before parsing.
	public static SBDatasetJson Parse( string text )
	{
		var root = new SBDatasetJson();
		root._source = text;
		root.Space();
		if ( !root.Read( root, 0 ) ) return null;
		root.Space();
		return root._cursor == text.Length ? root : null;
	}

	public static SBDatasetJson Require( string text )
	{
		var root = Parse( text );
		if ( root is null ) throw new Exception( "Invalid JSON or dataset limits exceeded." );
		return root;
	}

	char Current() => _cursor < _source.Length ? _source[_cursor] : '\0';
	bool Take( char c )
	{
		if ( Current() != c ) return false;
		_cursor++;
		return true;
	}

	void Space()
	{
		while ( _cursor < _source.Length && " \n\r\t".IndexOf( _source[_cursor] ) >= 0 ) _cursor++;
	}

	bool Read( SBDatasetJson token, int level )
	{
		token.Start = _cursor;
		var before = _items;
		var first = Current();
		if ( first == '{' || first == '[' )
		{
			if ( level == MaximumDepth ) return false;
			_cursor++;
			var obj = first == '{';
			var close = obj ? '}' : ']';
			token.Kind = obj ? "object" : "array";
			token.Depth = 1;
			token.Children = new List<SBDatasetJson>();
			if ( obj ) token.Keys = new List<string>();
			Space();
			if ( !Take( close ) )
			{
				var seen = obj ? new HashSet<string>() : null;
				var closed = false;
				while ( _cursor < _source.Length )
				{
					if ( ++_items > SBVm.MaximumItems ) return false;
					var child = new SBDatasetJson();
					child.MemberStart = _cursor;
					if ( obj )
					{
						var key = ReadString();
						if ( key is null || !seen.Add( key ) ) return false;
						token.Keys.Add( key );
						Space();
						if ( !Take( ':' ) ) return false;
						Space();
					}
					if ( !Read( child, level + 1 ) ) return false;
					token.Children.Add( child );
					token.Depth = Math.Max( token.Depth, child.Depth + 1 );
					Space();
					if ( Take( close ) ) { closed = true; break; }
					if ( !Take( ',' ) ) return false;
					Space();
				}
				if ( !closed ) return false;
			}
		}
		else if ( first == '"' )
		{
			token.Kind = "string";
			token.Value = ReadString();
			if ( token.Value is null ) return false;
		}
		else if ( first == 't' || first == 'f' || first == 'n' )
		{
			token.Kind = first == 'n' ? "null" : "boolean";
			token.Value = first == 'n' ? "null" : first == 't' ? "true" : "false";
			foreach ( var c in token.Value ) if ( !Take( c ) ) return false;
		}
		else if ( !ReadNumber( token ) ) return false;
		token.End = _cursor;
		token.Items = _items - before;
		return true;
	}

	string ReadString()
	{
		if ( !Take( '"' ) ) return null;
		var start = _cursor;
		StringBuilder decoded = null;
		while ( _cursor < _source.Length )
		{
			var c = _source[_cursor++];
			if ( c == '"' )
			{
				if ( decoded is null ) return _source.Substring( start, _cursor - start - 1 );
				decoded.Append( _source, start, _cursor - start - 1 );
				var value = decoded.ToString();
				return SBDatasets.ValidText( value ) ? value : null;
			}
			if ( c < ' ' ) return null;
			if ( c != '\\' ) continue;
			if ( _cursor >= _source.Length ) return null;
			decoded ??= new StringBuilder();
			decoded.Append( _source, start, _cursor - start - 1 );
			var escape = _source[_cursor++];
			if ( escape == 'u' )
			{
				if ( _cursor + 4 > _source.Length ) return null;
				var code = 0;
				for ( var i = 0; i < 4; i++ )
				{
					var hex = _source[_cursor++];
					var digit = hex >= 'A' && hex <= 'F' ? hex - 'A' + 10 : "0123456789abcdef".IndexOf( hex );
					if ( digit < 0 ) return null;
					code = code * 16 + digit;
				}
				decoded.Append( (char)code );
			}
			else
			{
				var index = "\"\\/bfnrt".IndexOf( escape );
				if ( index < 0 ) return null;
				decoded.Append( "\"\\/\b\f\n\r\t"[index] );
			}
			start = _cursor;
		}
		return null;
	}

	static bool Digit( char c ) => c >= '0' && c <= '9';

	bool ReadNumber( SBDatasetJson token )
	{
		Take( '-' );
		var start = _cursor;
		if ( !Digit( Current() ) ) return false;
		if ( !Take( '0' ) ) while ( Digit( Current() ) ) _cursor++;
		var whole = _cursor - start;
		if ( Take( '.' ) )
		{
			if ( !Digit( Current() ) ) return false;
			while ( Digit( Current() ) ) _cursor++;
		}
		var end = _cursor;
		var exponent = 0;
		if ( Take( 'e' ) || Take( 'E' ) )
		{
			var negative = Take( '-' );
			if ( !negative ) Take( '+' );
			if ( !Digit( Current() ) ) return false;
			while ( Digit( Current() ) )
			{
				exponent = exponent * 10 + (_source[_cursor++] - '0');
				if ( exponent > 32 ) return false;
			}
			if ( negative ) exponent = -exponent;
		}
		if ( _cursor - token.Start > 32 ) return false;
		// Check the exact decimal boundary before conversion: 1e15 + a tiny fraction can round down.
		var order = whole + exponent - 1;
		var significant = false;
		for ( var i = start; i < end; i++ )
		{
			if ( _source[i] == '.' ) continue;
			if ( _source[i] == '0' ) { if ( !significant ) order--; continue; }
			if ( order > 15 || order == 15 && (significant || _source[i] != '1') ) return false;
			significant = true;
		}
		token.Kind = "number";
		var mantissa = _source.Substring( token.Start, end - token.Start );
		token.Number = SuperuserArgumentParser.ReadNumber( mantissa ) * Math.Pow( 10.0, exponent );
		return double.IsFinite( token.Number ) && Math.Abs( token.Number ) <= SuperuserArgumentParser.MaximumMagnitude;
	}

	public void Expect( string kind )
	{
		if ( Kind != kind ) throw new Exception( "Expected JSON " + kind + "." );
	}

	public List<string> Strings()
	{
		var fields = new List<string>();
		foreach ( var child in Children )
		{
			child.Expect( "string" );
			fields.Add( child.Value );
		}
		return fields;
	}

	// RFC 6901 string form. Never reinterpret keys as members of any host object.
	SBDatasetJson Pointer( string path )
	{
		var node = this;
		var start = 0;
		while ( start < path.Length )
		{
			if ( path[start++] != '/' ) throw new Exception( "Invalid JSON pointer." );
			var end = path.IndexOf( '/', start );
			if ( end < 0 ) end = path.Length;
			for ( var i = start; i < end; i++ )
			{
				if ( path[i] == '~' && (++i == end || path[i] != '0' && path[i] != '1') ) throw new Exception( "Invalid JSON pointer escape." );
			}
			if ( node is not null )
			{
				var key = path.Substring( start, end - start ).Replace( "~1", "/" ).Replace( "~0", "~" );
				var at = -1;
				if ( node.Kind == "object" ) at = node.Keys.IndexOf( key );
				else if ( node.Kind == "array" && key.Length > 0 && key.Length <= 2 && (key.Length == 1 || key[0] != '0')
					&& Digit( key[0] ) && Digit( key[key.Length - 1] ) ) at = (int)SuperuserArgumentParser.ReadInteger( key );
				node = at < 0 || at >= node.Children.Count ? null : node.Children[at];
			}
			start = end;
		}
		return node;
	}

	static SBValue Raw( string source, SBDatasetJson node ) => SBDataValue.Text( node is null ? "" : source.Substring( node.Start, node.End - node.Start ) );

	public static SBValue Call( string name, List<SBValue> args )
	{
		var text = args[0].Text;
		if ( name == "json.valid" ) return SBDataValue.Bool( Parse( text ) is not null );
		if ( name == "json.encode" ) return SBDataValue.Text( SBDatasetJsonWriter.Encode( args[0] ) );
		if ( name == "json.array" ) return SBDataValue.Text( SBDatasetJsonWriter.Strings( null, SBDatasets.Fields( text ) ) );
		var root = Require( text );
		switch ( name )
		{
			case "json.kind": return SBDataValue.Text( root.Kind );
			case "json.count":
				if ( root.Children is null ) throw new Exception( "Expected JSON array or object." );
				return SBDataValue.Int( root.Children.Count );
			case "json.text": root.Expect( "string" ); return SBDataValue.Text( root.Value );
			case "json.number": root.Expect( "number" ); return SBDataValue.Number( root.Number );
			case "json.boolean": root.Expect( "boolean" ); return SBDataValue.Bool( root.Value == "true" );
			case "json.list": root.Expect( "array" ); return SBDataValue.Text( SBDatasets.Pack( root.Strings() ) );
			case "json.keys": root.Expect( "object" ); return SBDataValue.Text( SBDatasets.Pack( root.Keys ) );
			case "json.pointer": return Raw( text, root.Pointer( args[1].Text ) );
			case "json.has":
			case "json.get":
				root.Expect( "object" );
				var index = root.Keys.IndexOf( args[1].Text );
				if ( name == "json.has" ) return SBDataValue.Bool( index >= 0 );
				return Raw( text, index < 0 ? null : root.Children[index] );
			case "json.at": root.Expect( "array" ); return Raw( text, root.Children[SBDatasets.Index( args[1], root.Children.Count )] );
			case "json.set":
			case "json.remove":
			case "json.append":
			case "json.replace_at":
			case "json.remove_at": return SBDataValue.Text( SBDatasetJsonWriter.Edit( root, name, args ) );
		}
		throw new Exception( "Unknown JSON operation." );
	}
}
