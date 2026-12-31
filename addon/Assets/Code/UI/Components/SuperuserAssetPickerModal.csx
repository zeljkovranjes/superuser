/// <summary>Core asset picker. The game adapter supplies local records in slices; scripts supply setting keys, never textures.</summary>
public sealed class SuperuserAssetPickerModal : Sandbox.UI.Panel
{
	public const int PageSize = 12;
	SuperuserMenuData _data;
	SuperuserMenuSetting _setting;
	SuperuserModal _modal;
	SuperuserChip _count;
	SuperuserButton _clear;
	SuperuserStatusMark _empty;
	SuperuserButton _retry;
	SuperuserAssetPickerToolbar _toolbar;
	SuperuserPager _pager;
	SuperuserPropCloud _cloud;
	SuperuserPropBlocks _rules;
	List<SuperuserPropAsset> _items;
	System.Func<bool> _advance;
	SuperuserAssetPickerIndex _index;
	Sandbox.UI.Panel _draftOwner;
	System.Action<string> _draftChanged;
	int _revision;
	Sandbox.UI.Panel _grid;
	Sandbox.UI.Panel _before;
	Sandbox.UI.Panel _after;
	Sandbox.UI.Label _tip;
	List<Sandbox.UI.Panel> _rows = new List<Sandbox.UI.Panel>();
	List<SuperuserAssetPickerCard> _cards = new List<SuperuserAssetPickerCard>();
	int _version = -1;
	int _request;
	int _page;
	Task _loading;
	int _nextImage;
	int _first = -1;
	int _shown;
	float _width;
	float _height;
	float _due;
	bool _online;
	bool _waiting;
	bool _closed;
	string _query;
	string _mode;
	string _value;
	public bool Busy => _request != 0;
	public bool Neutral { get; private set; }
	public string Listed { get; private set; }
	public string Tone { get; private set; }
	public string AddLabel { get; private set; }
	public string RemoveLabel { get; private set; }

	public static void Open( Sandbox.UI.Panel owner, SuperuserMenuSetting setting, string source,
		List<SuperuserPropAsset> items, System.Func<bool> advance )
	{
		Create( owner, setting, source, items, advance );
	}

	/// <summary>Edit an unsaved record field locally. The record editor owns its eventual save.</summary>
	public static void OpenDraft( Sandbox.UI.Panel owner, SuperuserMenuSetting setting, string source,
		List<SuperuserPropAsset> items, System.Func<bool> advance, System.Action<string> changed )
	{
		Create( owner, setting, source, items, advance, changed );
	}

	static void Create( Sandbox.UI.Panel owner, SuperuserMenuSetting setting, string source,
		List<SuperuserPropAsset> items, System.Func<bool> advance, System.Action<string> changed = null )
	{
		var modal = SuperuserModal.Open( owner, "l", SuperuserLocale.Text( setting.Title ), "" );
		modal.StyleSheet.Load( "/Code/UI/Components/SuperuserAssetPickerModal.scss" );
		modal.AddClass( "asset-picker" );
		modal.Body.RemoveClass( "superuser-scroll" );
		var picker = modal.Body.AddChild( new SuperuserAssetPickerModal() );
		if ( changed is not null )
		{
			picker._draftOwner = owner;
			picker._draftChanged = changed;
		}
		picker.Build( modal, setting, source, items, advance );
	}

	void Build( SuperuserModal modal, SuperuserMenuSetting setting, string source, List<SuperuserPropAsset> items, System.Func<bool> advance )
	{
		AddClass( "asset-browser" );
		_data = SuperuserMenuSections.Data( this );
		_setting = setting;
		_modal = modal;
		_items = items;
		_advance = advance;
		var custom = _draftChanged is not null || source == "" || !SuperuserSettingDefinition.RuleList( setting.ListUI );
		_rules = new SuperuserPropBlocks( source, custom );
		var exempt = source == "exempt";
		Tone = SuperuserMenuHostRows.Text( setting.Picker, "accent" );
		if ( Tone != "ok" && Tone != "muted" && Tone != "warn" && Tone != "info" && Tone != "error" ) Tone = custom || exempt ? "info" : "error";
		AddClass( "tone-" + Tone );
		Neutral = Tone != "error" || custom || exempt;
		Listed = Wording( "selected", custom ? "In list" : exempt ? "Exempt" : "Blocked" );
		AddLabel = Wording( "add", custom ? "Add" : exempt ? "Exempt" : "Block" );
		RemoveLabel = Wording( "remove", custom || exempt ? "Remove" : "Unblock" );
		_count = SuperuserStatusBadge.Add( modal.Tools, "", "muted" );
		_toolbar = AddChild( new SuperuserAssetPickerToolbar( source, custom, setting.Picker, AddLabel ) );
		_index = new SuperuserAssetPickerIndex( setting, _toolbar.TabIds );
		_toolbar.AllowManual( setting.ListUI != "asset_picker" || setting.AllowManualId );
		System.Func<string, string> submit = Submit;
		_toolbar.Submit = submit;
		_grid = AddChild<Sandbox.UI.Panel>( "asset-grid superuser-scroll" );
		_grid.CanDragScroll = false;
		_before = _grid.AddChild<Sandbox.UI.Panel>( "asset-spacer" );
		_after = _grid.AddChild<Sandbox.UI.Panel>( "asset-spacer" );
		_empty = SuperuserEmptyState.Add( this, "" );
		System.Action retry = () => { Restart( true, true ); };
		_retry = SuperuserEmptyState.Action( _empty, SuperuserLocale.Text( "Retry" ), retry );
		_retry.AddClass( "hidden" );
		_tip = AddChild( new Sandbox.UI.Label( "", "asset-tooltip hidden" ) );
		_tip.Tokenize = false;
		System.Action clear = Clear;
		_clear = modal.AddAction( SuperuserLocale.Text( Neutral ? "Clear List" : "Clear Blocked" ), "ghost", clear );
		_clear.AddClass( "asset-clear" );
		if ( source == "models" )
		{
			_cloud = new SuperuserPropCloud();
			_cloud.ItemLimit = _rules.Limit;
			_pager = modal.Footer.AddChild( new SuperuserPager() );
			System.Action<int> turn = page => { _page = page; Restart( true, true ); };
			_pager.Changed = turn;
		}
		System.Action done = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Done" ), "secondary", done );
		System.Action closed = () => { _closed = true; _index.Cancel(); if ( _cloud is not null ) _cloud.Cancel(); };
		modal.Layer.Closed = closed;
		_toolbar.FocusSearch();
	}

	string Wording( string key, string fallback )
	{
		var text = SuperuserMenuHostRows.Text( _setting.Picker, key );
		return text == "" ? SuperuserLocale.Text( fallback ) : SBChatText.Clean( text, 32 );
	}

	string Submit( string entry )
	{
		if ( _rules.Stored( entry ) != "" || _rules.Covered( entry ) ) return SuperuserLocale.Text( "Already in the list." );
		if ( entry != SuperuserMenuLines.Clean( entry ) ) return SuperuserLocale.Text( "Enter one ID or path." );
		if ( _draftChanged is not null ) return Draft( entry, true );
		Change( entry, true );
		return Busy ? "" : SuperuserLocale.Text( "Could not send this change." );
	}

	public void Toggle( SuperuserPropAsset asset )
	{
		if ( Busy || _closed || asset.Disabled ) return;
		var key = asset.Key;
		var exact = _rules.Stored( key );
		if ( exact != "" ) { Change( exact, false ); return; }
		if ( !_rules.Covered( key ) ) { Change( key, true ); return; }
		var rule = _rules.CoveringRule( key );
		if ( rule == "" ) return;
		var before = _value;
		System.Action remove = () => { if ( before == _value ) Change( rule, false ); };
		SuperuserModal.Confirm( this, SuperuserLocale.Text( "Remove shared rule?" ),
			SuperuserLocale.Text( "This also unblocks other items matched by this rule:" ) + "\n" + rule, RemoveLabel, remove );
	}

	void Change( string entry, bool add )
	{
		if ( Busy || _closed ) return;
		if ( _draftChanged is null ) Pending( SuperuserMenuSettingRow.ChangeItem( this, _setting.Key, entry, add ) );
		else
		{
			var error = Draft( entry, add );
			if ( error != "" ) _toolbar.ShowError( error );
		}
	}

	string Draft( string entry, bool add )
	{
		var entries = new List<string>();
		if ( entry != "" )
		{
			if ( entry.Length > 256 || entry.Contains( ',' ) || entry.Contains( ';' ) || entry.Trim() != entry || SBChatText.Clean( entry, 256 ) != entry )
				return SuperuserLocale.Text( "Enter one ID or path." );
			foreach ( var value in _rules.Entries ) if ( add || value != entry ) entries.Add( value );
			if ( add ) entries.Add( entry );
		}
		var text = string.Join( ",", entries );
		if ( entries.Count > SuperuserSettingDefinition.MaximumListItems || text.Length > SBVm.MaximumText )
			return SuperuserLocale.Text( "Use at most 64 items and 4096 characters in total." );
		_toolbar.ClearError();
		_setting.Value = text;
		Refresh();
		_draftChanged( text );
		return "";
	}

	void Clear()
	{
		if ( Busy || _rules.Entries.Count == 0 ) return;
		var before = _value;
		System.Action confirm = () =>
		{
			if ( _closed || Busy || before != _value ) return;
			if ( _draftChanged is not null ) Draft( "", false );
			else Pending( SuperuserMenuSettingRow.ClearList( this, _setting ) );
		};
		SuperuserModal.Confirm( this, SuperuserLocale.Text( "Clear this list?" ), _setting.Title + " (" + _rules.Entries.Count + ")", _clear.Text, confirm );
	}

	void Pending( int request )
	{
		_request = request;
		_toolbar.SetBusy( Busy );
		_clear.SetEnabled( !Busy && _rules.Entries.Count > 0, "" );
		_first = -1;
	}

	bool Refresh()
	{
		_version = _data.Version();
		var item = _draftChanged is not null ? _setting : SuperuserModulesDetail.Setting( _data.Settings(), _setting.Key );
		if ( item is null || item.Module != _setting.Module || item.ListUI != _setting.ListUI || item.Catalog != _setting.Catalog
			|| item.AllowManualId != _setting.AllowManualId || item.PickerLayout != _setting.PickerLayout )
		{
			_modal.Close();
			return false;
		}
		_setting = item;
		if ( _value == item.Value ) return true;
		_value = item.Value ?? "";
		_rules.Read( _value );
		_count.Set( Listed + " (" + _rules.Entries.Count + ")", _rules.Entries.Count > 0 ? Tone : "muted" );
		_clear.SetEnabled( !Busy && _rules.Entries.Count > 0, "" );
		if ( _query is not null ) Restart( false, false );
		return true;
	}

	void Restart( bool search, bool top )
	{
		if ( top ) _grid.ScrollOffset = Vector2.Zero;
		_first = -1;
		_index.Start( _rules, _query, _toolbar.Mode );
		_toolbar.Counts( _index );
		if ( !search || _cloud is null ) return;
		_cloud.Cancel();
		_waiting = _online;
		_due = _online ? RealTime.Now + 0.24f : 0f;
		_pager.Set( 0, 1 );
	}

	void Advance()
	{
		if ( _online )
		{
			if ( _waiting )
			{
				if ( RealTime.Now < _due ) return;
				_waiting = false;
				_cloud.Ask( _query, _page );
			}
			if ( !_cloud.Finished() || _cloud.Failed ) return;
			_pager.Set( _page, (_cloud.Total + PageSize - 1) / PageSize );
			_index.Advance( _cloud.Items, true, true );
		}
		else
		{
			if ( _advance is not null && _advance() ) _advance = null;
			_index.Advance( _items, _advance is null, false );
		}
		_toolbar.Counts( _index );
		if ( _revision != _index.Revision ) { _revision = _index.Revision; _first = -1; }
	}

	public override void OnDeleted()
	{
		if ( _index is not null ) _index.Cancel();
		base.OnDeleted();
	}

	public override void Tick()
	{
		base.Tick();
		if ( _closed || _data is null ) return;
		if ( _draftChanged is not null && !_draftOwner.IsValid() ) { _modal.Close(); return; }
		if ( _version != _data.Version() && !Refresh() ) return;
		if ( Busy )
		{
			var answer = _data.Result( _request );
			if ( answer is null || answer.State != "pending" )
			{
				_toolbar.Answer( answer );
				Pending( 0 );
			}
		}
		if ( _query != _toolbar.Query || _online != _toolbar.Cloud || _index.Remote && _mode != _toolbar.Mode )
		{
			_query = _toolbar.Query;
			_online = _toolbar.Cloud;
			_page = 0;
			Restart( true, true );
		}
		if ( _mode != _toolbar.Mode )
		{
			_mode = _toolbar.Mode;
			_grid.ScrollOffset = Vector2.Zero;
			_first = -1;
		}
		if ( _index.Active ) Advance();
		var items = _index.Results( _mode );
		var empty = items.Count == 0;
		_empty.SetClass( "hidden", !empty );
		_grid.SetClass( "hidden", empty );
		if ( empty )
		{
			_tip.AddClass( "hidden" );
			var failed = _online && !_waiting && _cloud.Failed;
			_retry.SetClass( "hidden", !failed && _index.Error == "" );
			var busy = !failed && _index.Error == "" && !_index.Finished;
			_empty.Loading( busy );
			var message = _index.Error != "" ? _index.Error : failed ? "Could not load online models." : busy ? "" :
				_query.Trim() != "" ? "No items match your search" : _mode == "blocked" ? (Neutral ? "No entries yet" : "No blocked items yet") : "No items available";
			_empty.Text = SuperuserLocale.Text( message );
			return;
		}
		_retry.AddClass( "hidden" );
		Grid( items );
	}

	// Two spacer panels preserve the full scroll range without creating a panel for every mounted model.
	void Grid( List<SuperuserPropAsset> items )
	{
		var width = _grid.Box.Rect.Width * ScaleFromScreen;
		var height = _grid.Box.Rect.Height * ScaleFromScreen;
		if ( width < 1 || height < 1 ) return;
		var thumb = MathF.Floor( ((width - 16f) / 3f - 2f) * 0.625f );
		var stride = thumb + 102f;
		var total = (items.Count + 2) / 3;
		var visible = Math.Min( total, 1 + (int)MathF.Ceiling( height / stride ) );
		var first = Math.Clamp( (int)(_grid.ScrollOffset.y * ScaleFromScreen / stride), 0, total - visible );
		var shown = visible * 3;
		if ( _first != first || _width != width || _height != height || _shown != items.Count )
		{
			_first = first;
			_nextImage = 0;
			_width = width;
			_height = height;
			_shown = items.Count;
			while ( _rows.Count < visible )
			{
				var row = _grid.AddChild<Sandbox.UI.Panel>( "asset-row" );
				_rows.Add( row );
				for ( int i = 0; i < 3; i++ ) _cards.Add( row.AddChild( new SuperuserAssetPickerCard( this ) ) );
				_grid.SetChildIndex( _after, _grid.ChildrenCount - 1 );
			}
			_before.Style.Height = Sandbox.UI.Length.Pixels( first * stride );
			_after.Style.Height = Sandbox.UI.Length.Pixels( (total - first - visible) * stride );
			for ( int i = 0; i < _rows.Count; i++ )
			{
				_rows[i].SetClass( "hidden", i >= visible );
				_rows[i].Style.Height = Sandbox.UI.Length.Pixels( stride );
			}
			for ( int i = 0; i < shown; i++ )
			{
				var at = first * 3 + i;
				_cards[i].Show( at < items.Count ? items[at] : null, thumb );
			}
		}
		// A failed or cancelled image leaves its icon visible and releases the slot just like a successful load.
		if ( _loading is null || _loading.IsCompleted )
		{
			while ( _nextImage < shown )
			{
				_loading = _cards[_nextImage++].StartThumbnail();
				if ( _loading is not null ) break;
			}
		}
		var tip = "";
		for ( int i = 0; i < shown && tip == ""; i++ ) tip = _cards[i].HoverPath();
		_tip.SetClass( "hidden", tip == "" );
		if ( tip != "" && _tip.Text != tip ) _tip.Text = tip;
	}
}
