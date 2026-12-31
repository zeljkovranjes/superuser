/// <summary>Offline reader. Docking leaves the same editor, history and working set mounted.</summary>
public sealed class SBDocs : Sandbox.UI.Panel
{
	SBStudio _studio;
	SuperuserTextField _search;
	Sandbox.UI.Panel _nav;
	Sandbox.UI.Panel _scroll;
	Sandbox.UI.Panel _content;
	List<SBDocPage> _pages;
	List<Sandbox.UI.Panel> _links = new List<Sandbox.UI.Panel>();
	List<Sandbox.UI.Panel> _groups = new List<Sandbox.UI.Panel>();
	string _query = "";
	int _selected = -1;

	public SBDocs( SBStudio studio )
	{
		_studio = studio;
		AddClass( "sb-docs" );
		if ( studio is not null ) AddClass( "studio-preview docked" );
		StyleSheet.Load( "/Code/UI/SBreen/SBDocs.scss" );
		var rail = AddChild<Sandbox.UI.Panel>( "doc-rail" );
		_search = SuperuserSearchInput.Plain( rail, "Search docs", "", 96 );
		_search.AddClass( "ui-page-search" );
		_nav = rail.AddChild<Sandbox.UI.Panel>( "doc-links superuser-scroll ui-rail-list" );
		_scroll = AddChild<Sandbox.UI.Panel>( "doc-scroll superuser-scroll" );
		_content = _scroll.AddChild<Sandbox.UI.Panel>( "doc-body" );
		_pages = SBDocPage.All();
		var group = "";
		for ( var i = 0; i < _pages.Count; i++ )
		{
			var page = _pages[i];
			if ( group != page.Group )
			{
				group = page.Group;
				_groups.Add( SuperuserSectionHeader.Add( _nav, group ) );
			}
			AddLink( i );
		}
		Select( 0 );
	}

	void AddLink( int index )
	{
		System.Action open = () => Select( index );
		var row = _nav.AddChild( new SuperuserButton( _pages[index].Title, "ghost doc-link", open ) );
		row.Caption.Tokenize = false;
		_links.Add( row );
	}

	public override void Tick()
	{
		base.Tick();
		if ( HasClass( "hidden" ) ) return;
		var text = _search.Text ?? "";
		if ( _query == text ) return;
		_query = text;
		var filter = text.Trim().ToLowerInvariant();
		int group = -1;
		int first = -1;
		for ( var i = 0; i < _pages.Count; i++ )
		{
			if ( i == 0 || _pages[i].Group != _pages[i - 1].Group )
			{
				group++;
				_groups[group].AddClass( "hidden" );
			}
			var match = filter == "" || _pages[i].Keywords.Contains( filter );
			_links[i].SetClass( "hidden", !match );
			if ( !match ) continue;
			_groups[group].RemoveClass( "hidden" );
			if ( first < 0 || _pages[i].Title.ToLowerInvariant() == filter ) first = i;
		}
		_nav.ScrollOffset = Vector2.Zero;
		if ( filter != "" || _selected < 0 ) Select( first );
	}

	void Select( int index )
	{
		if ( index == _selected ) return;
		if ( _selected >= 0 ) _links[_selected].RemoveClass( "current" );
		_selected = index;
		if ( index >= 0 ) _links[index].AddClass( "current" );
		RefreshPage();
	}

	public void RefreshPage()
	{
		_scroll.ScrollOffset = Vector2.Zero;
		_content.DeleteChildren( true );
		if ( _selected < 0 )
		{
			var empty = SuperuserEmptyState.Add( _content, "No matching pages" );
			System.Action clear = () => { _search.Text = ""; _search.Focus(); };
			SuperuserEmptyState.Action( empty, "Clear search", clear );
			return;
		}
		var page = _pages[_selected];
		SuperuserSectionHeader.Add( _content, page.Group );
		SBRegistryRow.Plain( _content, "doc-title", page.Title );
		if ( page.Spec is not null ) Reference( page );
		SBRegistryRow.Plain( _content, "doc-prose", page.Notes );
		if ( page.Spec is not null && page.Spec.Keys.Count > 0 ) Parameters( page );
		if ( page.Example != "" ) Block( page.Example, true );
	}

	void Reference( SBDocPage page )
	{
		var spec = page.Spec;
		var tags = _content.AddChild<Sandbox.UI.Panel>( "doc-tags" );
		var cap = page.Capability();
		if ( cap != "" ) SuperuserTagPill.Add( tags, cap, cap == "ui.webview" ? "moderation" : "config", null );
		if ( spec.Context == "command" )
		{
			SuperuserStatusBadge.Add( tags, "Caller-bound", "warn" );
			SuperuserStatusBadge.Add( tags, "Audit-logged", "info" );
		}
		if ( page.Title == "chat.broadcast" || page.Title == "chat.sendTo" || page.Title == "print" || page.Title == "kv.set" || page.Title == "kv.delete" ) SuperuserStatusBadge.Add( tags, "Rate-limited", "warn" );
		if ( spec.Context == "chat" ) SuperuserStatusBadge.Add( tags, "chat.send only", "info" );
		if ( spec.Context == "view" ) SuperuserStatusBadge.Add( tags, "Top level", "muted" );
		if ( spec.Context == "event" && SBGuiCatalog.ClientEvent( spec.Name ) || spec.Context == "gui" || spec.Context == "gui.render" || spec.Context == "gui.submit" )
			SuperuserStatusBadge.Add( tags, "Client", "info" );
		if ( spec.Since != SBProgram.Baseline ) SuperuserStatusBadge.Add( tags, "Since " + spec.Since, "muted" );
		if ( spec.Context == "gui.both" ) Block( spec.Name + "(surface:string) — client", false );
		Block( spec.Signature.Substring( 0, spec.Signature.IndexOf( " - " ) ), false );
	}

	void Block( string text, bool snippet )
	{
		var block = _content.AddChild<Sandbox.UI.Panel>( "doc-block" );
		var bar = block.AddChild<Sandbox.UI.Panel>( "doc-actions" );
		SBRegistryRow.Plain( bar, "doc-kind", snippet ? "sBreen" : "Signature" );
		SBRich.Copy( bar, "Copy", text, false );
		if ( snippet && _studio is not null && _studio.Editable )
		{
			System.Action insert = () => _studio.Insert( text );
			bar.AddChild( new SuperuserButton( "Insert", "ghost doc-insert", insert ) );
		}
		SBRegistryRow.Plain( block, "doc-source", text.Replace( "\t", "    " ) );
	}

	void Parameters( SBDocPage page )
	{
		var spec = page.Spec;
		var table = _content.AddChild<Sandbox.UI.Panel>( "doc-params" );
		Row( table, "Name", "Type", "Default", "Notes" ).AddClass( "doc-labels" );
		for ( var i = 0; i < spec.Keys.Count; i++ )
		{
			var notes = spec.Context == "event" ? "Event" : i >= spec.Positional ? "Named" : "Pos. " + (i + 1);
			Row( table, spec.Keys[i], spec.Types[i], page.DefaultFor( i ), notes );
		}
	}

	Sandbox.UI.Panel Row( Sandbox.UI.Panel table, string name, string type, string value, string notes )
	{
		var row = table.AddChild<Sandbox.UI.Panel>( "doc-row" );
		SBRegistryRow.Plain( row, "doc-name", name );
		SBRegistryRow.Plain( row, "doc-type", type );
		SBRegistryRow.Plain( row, "doc-default", value );
		SBRegistryRow.Plain( row, "doc-notes", notes );
		return row;
	}
}
