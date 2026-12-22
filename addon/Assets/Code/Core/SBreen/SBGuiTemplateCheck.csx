/// <summary>Evaluate only surface guards, not player data. A shared handler may render an interactive panel on other branches.</summary>
public sealed class SBGuiTemplateCheck
{
	readonly Dictionary<string, string> _known = new Dictionary<string, string>();
	readonly HashSet<string> _assigned = new HashSet<string>();
	string _surface;

	public static bool Unsafe( string name ) => name.StartsWith( "sync." ) || name.StartsWith( "local." )
		|| name == "gui.value" || name == "gui.project" || name == "gui.get" || name == "gui.format" || name == "gui.info" || name == "gui.title"
		|| name == "gui.show" || name == "gui.hide" || name == "gui.animate" || name == "gui.region" || name == "gui.field"
		|| name == "gui.chatPreview" || name == "gui.grip" || name == "gui.focus" || name == "gui.button" || name == "gui.entry"
		|| name == "gui.toggle" || name == "gui.slider" || name == "gui.select" || name == "gui.scroll";

	public void Check( SBProgram program )
	{
		foreach ( var handler in program.Events )
		{
			if ( handler.Name != "gui.render" ) continue;
			_assigned.Clear();
			Assignments( handler.Body );
			foreach ( var id in program.Gui.Templates )
			{
				_surface = id;
				_known.Clear();
				if ( handler.Args.Count > 0 && !_assigned.Contains( handler.Args[0].Name ) ) _known[handler.Args[0].Name] = id;
				Walk( handler.Body );
			}
		}
	}

	void Assignments( List<SBNode> body )
	{
		if ( body is null ) return;
		foreach ( var node in body )
		{
			if ( node.Op == "set" || node.Op == "for" ) _assigned.Add( node.Name );
			Assignments( node.Body );
			Assignments( node.Otherwise );
		}
	}

	string Read( SBNode node )
	{
		if ( node.Op == "literal" ) return node.Name;
		if ( node.Op == "read" ) return _known.ContainsKey( node.Name ) ? _known[node.Name] : null;
		if ( node.Op == "host" && Unsafe( node.Name ) ) throw new Exception( node.Site.At + node.Name + " is not available on the " + _surface + " display template. Use bindings or put controls on another surface." );
		if ( node.Children is null || node.Children.Count == 0 ) return null;
		var left = Read( node.Children[0] );
		if ( node.Op == "unary" && node.Name == "!" ) return left is null ? null : left == "true" ? "false" : "true";
		if ( node.Op == "binary" )
		{
			if ( node.Name == "&&" && left == "false" || node.Name == "||" && left == "true" ) return left;
			var right = Read( node.Children[1] );
			if ( left is null || right is null ) return null;
			if ( node.Name == "==" || node.Name == "!=" ) return (node.Name == "==") == (left == right) ? "true" : "false";
			if ( node.Name == "&&" || node.Name == "||" ) return right;
			return null;
		}
		for ( int i = 1; i < node.Children.Count; i++ ) Read( node.Children[i] );
		return null;
	}

	bool Walk( List<SBNode> body )
	{
		if ( body is null ) return false;
		foreach ( var node in body )
		{
			if ( node.Op == "let" )
			{
				var value = Read( node.Children[0] );
				if ( !_assigned.Contains( node.Name ) ) _known[node.Name] = value;
			}
			else if ( node.Op == "if" )
			{
				var guard = Read( node.Children[0] );
				var yes = guard == "false" || Walk( node.Body );
				var no = guard == "true" || Walk( node.Otherwise );
				if ( yes && no ) return true;
			}
			else
			{
				Read( node );
				Walk( node.Body );
				if ( node.Op == "return" || node.Op == "break" || node.Op == "continue" ) return true;
			}
		}
		return false;
	}
}
