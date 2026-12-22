/// <summary>Token cursor and bounded expression parser. Binary chains have a separate AST height bound.</summary>
public class SBReader
{
	public List<SBToken> Tokens;
	public int Index;
	public bool Extended;
	public SBToken Here => Tokens[Index];
	public string Code => Here.Kind == "word" || Here.Kind == "symbol" ? Here.Text : "";
	public bool Named => Here.Kind == "word" && Tokens[Index + 1].Kind == "symbol" && Tokens[Index + 1].Text == ":";

	public bool Take( string code )
	{
		if ( Code != code ) return false;
		Index++;
		return true;
	}

	public void Need( string code )
	{
		if ( !Take( code ) ) throw new Exception( Here.At + "Expected '" + code + "'." );
	}

	public string Read( string kind )
	{
		if ( Here.Kind != kind ) throw new Exception( Here.At + "Expected " + kind + "." );
		return Tokens[Index++].Text;
	}

	public string Numeric( bool whole )
	{
		var site = Here;
		var negative = Take( "-" );
		var number = Read( "number" );
		if ( whole && number.Contains( "." ) ) throw new Exception( site.At + "Expected a whole number." );
		return negative ? "-" + number : number;
	}

	public bool Boolean()
	{
		if ( Take( "true" ) ) return true;
		Need( "false" );
		return false;
	}

	// Joiners are meaningful in e.g. Persian and compound emoji. Other invisible
	// direction controls must not let an authored label impersonate another page.
	public static bool VisibleLabel( string value )
	{
		if ( value.Contains( (char)8204 ) || value.Contains( (char)8205 ) )
			value = value.Replace( (char)8204, '_' ).Replace( (char)8205, '_' );
		return SBChatText.Clean( value, value.Length ) == value;
	}

	public string Label( int max, bool required )
	{
		var site = Here;
		var text = Read( "string" ).Trim();
		if ( (required && text == "") || text.Length > max ) throw new Exception( site.At + "Expected " + (required ? 1 : 0) + "–" + max + " characters." );
		if ( !VisibleLabel( text ) ) throw new Exception( site.At + "Control characters and hidden direction marks are not allowed here." );
		return text;
	}

	static int Precedence( string op )
	{
		switch ( op )
		{
			case "||": return 1;
			case "&&": return 2;
			case "==": case "!=": return 3;
			case "<": case ">": case "<=": case ">=": return 4;
			case "+": case "-": return 5;
			case "*": case "/": case "%": return 6;
		}
		return 0;
	}

	public SBNode Expression( int minimum, int depth )
	{
		if ( depth > 24 ) throw new Exception( Here.At + "Expression exceeds 24 levels." );
		var site = Here;
		SBNode left;
		if ( Take( "(" ) || Take( "$(" ) )
		{
			left = Expression( 1, depth + 1 );
			if ( site.Text == "(" ) Need( ")" );
			else if ( !Take( "$)" ) ) throw new Exception( Here.At + "Expected one expression in interpolation." );
		}
		else if ( Take( "!" ) || Take( "-" ) )
		{
			left = new SBNode( site, "unary", site.Text );
			left.Add( Expression( 7, depth + 1 ) );
		}
		else if ( Take( "[" ) )
		{
			left = new SBNode( site, "array", "" );
			Arguments( left, "]", depth, false );
		}
		else if ( Take( "{" ) )
		{
			left = new SBNode( site, "record", "" );
			Arguments( left, "}", depth, true );
			var keys = new HashSet<string>();
			foreach ( var field in left.Children )
				if ( field.Key == "" || !keys.Add( field.Key ) ) throw new Exception( field.Site.At + "Name each field once." );
		}
		else if ( site.Kind == "string" || site.Kind == "number" )
		{
			Index++;
			left = new SBNode( site, "literal", site.Text );
			left.Type = site.Kind == "number" && !site.Text.Contains( "." ) ? "int" : site.Kind;
		}
		else if ( Take( "true" ) || Take( "false" ) )
		{
			left = new SBNode( site, "literal", site.Text );
			left.Type = "bool";
		}
		else
		{
			var name = Read( "word" );
			if ( Take( "." ) ) name += "." + Read( "word" );
			if ( Take( "(" ) )
			{
				left = new SBNode( site, "call", name );
				Arguments( left, ")", depth, true );
			}
			else
			{
				if ( Take( "." ) ) name += "." + Read( "word" );
				left = new SBNode( site, "read", name );
			}
		}
		while ( Precedence( Code ) >= minimum )
		{
			var op = Tokens[Index++];
			var parent = new SBNode( op, "binary", op.Text );
			parent.Add( left );
			parent.Add( Expression( Precedence( op.Text ) + 1, depth + 1 ) );
			left = parent;
		}
		return left;
	}

	public void Arguments( SBNode node, string end, int depth, bool allowNames, int limit = 32 )
	{
		node.Children = new List<SBNode>();
		var named = false;
		while ( !Take( end ) )
		{
			if ( node.Children.Count >= limit ) throw new Exception( Here.At + "At most " + limit + " items are allowed." );
			var key = "";
			if ( allowNames && Named )
			{
				key = Read( "word" );
				Need( ":" );
				named = true;
			}
			else if ( named ) throw new Exception( Here.At + "Positional arguments must come first." );
			var child = Expression( 1, depth + 1 );
			child.Key = key;
			node.Add( child );
			if ( Take( end ) ) return;
			Need( "," );
		}
	}

	SBNode Branch( int depth, bool valueReturn )
	{
		var site = Here;
		Index++;
		var branch = new SBNode( site, site.Text, "" );
		if ( site.Text == "for" )
		{
			Extended = true;
			branch.Name = Read( "word" );
			Need( "in" );
			branch.Add( Expression( 1, 1 ) );
			Need( ".." );
		}
		branch.Add( Expression( 1, 1 ) );
		Need( "{" );
		branch.Body = Statements( depth + 1, valueReturn );
		if ( branch.Op != "if" || !Take( "else" ) ) return branch;
		if ( Code == "if" )
		{
			Extended = true;
			branch.Otherwise = new List<SBNode> { Branch( depth + 1, valueReturn ) };
		}
		else
		{
			Need( "{" );
			branch.Otherwise = Statements( depth + 1, valueReturn );
		}
		return branch;
	}

	public string Primitive()
	{
		var site = Here;
		var type = Read( "word" );
		if ( type != "int" && type != "number" && type != "string" && type != "bool" )
			throw new Exception( site.At + "Expected int, number, bool or string." );
		return type;
	}

	public SBNode Function( SBToken site, int depth )
	{
		if ( depth != 1 ) throw new Exception( site.At + "Declare local functions directly inside a handler." );
		Extended = true;
		var handler = new SBHandler { Site = site, Name = Read( "word" ) };
		Need( "(" );
		if ( !Take( ")" ) )
		{
			do
			{
				if ( handler.Args.Count >= 16 ) throw new Exception( Here.At + "Use up to 16 function arguments." );
				var arg = new SBArg { Name = Read( "word" ) };
				Need( ":" );
				arg.Type = Primitive();
				handler.Args.Add( arg );
			} while ( Take( "," ) );
			Need( ")" );
		}
		Need( ":" );
		var node = new SBNode( site, "fn", handler.Name ) { Function = handler, Type = Primitive() };
		Need( "{" );
		handler.Body = Statements( depth + 1, true );
		if ( !Returns( handler.Body ) )
			throw new Exception( site.At + "Finish a local function with a return value on every path." );
		return node;
	}

	static bool Returns( List<SBNode> body )
	{
		if ( body is null || body.Count == 0 ) return false;
		var last = body[body.Count - 1];
		return last.Op == "return" || last.Op == "if" && Returns( last.Body ) && Returns( last.Otherwise );
	}

	public SBNode Assignment( SBToken site )
	{
		var declare = Take( "let" );
		var node = new SBNode( site, declare ? "let" : "set", Read( "word" ) );
		var op = Here;
		if ( !declare && Take( "+=" ) )
		{
			Extended = true;
			var sum = new SBNode( op, "binary", "+" );
			sum.Add( new SBNode( site, "read", node.Name ) );
			sum.Add( Expression( 1, 1 ) );
			node.Add( sum );
		}
		else
		{
			Need( "=" );
			node.Add( Expression( 1, 1 ) );
		}
		return node;
	}

	// Contextual keywords preserve older modules with e.g. a duration argument named "for".
	bool Introduces( string word, string separator ) => Code == word && Tokens[Index + 1].Kind == "word"
		&& Tokens[Index + 2].Text == separator && Tokens[Index + 2].Kind == (separator == "(" ? "symbol" : "word");

	bool LoopExit()
	{
		if ( Code != "break" && Code != "continue" ) return false;
		var next = Tokens[Index + 1];
		if ( next.Kind == "symbol" && (next.Text == "=" || next.Text == "+=" || next.Text == "." || next.Text == "(") ) return false;
		Index++;
		return true;
	}

	string StatementHint()
	{
		if ( Here.Kind != "word" ) return "";
		var next = Tokens[Index + 1];
		if ( next.Kind == "symbol" && (next.Text == "=" || next.Text == "+=" || next.Text == ".") ) return "";
		if ( Code == "for" && next.Text != "(" || Code == "foreach" ) return "Use for i in 0..count { ... } without parentheses.";
		if ( Code == "elif" || Code == "elseif" ) return "Write else if followed by a boolean condition.";
		if ( (Code == "var" || Code == "const") && next.Kind == "word" ) return "Declare a local with let name = value.";
		if ( (Code == "function" || Code == "fn") && next.Kind == "word" ) return "Use fn name(arg:int):int { return arg }.";
		if ( next.Kind == "symbol" && (next.Text == "+" || next.Text == "-") && (Tokens[Index + 2].Text == next.Text || Tokens[Index + 2].Text == "=") )
			return "Use " + Code + " += 1 to increment or " + Code + " = " + Code + " - 1 to subtract.";
		if ( Code == "for" && next.Text == "(" && Index + 3 < Tokens.Count && Tokens[Index + 3].Text == "in" )
			return "Use for i in 0..count { ... } without parentheses.";
		return "";
	}

	public List<SBNode> Statements( int depth, bool picker = false )
	{
		if ( depth > 12 ) throw new Exception( Here.At + "At most 12 nested blocks are allowed." );
		var body = new List<SBNode>();
		while ( !Take( "}" ) )
		{
			var site = Here;
			SBNode statement;
			if ( Code == "if" || Code == "while" || Introduces( "for", "in" ) ) statement = Branch( depth, picker );
			else if ( Introduces( "fn", "(" ) && Take( "fn" ) ) statement = Function( site, depth );
			else if ( LoopExit() )
			{
				Extended = true;
				statement = new SBNode( site, site.Text, "" );
			}
			else if ( Take( "return" ) )
			{
				statement = new SBNode( site, "return", "" );
				if ( picker ) statement.Add( Expression( 1, 1 ) );
			}
			else if ( Code == "let" || site.Kind == "word" && Tokens[Index + 1].Kind == "symbol"
				&& (Tokens[Index + 1].Text == "=" || Tokens[Index + 1].Text == "+=") ) statement = Assignment( site );
			else
			{
				var hint = StatementHint();
				if ( hint != "" ) throw new Exception( site.At + hint );
				statement = Expression( 1, 1 );
				if ( statement.Op != "call" ) throw new Exception( site.At + "Expected a call or statement." );
			}
			body.Add( statement );
			Take( ";" );
		}
		return body;
	}
}
