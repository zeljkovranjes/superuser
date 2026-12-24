/// <summary>Only shared controls and closed palette classes, never script-provided style names.</summary>
public static class SBPanelControls
{
	public static string Tone( SBViewWire node )
	{
		var tone = node.Arg( "tone", -1, "accent" );
		return tone == "accent" ? "sb-ink-accent" : "sb-ink-" + SBPageActions.Tone( tone );
	}

	public static void Confirm( Sandbox.UI.Panel parent, SBViewWire node, System.Action review )
	{
		var row = parent.AddChild<Sandbox.UI.Panel>( "sb-row" );
		var ask = row.AddChild<Sandbox.UI.Panel>( "sb-row hidden" );
		SuperuserButton start = null;
		System.Action expand = () => { start.AddClass( "hidden" ); ask.RemoveClass( "hidden" ); };
		start = row.AddChild( new SuperuserButton( node.Label, "secondary", expand ) );
		System.Action cancel = () => { ask.AddClass( "hidden" ); start.RemoveClass( "hidden" ); };
		System.Action accept = () => { cancel(); review(); };
		ask.AddChild( new Sandbox.UI.Label( node.Spec.Args["message"], "sb-copy" ) );
		ask.AddChild( new SuperuserButton( SuperuserLocale.Text( "Cancel" ), "ghost", cancel ) );
		ask.AddChild( new SuperuserButton( SuperuserLocale.Text( "Review" ), "primary", accept ) );
	}

	public static void Toast( Sandbox.UI.Panel parent, SBViewWire node, bool preview )
	{
		System.Action notify = () =>
		{
			if ( preview ) return;
			var tone = SBPageActions.Tone( node.Arg( "tone", -1, "info" ) );
			SuperuserToasts.Show( parent, node.Module + ": " + node.Spec.Args["message"], tone == "muted" ? "info" : tone, "", null );
		};
		parent.AddChild( new SuperuserButton( node.Label, "secondary", notify ) );
	}

	public static void Breadcrumbs( SBPage page, Sandbox.UI.Panel parent, SBViewWire node )
	{
		var row = parent.AddChild<Sandbox.UI.Panel>( "sb-row sb-crumbs" );
		var items = node.Spec.Args["items"].Split( ',' );
		var key = node.Arg( "bind", -1, "" );
		var buttons = new List<SuperuserButton>();
		for ( int i = 0; i < items.Length; i++ )
		{
			if ( i > 0 ) SuperuserIcons.Add( row, "chevron-right" );
			var text = items[i];
			System.Action choose = () =>
			{
				foreach ( var button in buttons ) button.SetClass( "sb-picked", button.Text == text );
				page.SetPanelValue( key, text );
			};
			buttons.Add( row.AddChild( new SuperuserButton( text, "ghost", choose ) ) );
		}
		buttons[items.Length - 1].AddClass( "sb-picked" );
		page.SetPanelValue( key, items[items.Length - 1] );
	}

	public static void Tree( SBPage page, Sandbox.UI.Panel parent, SBViewWire node )
	{
		var tree = parent.AddChild<Sandbox.UI.Panel>( "sb-stack sb-tree" );
		SuperuserSectionHeader.Add( tree, node.Label );
		var branches = new Dictionary<string, Sandbox.UI.Panel>();
		var headers = new Dictionary<string, Sandbox.UI.Panel>();
		var key = node.Arg( "bind", -1, "" );
		var selected = page.PanelValue( key );
		foreach ( var item in node.Spec.Args["items"].Split( ';' ) )
		{
			var cells = item.Split( ',' );
			var id = cells[0];
			var into = cells.Length == 2 ? tree : branches[cells[2]];
			if ( cells.Length == 3 && into.ChildrenCount == 0 ) Expander( headers[cells[2]], into );
			var row = into.AddChild<Sandbox.UI.Panel>( "sb-row sb-tree-item" );
			headers[id] = row;
			System.Action select = () =>
			{
				if ( headers.ContainsKey( selected ) ) headers[selected].RemoveClass( "sb-picked" );
				selected = id;
				row.AddClass( "sb-picked" );
				page.SetPanelValue( key, id );
			};
			row.SetClass( "sb-picked", id == selected );
			SuperuserText.Clip( row.AddChild( new SuperuserButton( cells[1], "ghost", select ) ).Caption );
			branches[id] = into.AddChild<Sandbox.UI.Panel>( "sb-stack sb-tree-branch hidden" );
		}
	}

	static void Expander( Sandbox.UI.Panel row, Sandbox.UI.Panel items )
	{
		items.RemoveClass( "hidden" );
		System.Action toggle = () =>
		{
			var hide = !items.HasClass( "hidden" );
			items.SetClass( "hidden", hide );
			row.SetClass( "folded", hide );
		};
		var button = row.AddChild( new SuperuserIconButton( "chevron-down", SuperuserLocale.Text( "Expand or collapse" ), "", toggle ) );
		button.AddClass( "sb-expander" );
		row.SetChildIndex( button, 0 );
	}
}
