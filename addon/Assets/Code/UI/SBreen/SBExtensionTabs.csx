/// <summary>Contributions stay beside the native navigation. Only an explicit choice opens a tab.</summary>
public sealed class SBExtensionTabs : Sandbox.UI.Panel
{
	int _inlineTabs = 4;
	string _surface;
	string _target = "";
	Sandbox.UI.Panel _nativeNav;
	SuperuserMenuRoot _root;
	SuperuserMenuData _data;
	int _version;
	int _access;
	List<SBViewWire> _views = new List<SBViewWire>();
	Sandbox.UI.Panel _nav;
	SuperuserSegmented _tabs;
	SuperuserDropdown _more;
	SuperuserButton _close;
	SBViewWire _active;
	SBPage _page;

	public SBExtensionTabs( string surface, Sandbox.UI.Panel nativeNav )
	{
		_surface = surface;
		_nativeNav = nativeNav;
		StyleSheet.Load( SBPage.Sheet );
		AddClass( "sb-extensions sb-extensions-empty" );
		AddClass( surface == "home" ? "sb-extensions-home" : "sb-extensions-tabs" );
	}

	string _inspect = "";
	public void Inspect( string tab ) => _inspect = tab;

	public void Target( string id )
	{
		id = id ?? "";
		if ( _target == id ) return;
		_target = id;
		Reset();
	}

	public override void Tick()
	{
		base.Tick();
		if ( _surface == "profile" && _target == "" ) return;
		if ( _root is null ) _root = SuperuserMenuSections.Root( this );
		if ( _root is null ) return;
		var data = _root.Data;
		if ( _inspect != "" && _data == data && _version == data.ViewVersion && _access == data.LogAccessVersion )
		{
			foreach ( var view in _views ) if ( view.Module + "/" + view.Title == _inspect ) { Pick( view.Id ); break; }
			_inspect = "";
		}
		if ( _data == data && (data is null || _version == data.ViewVersion && _access == data.LogAccessVersion) )
		{
			if ( _nav is not null && InlineCount() != _inlineTabs ) Navigation();
			return;
		}
		if ( _data is not null && _data != data ) Reset();
		if ( data is null ) return;
		_data = data;
		_version = data.ViewVersion;
		_access = data.LogAccessVersion;

		// A feed update for another surface must not disturb a focused field or an open picker.
		var count = 0;
		var changed = false;
		foreach ( var view in data.Views )
		{
			if ( !SBViewWire.Extension( view.Kind ) || view.Surface != _surface || !SBPageActions.Current( data, view ) ) continue;
			if ( count == _views.Count ) { _views.Add( view ); changed = true; }
			else if ( _views[count].Id != view.Id || _views[count].Snapshot != view.Snapshot )
			{
				_views[count] = view;
				changed = true;
			}
			count++;
		}
		if ( count < _views.Count ) { _views.RemoveRange( count, _views.Count - count ); changed = true; }
		if ( !changed ) return;
		SetClass( "sb-extensions-empty", count == 0 );
		if ( _surface == "home" ) Cards();
		else Navigation();
	}

	void ClearNav()
	{
		if ( _more is not null ) _more.Close();
		if ( _nav is not null ) _nav.Delete( true );
		_nav = null;
		_tabs = null;
		_more = null;
		_close = null;
	}

	// Reserve Close even while hidden so opening a page never shifts the tabs.
	int InlineCount()
	{
		var width = Box.Rect.Width * ScaleFromScreen;
		if ( width <= 0f ) return _inlineTabs;
		var available = width - 76f;
		if ( _views.Count <= 4 && _views.Count * 124f <= available ) return _views.Count;
		return Math.Clamp( (int)((available - 156f) / 124f), 1, 4 );
	}

	void Navigation()
	{
		ClearNav();
		if ( _views.Count == 0 ) { Close(); return; }
		_inlineTabs = InlineCount();
		var labels = new SBLabels();
		if ( _nativeNav is not null )
			foreach ( var child in _nativeNav.Descendants )
				if ( child is Sandbox.UI.Label label && label.HasClass( "cell-label" ) ) labels.Reserve( label.Text );

		_nav = AddChild<Sandbox.UI.Panel>( "ui-nav" );
		if ( _page is not null ) SetChildIndex( _nav, 0 );
		_tabs = _nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		System.Action<string> pick = Pick;
		_tabs.Changed = pick;
		if ( _views.Count > _inlineTabs )
		{
			labels.Reserve( SuperuserLocale.Text( "More" ) );
			_more = _nav.AddChild( new SuperuserDropdown() );
			_more.SearchById = true;
			_more.Changed = pick;
		}
		for ( int i = 0; i < _views.Count; i++ )
		{
			var view = _views[i];
			var title = labels.Take( view.Title );
			if ( i < _inlineTabs ) _tabs.Add( view.Id, title, "", "" );
			else _more.AddWithHint( view.Id, title, view.Module );
		}
		System.Action close = Close;
		_close = _nav.AddChild( new SuperuserButton( SuperuserLocale.Text( "Close" ), "ghost", close ) );
		if ( _active is null ) Mark( -1 );
		else Pick( _active.Id );
	}

	void Mark( int index )
	{
		_tabs.Set( index >= 0 && index < _inlineTabs ? _views[index].Id : "", false );
		if ( _more is not null ) _more.Set( index >= _inlineTabs ? _views[index].Id : SuperuserLocale.Text( "More" ), false );
		_close.SetClass( "hidden", index < 0 );
	}

	void Pick( string id )
	{
		for ( int i = 0; i < _views.Count; i++ )
		{
			var view = _views[i];
			if ( view.Id != id ) continue;
			if ( !SBPageActions.Current( _data, view ) ) break;
			Mark( i );
			if ( _active is not null && _active.Id == id && _active.Snapshot == view.Snapshot ) return;
			if ( _page is null ) _page = AddChild( new SBPage( false ) );
			_active = view;
			_page.Target = _target;
			_page.Show( view, "" );
			return;
		}
		Close();
	}

	void Close()
	{
		if ( _tabs is not null ) Mark( -1 );
		if ( _page is null ) return;
		_page.CloseWindow();
		_page.Delete( true );
		_page = null;
		_active = null;
	}

	// Keep matching cards mounted even when another module moves, disappears or changes the title suffix.
	void Cards()
	{
		var labels = new SBLabels();
		for ( int i = 0; i < _views.Count; i++ )
		{
			var view = _views[i];
			SBExtensionCard card = null;
			for ( int j = i; j < ChildrenCount; j++ )
			{
				if ( GetChild( j, false ) is not SBExtensionCard existing || existing.ViewId != view.Id ) continue;
				card = existing;
				break;
			}
			if ( card is null ) card = AddChild( new SBExtensionCard( view ) );
			if ( GetChild( i, false ) != card ) SetChildIndex( card, i );
			card.Show( view, labels.Take( view.Title ) );
		}
		while ( ChildrenCount > _views.Count ) GetChild( ChildrenCount - 1, false ).Delete( true );
	}

	void Reset()
	{
		ClearNav();
		Close();
		DeleteChildren( true );
		_views.Clear();
		_data = null;
		AddClass( "sb-extensions-empty" );
	}

	public override void OnDeleted()
	{
		if ( _more is not null ) _more.Close();
		if ( _page is not null ) _page.CloseWindow();
		base.OnDeleted();
	}
}

public sealed class SBExtensionCard : Sandbox.UI.Panel
{
	public string ViewId { get; private set; }
	Sandbox.UI.Label _title;
	SBPage _page;
	string _snapshot;

	public SBExtensionCard( SBViewWire view )
	{
		ViewId = view.Id;
		AddClass( "sb-extension-card" );
		var heading = SectionHeader.Add( this, view.Module );
		heading.AddClass( "home-heading" );
		_title = SuperuserText.Clip( heading.AddChild( new Sandbox.UI.Label( "", "home-heading-text" ) ) );
		heading.SetChildIndex( _title, 0 );
		_page = AddChild( new SBPage( false ) );
		_page.Target = "";
	}

	public void Show( SBViewWire view, string title )
	{
		_title.Text = title;
		if ( _snapshot == view.Snapshot ) return;
		_snapshot = view.Snapshot;
		_page.Show( view, "" );
	}

	public override void OnDeleted()
	{
		_page.CloseWindow();
		base.OnDeleted();
	}
}
