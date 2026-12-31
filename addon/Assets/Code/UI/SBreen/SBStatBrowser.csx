/// <summary>Search the entire snapshot, but mount thumbnails and buttons only for the visible range.</summary>
public sealed class SBStatBrowser : Sandbox.UI.Panel
{
	const float Stride = 52f;
	SBStatWorkspace _owner;
	SuperuserTextField _search;
	SuperuserDropdown _category;
	SuperuserButton _modified;
	SuperuserStatusMark _empty;
	Sandbox.UI.Panel _list;
	Sandbox.UI.Panel _before;
	Sandbox.UI.Panel _after;
	List<SBStatIdentity> _slots = new List<SBStatIdentity>();
	List<SBStatItem> _matches = new List<SBStatItem>();
	string _query = "";
	bool _only;
	int _first = -1;
	int _shown;
	bool _reveal;

	public SBStatBrowser( SBStatWorkspace owner )
	{
		_owner = owner;
		AddClass( "ui-card studio-panel stat-browser" );
		_search = SuperuserSearchInput.Plain( this, SuperuserLocale.Text( "Search by name or class..." ), "", 128 );
		_search.AddClass( "ui-page-search" );
		var tools = AddChild<Sandbox.UI.Panel>( "ui-action-row stat-filters" );
		_category = tools.AddChild( new SuperuserDropdown() );
		System.Action<string> category = value => Filter( true );
		_category.Changed = category;
		System.Action only = () =>
		{
			_only = !_only;
			SuperuserFilterChip.SetActive( _modified, _only );
			Filter( true );
		};
		_modified = SuperuserFilterChip.Add( tools, SuperuserLocale.Text( "Modified" ), "", only );
		_empty = SuperuserEmptyState.Add( this, SuperuserLocale.Text( "No matching entries" ) );
		_empty.AddClass( "hidden" );
		_list = AddChild<Sandbox.UI.Panel>( "stat-list superuser-scroll" );
		_list.CanDragScroll = false;
		_before = _list.AddChild<Sandbox.UI.Panel>( "stat-spacer" );
		_after = _list.AddChild<Sandbox.UI.Panel>( "stat-spacer" );
	}

	public static void Categories( SuperuserDropdown picker, List<SBStatItem> items, string selection )
	{
		picker.ClearChoices();
		picker.Add( "", SuperuserLocale.Text( "All types" ) );
		var seen = new HashSet<string>();
		foreach ( var item in items )
			if ( item.Category != "" && seen.Add( item.Category ) ) picker.Add( item.Category, item.Category );
		picker.Set( seen.Contains( selection ) ? selection : "", false );
	}

	public void ClearItems()
	{
		_query = "";
		_search.Text = "";
		_only = false;
		SuperuserFilterChip.SetActive( _modified, false );
		_list.ScrollOffset = Vector2.Zero;
		_matches.Clear();
		_category.ClearChoices();
		_category.Set( "", false );
		foreach ( var slot in _slots )
		{
			slot.Show( _owner, null );
			slot.Parent.AddClass( "hidden" );
		}
		_first = -1;
	}

	public void Populate()
	{
		Categories( _category, _owner.Snapshot.Items, _category.Value );
		Filter( false );
	}

	void Filter( bool top )
	{
		if ( _owner.Snapshot is null ) return;
		_query = _search.Text ?? "";
		var query = _query.Trim().ToLowerInvariant();
		_matches.Clear();
		foreach ( var item in _owner.Snapshot.Items )
		{
			if ( _only && !_owner.Modified( item ) ) continue;
			if ( _category.Value != "" && item.Category != _category.Value ) continue;
			if ( query != "" && !item.Name.ToLowerInvariant().Contains( query ) && !item.Id.ToLowerInvariant().Contains( query ) ) continue;
			_matches.Add( item );
		}
		_empty.SetClass( "hidden", _matches.Count > 0 );
		if ( top ) _list.ScrollOffset = Vector2.Zero;
		_first = -1;
		Display();
	}

	public void RevealSelection() => _reveal = true;

	public void Highlight()
	{
		foreach ( var slot in _slots ) slot.Parent.SetClass( "selected", slot.Item == _owner.Selected );
	}

	void AddSlot()
	{
		SBStatIdentity slot = null;
		System.Action select = () => _owner.SelectItem( slot.Item );
		var button = _list.AddChild( new SuperuserButton( "", "ghost studio-entry", select ) );
		button.Style.Height = Sandbox.UI.Length.Pixels( Stride );
		slot = button.AddChild( new SBStatIdentity() );
		_slots.Add( slot );
		_list.SetChildIndex( _after, _list.ChildrenCount - 1 );
	}

	void Display()
	{
		var height = _list.Box.Rect.Height * ScaleFromScreen;
		if ( height < 1f ) return;
		if ( _reveal )
		{
			_reveal = false;
			var index = _matches.IndexOf( _owner.Selected );
			if ( index >= 0 && (index + 1) * Stride > height )
			{
				var top = Math.Clamp( index * Stride - (height - Stride) * 0.5f, 0f, Math.Max( 0f, _matches.Count * Stride - height ) );
				_list.ScrollOffset = new Vector2( 0f, top / ScaleFromScreen );
			}
		}
		var count = Math.Min( _matches.Count, 1 + (int)MathF.Ceiling( height / Stride ) );
		var first = Math.Clamp( (int)(_list.ScrollOffset.y * ScaleFromScreen / Stride), 0, _matches.Count - count );
		if ( first == _first && count == _shown ) return;
		_first = first;
		_shown = count;
		while ( _slots.Count < count ) AddSlot();
		_before.Style.Height = Sandbox.UI.Length.Pixels( first * Stride );
		_after.Style.Height = Sandbox.UI.Length.Pixels( (_matches.Count - first - count) * Stride );
		for ( int i = 0; i < _slots.Count; i++ )
		{
			var slot = _slots[i];
			slot.Parent.SetClass( "hidden", i >= count );
			if ( i < count ) slot.Show( _owner, _matches[first + i] );
		}
		Highlight();
	}

	public override void Tick()
	{
		base.Tick();
		if ( _owner.Snapshot is null || !IsVisible ) return;
		if ( _search.Text != _query ) Filter( true );
		else Display();
	}
}
