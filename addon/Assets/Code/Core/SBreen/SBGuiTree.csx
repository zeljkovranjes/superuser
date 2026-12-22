/// <summary>Double-buffer only the index. Nodes with stable ids retain draft, caret, scroll and animation.</summary>
public sealed class SBGuiTree
{
	public Dictionary<string, SBGuiNode> Nodes = new Dictionary<string, SBGuiNode>();
	Dictionary<string, SBGuiNode> _old = new Dictionary<string, SBGuiNode>();
	public List<SBGuiNode> Ordered = new List<SBGuiNode>();
	List<SBGuiNode> _stack = new List<SBGuiNode>();
	int _rootCount, _serial, _size;
	public int Created;
	public bool Workbench;
	public List<SBGuiNode> Updates;
	public bool Partial;
	SBGuiTree _template;

	public void Instantiate( SBGuiTree source, string subject )
	{
		Updates ??= new List<SBGuiNode>();
		Updates.Clear();
		Partial = false;
		if ( _template == source )
		{
			Created = 0;
			for ( int i = 0; i < Ordered.Count; i++ )
			{
				var item = Ordered[i];
				if ( item.Kind == "gui.portrait" ) item.Text = subject;
				item.Inline = source.Ordered[i].Inline;
			}
			return;
		}
		_template = source;
		Ordered.Clear();
		Nodes.Clear();
		foreach ( var template in source.Ordered )
		{
			var node = template.Instance( subject );
			node.Serial = ++_serial;
			node.DisplayIndex = Ordered.Count;
			Ordered.Add( node );
			Nodes.Add( node.Id, node );
		}
		Created = Ordered.Count;
	}

	public SBGuiNode Last()
	{
		if ( Ordered.Count == 0 ) throw new Exception( "Draw a node first." );
		var node = Ordered[Ordered.Count - 1];
		if ( node.Kind == "gui.region" || node.Kind == "gui.field" ) throw new Exception( "Only preview items can be styled or dragged." );
		return node;
	}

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

	// A draft can create an invalid preview. Retain the completed controls so the author can repair it.
	public bool PreviewError( string message )
	{
		if ( !Workbench || _stack.Count < 2 ) return false;
		var canvas = _stack[1];
		if ( canvas.Kind != "gui.region" || canvas.Text != "canvas" && canvas.Text != "screen" ) return false;
		while ( Ordered[Ordered.Count - 1] != canvas )
		{
			Nodes.Remove( Ordered[Ordered.Count - 1].Id );
			Ordered.RemoveAt( Ordered.Count - 1 );
		}
		canvas.Children = 0;
		canvas.Hint = "Preview unavailable. " + SBChatText.Clean( message, 180 );
		_stack.Clear();
		Finish();
		return true;
	}

	public void Finish()
	{
		if ( _stack.Count != 0 ) throw new Exception( "Missing gui.end." );
		if ( Workbench && (Ordered.Count == 0 || Ordered[0].Kind != "gui.region") ) throw new Exception( "Open a studio frame." );
		if ( Ordered.Count != 0 && Ordered[0].Kind == "gui.region" ) SBWorkbenchRules.Validate( this );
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
		var region = kind == "gui.region";
		if ( (region || kind == "gui.field" || kind == "gui.chatPreview") && (Ordered.Count == 0 ? !region : Ordered[0].Kind != "gui.region") )
			throw new Exception( "Use a studio frame." );
		var container = region || kind == "gui.box" || kind == "gui.column" || kind == "gui.row" || kind == "gui.grid" || kind == "gui.scroll";
		var control = kind == "gui.button" || kind == "gui.entry" || kind == "gui.toggle" || kind == "gui.slider" || kind == "gui.select";
		var slot = container || kind == "gui.spacer" || kind == "gui.portrait" ? 0 : kind == "gui.slider" ? 4 : kind == "gui.select" ? 3 : control || kind == "gui.segments" ? 2 : 1;
		var special = kind == "gui.field" || kind == "gui.chatPreview";
		var style = !special && !region && kind != "gui.line" && args.Count > slot ? args[slot].Text : "";
		var index = region ? 2 : kind == "gui.line" ? 6 : slot + 1;
		var id = control || special ? args[0].Text : args.Count > index ? args[index].Text : "";
		if ( style != "" && !definition.Styles.ContainsKey( style ) ) throw new Exception( "Unknown GUI style: " + style );
		if ( id == "" && !control && !special ) id = "#" + Ordered.Count;
		else if ( id.Length == 0 || id.Length > 64 || id[0] == '#' || SBChatText.Clean( id, 64 ) != id ) throw new Exception( "Invalid GUI node id." );
		foreach ( var arg in args ) _size += arg.Text.Length;
		if ( Workbench ) foreach ( var arg in named.Values ) _size += arg.Text.Length;
		if ( _size > (Workbench ? 65536 : 32768) || Ordered.Count >= (Workbench ? 256 : 96) || container && _stack.Count >= 12 ) throw new Exception( "GUI tree limit exceeded." );
		if ( Nodes.ContainsKey( id ) ) throw new Exception( "Duplicate GUI node id: " + id );
		SBGuiNode node = _old.ContainsKey( id ) ? _old[id] : null;
		if ( node is null || node.Kind != kind || region && node.Text != args[0].Text )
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
