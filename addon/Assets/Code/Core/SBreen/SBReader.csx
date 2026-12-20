/// <summary>Token cursor and bounded expression parser. Binary chains have a separate AST height bound.</summary>
public class SBReader
{
	public List<SBToken> Tokens;
	public int Index;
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

	public string Label( int max, bool required )
	{
		var site = Here;
		var text = Read( "string" ).Trim();
		if ( (required && text == "") || text.Length > max ) throw new Exception( site.At + "Expected " + (required ? 1 : 0) + "–" + max + " characters." );
		foreach ( var c in text ) if ( char.IsControl( c ) ) throw new Exception( site.At + "Control characters are not allowed here." );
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
		if ( Take( "(" ) )
		{
			left = Expression( 1, depth + 1 );
			Need( ")" );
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

	public List<SBNode> Statements( int depth, bool picker = false )
	{
		if ( depth > 12 ) throw new Exception( Here.At + "At most 12 nested blocks are allowed." );
		var body = new List<SBNode>();
		while ( !Take( "}" ) )
		{
			var site = Here;
			SBNode statement;
			if ( Take( "if" ) || Take( "while" ) )
			{
				statement = new SBNode( site, site.Text, "" );
				statement.Add( Expression( 1, 1 ) );
				Need( "{" );
				statement.Body = Statements( depth + 1, picker );
				if ( statement.Op == "if" && Take( "else" ) )
				{
					Need( "{" );
					statement.Otherwise = Statements( depth + 1, picker );
				}
			}
			else if ( Take( "return" ) )
			{
				statement = new SBNode( site, "return", "" );
				if ( picker ) statement.Add( Expression( 1, 1 ) );
			}
			else if ( Take( "let" ) || (site.Kind == "word" && Tokens[Index + 1].Kind == "symbol" && Tokens[Index + 1].Text == "=") )
			{
				statement = new SBNode( site, site.Text == "let" ? "let" : "set", Read( "word" ) );
				Need( "=" );
				statement.Add( Expression( 1, 1 ) );
			}
			else
			{
				statement = Expression( 1, 1 );
				if ( statement.Op != "call" ) throw new Exception( site.At + "Expected a call or statement." );
			}
			body.Add( statement );
			Take( ";" );
		}
		return body;
	}
}
