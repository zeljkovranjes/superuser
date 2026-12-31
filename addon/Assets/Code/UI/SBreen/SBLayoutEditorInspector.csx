/// <summary>Edits the local layout only. The host owns validation, simulation and publishing.</summary>
public sealed class SBLayoutEditorInspector : Sandbox.UI.Panel
{
	SBScoreboardLayout _draft;
	SBLayoutEditor _owner;
	SuperuserDropdown _section, _theme;
	Sandbox.UI.Panel _properties;
	SuperuserTextField _title, _header, _footer;
	SuperuserModal _dialog;
	SBLayoutEditorColumns _columns;
	Dictionary<string, Sandbox.UI.Panel> _rows = new Dictionary<string, Sandbox.UI.Panel>();
	Dictionary<string, Sandbox.UI.Label> _labels = new Dictionary<string, Sandbox.UI.Label>();
	Dictionary<string, SuperuserIconButton> _eyes = new Dictionary<string, SuperuserIconButton>();
	Dictionary<string, SuperuserIconButton> _up = new Dictionary<string, SuperuserIconButton>();
	Dictionary<string, SuperuserIconButton> _down = new Dictionary<string, SuperuserIconButton>();

	public SBLayoutEditorInspector( SBLayoutEditor owner )
	{
		_owner = owner;
		AddClass( "layout-inspector" );
		_section = AddChild( new SuperuserDropdown() );
		_section.Add( "layout", SuperuserLocale.Text( "Layout & text" ) );
		_section.Add( "appearance", SuperuserLocale.Text( "Typography & colors" ) );
		_section.Add( "effects", SuperuserLocale.Text( "Borders & effects" ) );
		_section.Add( "columns", SuperuserLocale.Text( "Columns" ) );
		_section.Add( "behavior", SuperuserLocale.Text( "Players & interaction" ) );
		_section.Set( "layout", false );
		System.Action<string> pick = section => { Pull(); BuildSection(); };
		_section.Changed = pick;
		_properties = AddChild<Sandbox.UI.Panel>( "layout-properties superuser-scroll" );
		_properties.CanDragScroll = false;
	}

	public void ReadDraft( SBScoreboardLayout draft )
	{
		_draft = draft;
		_columns = new SBLayoutEditorColumns( draft.Columns, SBScoreboardLayout.ColumnKeys() );
		BuildSection();
	}

	void BuildSection()
	{
		_theme = null;
		_title = null;
		_header = null;
		_footer = null;
		_rows.Clear();
		_labels.Clear();
		_eyes.Clear();
		_up.Clear();
		_down.Clear();
		_properties.DeleteChildren( true );
		_properties.ScrollOffset = Vector2.Zero;
		switch ( _section.Value )
		{
			case "layout": Geometry(); break;
			case "appearance": Appearance(); break;
			case "effects": Effects(); break;
			case "behavior": Behavior(); break;
			case "columns": Columns(); break;
		}
	}

	public void ShowTheme()
	{
		if ( _theme is not null ) _theme.Set( _draft.Theme, false );
	}

	public void Pull()
	{
		if ( _title is null || (_title.Text == _draft.Title && _header.Text == _draft.Header && _footer.Text == _draft.Footer) ) return;
		_draft.Title = _title.Text ?? "";
		_draft.Header = _header.Text ?? "";
		_draft.Footer = _footer.Text ?? "";
		_owner.Edited( true );
	}

	Sandbox.UI.Panel Line( string title )
	{
		var row = _properties.AddChild<Sandbox.UI.Panel>( "layout-line" );
		var text = SuperuserLocale.Text( title );
		SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( text, "layout-key" ) ) ).Tooltip = text;
		return row;
	}

	SuperuserDropdown Choice( string title, string value, string options, System.Action<string> assign, bool visual )
	{
		var menu = Line( title ).AddChild( new SuperuserDropdown() );
		foreach ( var part in options.Split( ',' ) )
		{
			var pair = part.Split( ':' );
			menu.Add( pair[0], pair.Length == 2 ? SuperuserLocale.Text( pair[1] ) : pair[0] );
		}
		menu.Set( value, false );
		System.Action<string> change = next => { assign( next ); _owner.Edited( visual ); };
		menu.Changed = change;
		return menu;
	}

	SuperuserScrubField Numeric( string title, int value, int min, int max, string unit, System.Action<int> assign )
	{
		var scrub = Line( title ).AddChild( new SuperuserScrubField { TrackDrag = true } );
		scrub.Build( min, max, 1, value, unit, false );
		System.Action<float> change = next => { assign( (int)next ); _owner.Edited( true ); };
		scrub.Changed = change;
		return scrub;
	}

	void Flag( string title, bool value, System.Action<bool> assign )
	{
		var toggle = Line( title ).AddChild( new SuperuserToggle() );
		toggle.Set( value, false );
		System.Action<bool> change = next => { assign( next ); _owner.Edited( true ); };
		toggle.Changed = change;
	}

	Sandbox.UI.Panel ColorWell( string title, string value, System.Action<string> assign )
	{
		var row = Line( title );
		System.Action<string> change = hex => { assign( hex ); _owner.Edited( true ); };
		SBRecordFieldEditor.ColorField( row, value, change );
		return row;
	}

	SuperuserTextField TextField( string title, string value, int limit )
	{
		var row = Line( title );
		var field = SuperuserSearchInput.Plain( row, SuperuserLocale.Text( title ), "{server}  {map}  {count}  {max}", limit );
		field.Text = value;
		return field;
	}

	void Heading( string title )
	{
		SuperuserSectionHeader.Add( _properties, SuperuserLocale.Text( title ) );
	}

	void Geometry()
	{
		System.Action<string> theme = value => { _draft.Theme = value; };
		_theme = Choice( "Layout", _draft.Theme, "native:Gamemode,sandbox:Sandbox,custom:Custom", theme, false );
		SuperuserScrubField rowSize = null;
		System.Action<string> density = value =>
		{
			if ( value == _draft.Density ) return;
			_draft.Density = value;
			_draft.RowHeight = value == "compact" ? 32 : 40;
			rowSize.Build( 24, 96, 1, _draft.RowHeight, "px", false );
		};
		Choice( "Density", _draft.Density, "compact:Compact,cozy:Cozy", density, true );
		System.Action<int> width = value => { _draft.Width = value; };
		System.Action<int> height = value => { _draft.Height = value; };
		System.Action<int> padding = value => { _draft.Padding = value; };
		System.Action<int> spacing = value => { _draft.Spacing = value; };
		System.Action<int> row = value => { _draft.RowHeight = value; };
		Numeric( "Width", _draft.Width, 320, 1600, "px", width );
		Numeric( "Max height", _draft.Height, 200, 1200, "px", height );
		Numeric( "Padding", _draft.Padding, 0, 40, "px", padding );
		Numeric( "Spacing", _draft.Spacing, 0, 24, "px", spacing );
		rowSize = Numeric( "Row height", _draft.RowHeight, 24, 96, "px", row );
		Heading( "Header & footer" );
		_title = TextField( "Title", _draft.Title, 80 );
		_header = TextField( "Header", _draft.Header, 128 );
		_footer = TextField( "Footer", _draft.Footer, 128 );
		_properties.AddChild( new Sandbox.UI.Label( "{server}  {map}  {count}  {max}", "layout-tokens" ) );
	}

	void Appearance()
	{
		System.Action<string> font = value => { _draft.Font = value; };
		System.Action<int> size = value => { _draft.FontSize = value; };
		System.Action<int> weight = value => { _draft.Weight = value; };
		Choice( "Font", _draft.Font, "Inter,Roboto,Poppins,Arial,Consolas", font, true );
		Numeric( "Size", _draft.FontSize, 10, 32, "px", size );
		Numeric( "Weight", _draft.Weight, 100, 900, "", weight );
		Heading( "Palette" );
		System.Action<string> foreground = value => { _draft.Foreground = value; };
		System.Action<string> accent = value => { _draft.Accent = value; };
		System.Action<string> rows = value => { _draft.RowColor = value; };
		System.Action<string> background = value => { _draft.Background = value; };
		ColorWell( "Text", _draft.Foreground, foreground );
		ColorWell( "Accent", _draft.Accent, accent );
		ColorWell( "Rows", _draft.RowColor, rows );
		ColorWell( "Background", _draft.Background, background );
		var last = _draft.Gradient == "" ? _draft.Accent : _draft.Gradient;
		Sandbox.UI.Panel stop = null;
		System.Action<bool> gradient = on => { _draft.Gradient = on ? last : ""; stop.SetClass( "layout-hidden", !on ); };
		Flag( "Gradient", _draft.Gradient != "", gradient );
		System.Action<string> color = value => { _draft.Gradient = value; last = value; };
		stop = ColorWell( "End color", last, color );
		stop.SetClass( "layout-hidden", _draft.Gradient == "" );
	}

	void Effects()
	{
		System.Action<int> border = value => { _draft.Border = value; };
		System.Action<int> radius = value => { _draft.Radius = value; };
		System.Action<string> color = value => { _draft.BorderColor = value; };
		System.Action<int> shadow = value => { _draft.Shadow = value; };
		System.Action<int> blur = value => { _draft.Blur = value; };
		System.Action<int> dim = value => { _draft.Dim = value; };
		System.Action<bool> particles = value => { _draft.Particles = value; };
		Numeric( "Border", _draft.Border, 0, 8, "px", border );
		ColorWell( "Border color", _draft.BorderColor, color );
		Numeric( "Radius", _draft.Radius, 0, 40, "px", radius );
		Numeric( "Shadow", _draft.Shadow, 0, 48, "px", shadow );
		Heading( "Backdrop" );
		Numeric( "Blur", _draft.Blur, 0, 24, "px", blur );
		Numeric( "Dim", _draft.Dim, 0, 90, "%", dim );
		Flag( "Particles", _draft.Particles, particles );
	}

	void Behavior()
	{
		var sort = Line( "Sort by" ).AddChild( new SuperuserDropdown() );
		sort.Add( "native", SuperuserLocale.Text( "Gamemode" ) );
		for ( int i = 0; i < _columns.Count; i++ )
		{
			var id = _columns.At( i );
			if ( id == "avatar" || id == "actions" || id == "mute" ) continue;
			sort.AddWithHint( id, ColumnTitle( id ), _columns.Caption( id ) );
		}
		sort.Set( _draft.Sort, false );
		System.Action<string> order = value => { _draft.Sort = value; _owner.Edited( true ); };
		sort.Changed = order;
		System.Action<string> group = value => { _draft.Group = value; };
		System.Action<string> prefixes = value => { _draft.Prefixes = value; };
		System.Action<bool> search = value => { _draft.Search = value; };
		System.Action<bool> friends = value => { _draft.Friends = value; };
		Choice( "Group by", _draft.Group, "none:None,team:Team,rank:Rank,friends:Friends", group, true );
		Choice( "Prefixes", _draft.Prefixes, "auto:Automatic,rank:Rank only,plain:Plain", prefixes, true );
		Flag( "Search", _draft.Search, search );
		Flag( "Friend indicators", _draft.Friends, friends );
		Heading( "Interaction" );
		System.Action<string> mode = value => { _draft.Mode = value; };
		System.Action<string> cursor = value => { _draft.Cursor = value; };
		System.Action<string> left = value => { _draft.Left = value; };
		System.Action<string> right = value => { _draft.Right = value; };
		var actions = "card:Player card,menu:Actions,profile:Profile,none:None";
		Choice( "Tab key", _draft.Mode, "hold:Hold,toggle:Toggle,tap:Tap or hold", mode, false );
		Choice( "Cursor", _draft.Cursor, "auto:Automatic,right:Right-click,smart:Smart", cursor, false );
		Choice( "Left click", _draft.Left, actions, left, false );
		Choice( "Right click", _draft.Right, actions, right, false );
	}

	void Columns()
	{
		for ( int i = 0; i < _columns.Count; i++ ) ColumnRow( _columns.At( i ) );
		RefreshColumns();
	}

	string ColumnTitle( string id )
	{
		if ( id == "steamid" ) return "Steam ID";
		if ( id == "ratio" ) return "K/D";
		return SuperuserLocale.Text( id.Substring( 0, 1 ).ToUpperInvariant() + id.Substring( 1 ) );
	}

	void ColumnRow( string id )
	{
		var row = _properties.AddChild<Sandbox.UI.Panel>( "layout-line layout-column" );
		_rows[id] = row;
		System.Action visible = () => { _columns.Toggle( id ); RefreshColumns(); _owner.Edited( true ); };
		_eyes[id] = row.AddChild( new SuperuserIconButton( "eye", "", "", visible ) );
		_labels[id] = SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( "", "layout-key" ) ) );
		_labels[id].Tokenize = false;
		_labels[id].IsRich = false;
		System.Action rename = () => { RenameColumn( id ); };
		row.AddChild( new SuperuserIconButton( "edit", SuperuserLocale.Text( "Rename heading" ), "", rename ) );
		System.Action up = () => { MoveColumn( id, -1 ); };
		System.Action down = () => { MoveColumn( id, 1 ); };
		_up[id] = row.AddChild( new SuperuserIconButton( "chevron-up", SuperuserLocale.Text( "Move up" ), "", up ) );
		_down[id] = row.AddChild( new SuperuserIconButton( "chevron-down", SuperuserLocale.Text( "Move down" ), "", down ) );
	}

	void MoveColumn( string id, int step )
	{
		_columns.Move( id, step );
		RefreshColumns();
		_owner.Edited( true );
	}

	void RefreshColumns()
	{
		for ( int i = 0; i < _columns.Count; i++ )
		{
			var id = _columns.At( i );
			var visible = _columns.Visible( id );
			_properties.SetChildIndex( _rows[id], i );
			_rows[id].SetClass( "omitted", !visible );
			_eyes[id].SetIcon( visible ? "eye" : "eye-off" );
			_eyes[id].Rename( SuperuserLocale.Text( visible ? "Hide column" : "Show column" ) );
			_eyes[id].SetEnabled( !_columns.Required( id ), SuperuserLocale.Text( "Keep at least one column visible." ) );
			_up[id].SetEnabled( i > 0, SuperuserLocale.Text( "First column" ) );
			_down[id].SetEnabled( i + 1 < _columns.Count, SuperuserLocale.Text( "Last column" ) );
			_labels[id].Text = _columns.Caption( id ) == "" ? ColumnTitle( id ) : _columns.Caption( id );
			_labels[id].Tooltip = ColumnTitle( id );
		}
	}

	void RenameColumn( string id )
	{
		var modal = SuperuserModal.Open( this, "sm", SuperuserLocale.Text( "Rename heading" ), ColumnTitle( id ) );
		_dialog = modal;
		var field = SuperuserSearchInput.Plain( modal.Body, ColumnTitle( id ), SuperuserLocale.Text( "Leave empty to restore the original heading" ), 24 );
		field.Text = _columns.Caption( id );
		var error = modal.Body.AddChild( new Sandbox.UI.Label( "", "modal-text" ) );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		System.Action rename = () =>
		{
			if ( !IsValid || IsDeleting ) { modal.Close(); return; }
			if ( !_columns.Rename( id, field.Text ?? "" ) ) { error.Text = SuperuserLocale.Text( "Avoid commas, colons and line breaks." ); return; }
			RefreshColumns();
			_owner.Edited( true );
			modal.Close();
		};
		modal.AddAction( SuperuserLocale.Text( "Rename" ), "primary", rename );
		field.Focus();
	}

	public override void OnDeleted()
	{
		if ( _dialog is not null && _dialog.IsValid() ) _dialog.Close();
		base.OnDeleted();
	}
}
