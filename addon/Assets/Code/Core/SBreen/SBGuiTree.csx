/// <summary>Double-buffer only the index. Nodes with stable ids retain draft, caret, scroll and animation.</summary>
public sealed class SBGuiTree
{
	public Dictionary<string, SBGuiNode> Nodes = new Dictionary<string, SBGuiNode>();
	Dictionary<string, SBGuiNode> _old = new Dictionary<string, SBGuiNode>();
	public List<SBGuiNode> Ordered = new List<SBGuiNode>();
	List<SBGuiNode> _stack = new List<SBGuiNode>();
	int _rootCount, _serial, _size;
	public int Created;

	public void Begin()
	{
		var index = _old;
		_old = Nodes;
		Nodes = index;
		Ordered.Clear();
		_stack.Clear();
		_rootCount = 0;
		_size = 0;
		Created = 0;
	}

	public void Finish()
	{
		if ( _stack.Count != 0 ) throw new Exception( "Missing gui.end." );
		_old.Clear();
	}

	public void Add( SBGuiDefinition definition, string kind, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		if ( kind == "gui.end" )
		{
			if ( _stack.Count == 0 ) throw new Exception( "Unmatched gui.end." );
			_stack.RemoveAt( _stack.Count - 1 );
			return;
		}
		var container = kind == "gui.box" || kind == "gui.column" || kind == "gui.row" || kind == "gui.grid" || kind == "gui.scroll";
		var control = kind == "gui.button" || kind == "gui.entry" || kind == "gui.toggle" || kind == "gui.slider" || kind == "gui.select";
		var slot = container || kind == "gui.spacer" ? 0 : kind == "gui.slider" ? 4 : kind == "gui.select" ? 3 : control ? 2 : 1;
		var style = args.Count > slot ? args[slot].Text : "";
		var id = control ? args[0].Text : args.Count > slot + 1 ? args[slot + 1].Text : "";
		if ( style != "" && !definition.Styles.ContainsKey( style ) ) throw new Exception( "Unknown GUI style: " + style );
		if ( id == "" && !control ) id = "#" + Ordered.Count;
		else if ( id.Length == 0 || id.Length > 64 || id[0] == '#' || SBChatText.Clean( id, 64 ) != id ) throw new Exception( "Invalid GUI node id." );
		foreach ( var arg in args ) _size += arg.Text.Length;
		if ( _size > 32768 || Ordered.Count >= 96 || container && _stack.Count >= 12 ) throw new Exception( "GUI tree limit exceeded." );
		if ( Nodes.ContainsKey( id ) ) throw new Exception( "Duplicate GUI node id: " + id );
		SBGuiNode node = _old.ContainsKey( id ) ? _old[id] : null;
		if ( node is null || node.Kind != kind )
		{
			node = new SBGuiNode { Kind = kind, Id = id, Serial = ++_serial };
			Created++;
		}
		var parent = _stack.Count == 0 ? null : _stack[_stack.Count - 1];
		node.Parent = parent is null ? "" : parent.Id;
		node.Order = parent is null ? _rootCount++ : parent.Children++;
		if ( node.Style != style ) node.Frames = null;
		node.Style = style;
		node.Update( args, named );
		Nodes.Add( id, node );
		Ordered.Add( node );
		if ( container ) _stack.Add( node );
	}
}
