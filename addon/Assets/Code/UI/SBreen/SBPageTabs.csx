/// <summary>One direct child per tab. Reordering never changes which content or input state belongs to a label.</summary>
public sealed class SBPageTabs : Sandbox.UI.Panel
{
	SBPage _page;
	List<SBViewWire> _content = new List<SBViewWire>();
	List<string> _labels = new List<string>();
	List<string> _order = new List<string>();
	List<Sandbox.UI.Panel> _panes = new List<Sandbox.UI.Panel>();
	Sandbox.UI.Panel _bar;
	SuperuserTextField _edit;
	SuperuserIconButton _left;
	SuperuserIconButton _right;
	string _selected;
	bool _pill;

	public SBPageTabs( SBPage page, SBViewWire node, bool preview )
	{
		AddClass( "sb-stack sb-tabs" );
		_page = page;
		var nav = AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_pill = node.Kind == "ui.pillNav";
		_bar = nav.AddChild<Sandbox.UI.Panel>( _pill ? "pill-nav" : "ui-tabs" );
		if ( _pill ) nav.AddClass( "pill-header" );
		if ( !preview && node.Arg( "reorderable", 2, "" ) == "true" )
		{
			System.Action earlier = () => Move( -1 );
			System.Action later = () => Move( 1 );
			_left = nav.AddChild( new SuperuserIconButton( "chevron-left", "Move tab left", "", earlier ) );
			_right = nav.AddChild( new SuperuserIconButton( "chevron-right", "Move tab right", "", later ) );
		}
		if ( !preview && node.Arg( "editable", 1, "" ) == "true" )
		{
			System.Action rename = Rename;
			nav.AddChild( new SuperuserIconButton( "edit", "Rename tab", "", rename ) );
			_edit = SuperuserSearchInput.Plain( this, "Tab name", "", 40 );
			_edit.AddClass( "hidden" );
			System.Func<string, bool> keys = EditKey;
			_edit.Keys = keys;
		}
		var names = node.Arg( "tabs", 0, "" ).Split( ',' );
		foreach ( var child in node.Children )
		{
			_order.Add( child.Id );
			_labels.Add( child.Index < names.Length ? names[child.Index] : (child.Index + 1).ToString() );
			var pane = AddChild<Sandbox.UI.Panel>( "sb-stack" );
			if ( !preview ) pane.AddClass( "sb-workspace superuser-scroll" );
			_panes.Add( pane );
			_content.Add( child );
		}
		if ( _order.Count == 0 ) nav.AddClass( "hidden" );
		else Rebuild( _order[0] );
	}

	void Rebuild( string active )
	{
		_bar.DeleteChildren( true );
		var tabs = _bar.AddChild( new SuperuserSegmented() );
		if ( !_pill ) tabs.AddClass( "tabs" );
		for ( int i = 0; i < _order.Count; i++ )
		{
			var cell = tabs.Add( _order[i], _labels[i], "", "" );
			if ( !_pill ) continue;
			var fill = cell.AddChild<Sandbox.UI.Panel>( "pill-fill" );
			cell.SetChildIndex( fill, 0 );
			SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( _labels[i], "pill-alt" ) ) );
		}
		System.Action<string> change = Pick;
		tabs.Changed = change;
		tabs.Set( active, false );
		Pick( active );
	}

	public void SelectTab( string title )
	{
		var index = _labels.IndexOf( title );
		if ( index >= 0 && _selected != _order[index] ) Rebuild( _order[index] );
	}

	void Pick( string key )
	{
		_selected = key;
		if ( _edit is not null ) _edit.AddClass( "hidden" );
		for ( int i = 0; i < _panes.Count; i++ )
		{
			_panes[i].SetClass( "hidden", _order[i] != key );
			if ( _order[i] == key && _panes[i].ChildrenCount == 0 ) _page.MountTab( _panes[i], _content[i] );
		}
		if ( _left is null ) return;
		_left.SetEnabled( key != _order[0], "" );
		_right.SetEnabled( key != _order[_order.Count - 1], "" );
	}

	void Move( int delta )
	{
		var at = _order.IndexOf( _selected );
		var next = at + delta;
		if ( next < 0 || next >= _order.Count ) return;
		var pane = _panes[at];
		var content = _content[at];
		var label = _labels[at];
		_order[at] = _order[next];
		_labels[at] = _labels[next];
		_panes[at] = _panes[next];
		_content[at] = _content[next];
		_order[next] = _selected;
		_labels[next] = label;
		_panes[next] = pane;
		_content[next] = content;
		Rebuild( _selected );
	}

	void Rename()
	{
		_edit.Text = _labels[_order.IndexOf( _selected )];
		_edit.RemoveClass( "hidden" );
		_edit.Focus();
	}

	bool EditKey( string key )
	{
		if ( key != "escape" && key != "enter" && key != "pad_enter" ) return false;
		if ( key == "escape" ) SuperuserEscape.Take();
		else if ( !string.IsNullOrWhiteSpace( _edit.Text ) ) _labels[_order.IndexOf( _selected )] = _edit.Text.Trim();
		_edit.Blur();
		Rebuild( _selected );
		return true;
	}
}
