/// <summary>
/// CAnticheat's weapons window (Options, Weapons, Open): the weapons this server has, by pack, a page of 20 rows from
/// the host (canticheat.weapons). A search filters as you type and shows the matching weapons under their packs; a
/// pack's name opens it with all its weapons. Each pack and weapon takes Full checks, Basic checks or Ignored, a
/// weapon's own choice wins over its pack's, and Reset puts one (or, from the bar, every choice) back to default.
/// Changes run /acweapon on the host with the menu's feedback and Undo; seeing it needs canticheat.view, changing
/// admin.settings.edit.
/// </summary>
public sealed class CAnticheatWeaponsPanel : Sandbox.UI.Panel
{
	public const string StyleSheetPath = "Modules/CAnticheat/UI/CAnticheatWeapons.scss";
	const int Rows = 20;
	const float TypingSeconds = 0.25f;

	SuperuserWindow _window;
	SuperuserTextField _field;
	SuperuserButton _back;
	SuperuserButton _resetAll;
	Sandbox.UI.Label _heading;
	Sandbox.UI.Label _status;
	SuperuserPager _pager;
	Sandbox.UI.Panel _list;
	List<CAnticheatWeaponRow> _rows = new List<CAnticheatWeaponRow>();
	SuperuserMenuQuery _query = new SuperuserMenuQuery();
	string _typed = "";
	float _typedAt = -1f;
	int _version = -1;
	int _stamp = -1;
	bool _asked = true;
	bool _canChange;

	/// <summary>Opens the window (or brings it forward when it is open) from any panel inside the menu.</summary>
	public static void Open( Sandbox.UI.Panel anyPanel )
	{
		var root = SuperuserMenuSections.Root( anyPanel );
		if ( root is null ) return;
		foreach ( var child in root.Children )
		{
			if ( child is not SuperuserWindow existing || !existing.HasClass( "ac-weapons-window" ) ) continue;
			if ( existing.IsMinimised ) existing.ToggleMinimised();
			root.SetChildIndex( existing, root.ChildrenCount - 1 );
			return;
		}

		var window = new SuperuserWindow( SuperuserLocale.Text( "CAnticheat weapons" ), "superuser/windows/canticheat-weapons.json", 620, 360, 860, 580, true );
		window.AddClass( "ac-weapons-window" );
		window.StyleSheet.Load( StyleSheetPath );
		var panel = window.Body.AddChild( new CAnticheatWeaponsPanel( window ) );
		System.Action close = () => { window.Delete( true ); };
		window.AddClose( close );
		SuperuserMenuSections.Adopt( anyPanel, window );
		panel.FocusSearch();
	}

	CAnticheatWeaponsPanel( SuperuserWindow window )
	{
		_window = window;
		AddClass( "ac-weapons" );
		_query.List = "canticheat.weapons";
		var intro = AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Full checks: every shot check, statistics too. Basic checks: rule checks only. Ignored: no shot check looks at it. Banned: not allowed on this server. A weapon's own choice wins over its pack's." ) ) );
		intro.AddClass( "ac-weapons-intro" );
		Bar();
		_heading = AddChild( new Sandbox.UI.Label( "" ) );
		_heading.AddClass( "ac-weapons-heading" );
		_list = AddChild<Sandbox.UI.Panel>( "ac-weapons-list superuser-scroll" );
		for ( int i = 0; i < Rows; i++ ) _rows.Add( _list.AddChild( new CAnticheatWeaponRow( this ) ) );
		var footer = AddChild<Sandbox.UI.Panel>( "ac-weapons-footer" );
		_status = SuperuserText.Clip( footer.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Loading weapons..." ) ) ) );
		_status.AddClass( "ac-weapons-status" );
		_pager = footer.AddChild( new SuperuserPager() );
		System.Action<int> turn = page => { Ask( _query.Key, _query.Search, page ); };
		_pager.Changed = turn;
	}

	void Bar()
	{
		var bar = AddChild<Sandbox.UI.Panel>( "ac-weapons-bar" );
		System.Action back = () => { OpenPack( "" ); };
		_back = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "All packs" ), "secondary", back ) );
		var arrow = SuperuserIcons.Add( _back, "arrow-left" );
		arrow.Style.MarginRight = 6;
		_back.SetChildIndex( arrow, 0 );
		_back.AddClass( "hidden" );
		var well = bar.AddChild<Sandbox.UI.Panel>( "superuser-search-field" );
		SuperuserIcons.Add( well, "search" );
		_field = well.AddChild( new SuperuserTextField() );
		_field.AddClass( "superuser-search" );
		_field.Placeholder = SuperuserLocale.Text( "Search weapons and packs" );
		_field.MaxLength = SuperuserMenuQuery.MostSearch;
		System.Action reset = ResetAll;
		_resetAll = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Reset all" ), "destructive", reset ) );
	}

	public void FocusSearch() => _field.Focus();

	/// <summary>Shows a pack with its weapons ("" the list of packs).</summary>
	public void OpenPack( string id )
	{
		_field.Text = "";
		_typed = "";
		_typedAt = -1f;
		Ask( id ?? "", "", 0 );
	}

	void Ask( string pack, string search, int page )
	{
		_query.Key = pack;
		_query.Search = search;
		_query.Page = Math.Max( 0, page );
		_asked = true;
		_back.SetClass( "hidden", pack == "" );
	}

	/// <summary>A row's pick: <paramref name="state"/> full, basic, ignored or default, for a pack or a weapon.</summary>
	public void Choose( bool pack, string id, string name, string state )
	{
		if ( !_canChange || id == "" ) return;
		var target = pack ? "pack:" + id : id;
		var words = state == "default" ? "default" : state == CAnticheatWeapons.Ignored || state == CAnticheatWeapons.Banned ? state : state + " checks";
		var line = "acweapon " + SuperuserMenuLines.Quote( target ) + " " + state;
		var done = (pack ? "Pack " : "") + name + ": " + words;
		if ( !pack || id != "sandbox" || state != CAnticheatWeapons.Banned )
		{
			SuperuserMenuSections.Change( this, line, done, "" );
			return;
		}

		// Sandbox's own pack holds the stock guns every player starts with: ask first (the rows show the host's state
		// again meanwhile, so a cancel leaves nothing picked)
		_stamp = -1;
		_asked = true;
		System.Action confirmed = () => { SuperuserMenuSections.Change( this, line, done, "" ); };
		SuperuserModal.Confirm( this, SuperuserLocale.Text( "Ban Sandbox's own weapons?" ),
			SuperuserLocale.Text( "Every stock weapon goes: players can't spawn or hold them and their hits do nothing, unless a weapon has its own choice. Players exempt from CAnticheat keep them." ),
			SuperuserLocale.Text( "Ban them" ), confirmed );
	}

	void ResetAll()
	{
		if ( !_canChange ) return;
		System.Action confirmed = () => { SuperuserMenuSections.Change( this, "acweapon all default", SuperuserLocale.Text( "Every weapon choice is back to default" ), "" ); };
		SuperuserModal.Confirm( this, SuperuserLocale.Text( "Reset every weapon choice?" ),
			SuperuserLocale.Text( "Every pack and weapon goes back to default and the weapon settings decide alone. Undo puts back at most eight choices." ),
			SuperuserLocale.Text( "Reset all" ), confirmed );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _window.IsMinimised || _window.HasClass( "passive" ) ) return;
		var text = _field.Text ?? "";
		if ( text != _typed )
		{
			_typed = text;
			_typedAt = RealTime.Now;
		}

		if ( _typedAt > 0f && RealTime.Now - _typedAt >= TypingSeconds )
		{
			_typedAt = -1f;
			Ask( _query.Key, _typed.Trim().ToLowerInvariant(), 0 );
		}

		var data = SuperuserMenuSections.Data( this );
		if ( !_asked && data.Version() == _version ) return;
		_asked = false;
		_version = data.Version();
		var canChange = data.Has( SuperuserPermissions.SettingsEdit );
		var changed = canChange != _canChange;
		_canChange = canChange;
		_resetAll.SetEnabled( canChange, SuperuserLocale.Text( "Changing weapons needs admin.settings.edit." ) );
		if ( canChange ) _resetAll.Tooltip = SuperuserLocale.Text( "Every pack and weapon back to default: the weapon settings decide alone." );
		Show( data.Page( _query ), changed );
	}

	void Show( SuperuserMenuPage page, bool force )
	{
		if ( page is null || (page.Stamp == _stamp && !force) ) return;
		_stamp = page.Stamp;
		if ( page.State == "pending" && page.Items.Count == 0 )
		{
			_status.Text = SuperuserLocale.Text( "Loading weapons..." );
			return;
		}

		if ( page.State == "failed" && page.Items.Count == 0 )
		{
			_status.Text = SuperuserLocale.Text( "The server didn't send its weapons: " ) + page.Problem;
			return;
		}

		var opened = _query.Key != "";
		for ( int i = 0; i < _rows.Count; i++ )
		{
			CAnticheatWeaponRow row = _rows[i];
			row.Show( i < page.Items.Count ? page.Items[i] as JsonObject : null, opened, _canChange );
		}

		_pager.Set( _query.Page, (page.Count + Rows - 1) / Rows );
		_heading.Text = opened && page.Items.Count > 0 ? Heading( page.Items[0] as JsonObject )
			: SuperuserLocale.Text( _query.Search == "" ? "Weapon packs reported by the server" : "Server weapons matching your search" );
		_status.Text = Status( page );
		if ( _query.Page == 0 ) _list.ScrollOffset = Vector2.Zero;
	}

	string Heading( JsonObject pack )
	{
		var title = CAnticheatUi.Text( pack, "title" );
		return title == "" ? "" : SuperuserLocale.Format( "Pack: {0}", title, null, null );
	}

	string Status( SuperuserMenuPage page )
	{
		if ( page.Count == 0 )
		{
			if ( _query.Search != "" ) return SuperuserLocale.Text( _query.Key == "" ? "No server weapons or packs match this search." : "No weapons in this pack match this search." );
			return SuperuserLocale.Text( "No weapons yet: they show once the game lists them or a player holds one." );
		}

		if ( _query.Key == "" && _query.Search == "" ) return page.Count == 1 ? SuperuserLocale.Text( "1 pack" ) : SuperuserLocale.Format( "{0} packs", page.Count.ToString(), null, null );
		return _query.Search != "" ? SuperuserLocale.Text( "Matching weapons, under their packs" ) : SuperuserLocale.Text( "Weapons in this pack" );
	}
}
