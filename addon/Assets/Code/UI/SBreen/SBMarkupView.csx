/// <summary>One mounted document or repeated row. Only trusted host code can supply a control or a callback.</summary>
public sealed class SBMarkupView
{
	public Sandbox.UI.Panel Panel;
	public Sandbox.UI.Panel Rows;
	public bool RowsGap;
	System.Func<string, string> _text;
	List<SBMarkupNode> _bindings;
	List<Sandbox.UI.Label> _labels;

	// A plain ui.markup on a page cannot claim slots or read data from other views.
	public static void Add( Sandbox.UI.Panel parent, string html, string css )
	{
		var template = SBMarkup.Parse( html, css, SBMarkupSchema.Empty() );
		if ( template.Error != "" )
		{
			SuperuserEmptyState.Add( parent, template.Error );
			return;
		}
		new SBMarkupView( parent, template.Root, null, null );
	}

	public SBMarkupView( Sandbox.UI.Panel parent, SBMarkupNode root, System.Func<string, string> text, System.Action<Sandbox.UI.Panel, string> slot )
	{
		_text = text;
		// The frame is outside the template. No user rule can style it or overlap adjacent page controls.
		if ( !root.Repeated )
		{
			parent = parent.AddChild<Sandbox.UI.Panel>( "sb-markup-frame" );
			parent.StyleSheet.Load( "/Code/UI/SBreen/SBMarkupView.scss" );
		}
		Panel = Mount( parent, root, slot, root.Repeated );
		Panel.AddClass( root.Repeated ? "sb-markup-repeat" : "sb-markup-document" );
	}

	Sandbox.UI.Panel Mount( Sandbox.UI.Panel parent, SBMarkupNode node, System.Action<Sandbox.UI.Panel, string> slot, bool row )
	{
		Sandbox.UI.Panel panel;
		if ( node.Literal is not null || node.Parts is not null )
		{
			var label = SuperuserText.Clip( parent.AddChild( new Sandbox.UI.Label( "", "sb-markup-text" ) ) );
			label.Tokenize = false;
			label.IsRich = false;
			if ( node.Parts is not null )
			{
				_bindings ??= new List<SBMarkupNode>();
				_labels ??= new List<Sandbox.UI.Label>();
				_bindings.Add( node );
				_labels.Add( label );
				label.Text = node.Expand( _text );
			}
			else label.Text = node.Literal;
			panel = label;
		}
		else if ( node.Tag == "rows" )
		{
			Rows = parent.AddChild<Sandbox.UI.Panel>( "sb-markup-list superuser-scroll" );
			Rows.CanDragScroll = false;
			RowsGap = node.Style is not null && node.Style.ContainsKey( "gap" );
			panel = Rows;
		}
		else
		{
			panel = parent.AddChild<Sandbox.UI.Panel>( "sb-markup-box" );
			if ( node.Slot is not null && row ) panel.AddClass( "sb-markup-cell" );
		}
		// Only parser-owned tag names; user classes are resolved in Core, never installed here.
		if ( node.Tag != "" ) panel.AddClass( "sb-markup-tag-" + node.Tag );
		if ( node.Style is not null )
		{
			foreach ( var name in node.Style.Keys )
			{
				var value = node.Style[name];
				if ( name == "font-family" ) panel.Style.FontFamily = value;
				else if ( name == "background" ) panel.Style.Set( "background-image", value );
				else panel.Style.Set( name, value );
			}
		}
		if ( node.Slot is not null ) slot( panel, node.Slot );
		if ( node.Children is not null )
			foreach ( var child in node.Children ) Mount( panel, child, slot, row );
		return panel;
	}

	// Keep focus, scroll offset, avatar loads, host actions and animated labels intact across updates.
	public void Refresh()
	{
		if ( _bindings is null ) return;
		for ( int i = 0; i < _bindings.Count; i++ )
		{
			var text = _bindings[i].Expand( _text );
			if ( _labels[i].Text != text ) _labels[i].Text = text;
		}
	}
}
