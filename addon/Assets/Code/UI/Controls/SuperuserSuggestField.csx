/// <summary>
/// A field that suggests as you type: 120 ms after the last key (and once when it gets the focus while empty, so the
/// owner can offer its defaults) it asks its owner (<see cref="Asked"/>) and shows a scrolling list: a picture
/// (a player's avatar, or a line icon), the name with the typed
/// part in full white, and a second line. Answers for older text are ignored. Up and Down move the highlight, Enter or
/// Tab pick it, Escape closes the list (and only that); the mouse picks too. Enter with no list hands over the text
/// (<see cref="Entered"/>). The picked name stays in the field when <see cref="KeepText"/>, else the field clears.
/// The rows come from the owner, so anything can be suggested (players, commands, ranks).
/// </summary>
public sealed class SuperuserSuggestField : Sandbox.UI.Panel
{
	const string StyleSheetPath = "/Code/UI/Controls/SuperuserSuggestField.scss";
	const float Delay = 0.12f;
	const int RuleHeight = 35;
	const int RuleWindow = 14;

	SuperuserUserPickerField _field;
	SuperuserPopover _popover;
	Sandbox.UI.Panel _list;
	List<SuperuserSuggestion> _items = new List<SuperuserSuggestion>();
	List<Sandbox.UI.Panel> _rows = new List<Sandbox.UI.Panel>();
	int _highlight = -1;
	string _typed = "";
	float _typedAt = -1f;
	string _asked;
	string _source;
	bool _focused;
	List<SuperuserSuggestion> _available;
	List<SuperuserSuggestion> _added;
	SuperuserSuggestion _custom;
	int _selectable;
	float _ruleWidth;
	Sandbox.UI.Panel _ruleRows;
	int _firstRow;
	bool _reveal;

	/// <summary>Told the text to suggest for (trimmed; "" when the field took the focus empty); answer with <see cref="Show"/>.</summary>
	public System.Action<string> Asked { get; set; }

	/// <summary>Told the row picked.</summary>
	public System.Action<SuperuserSuggestion> Picked { get; set; }

	/// <summary>Told the text (trimmed) when Enter is pressed with no row to pick.</summary>
	public System.Action<string> Entered { get; set; }

	/// <summary>Optional owner dismissal, e.g. a command palette that leaves with the suggestion list.</summary>
	public System.Action Escaped { get; set; }

	/// <summary>Shown when the owner has nothing for the text.</summary>
	public string Empty { get; set; } = "Nothing matches";

	/// <summary>Whether the picked name stays in the field (a choice shown); false clears it for the next one.</summary>
	public bool KeepText { get; set; }

	/// <summary>
	/// Whether Enter picks the highlighted row (true) or always closes the list and tells <see cref="Entered"/> the text
	/// (false: a command bar, where Enter runs the line and Tab completes).
	/// </summary>
	public bool EnterPicks { get; set; } = true;

	/// <summary>Allow adjacent controls (e.g. Add) to receive the first click while suggestions are open.</summary>
	public bool PassOutsideClicks { get; set; }

	/// <summary>What the list opens under (null: the field itself). A command bar puts it under the whole bar, so the usage line under its field stays in view.</summary>
	public Sandbox.UI.Panel ListAnchor { get; set; }

	/// <summary>Where the caret is in <see cref="Text"/> (characters from the start).</summary>
	public int Caret => _field.CaretPosition;

	public SuperuserSuggestField( string placeholder )
	{
		Empty = SuperuserLocale.Text( "Nothing matches" );
		AddClass( "superuser-suggest" );
		StyleSheet.Load( StyleSheetPath );
		SuperuserIcons.Add( this, "search" ).AddClass( "suggest-search-icon" );
		_field = AddChild( new SuperuserUserPickerField() );
		_field.AddClass( "superuser-field" );
		_field.AddClass( "suggest-field" );
		_field.Placeholder = placeholder ?? "";
		System.Func<string, bool> keys = Key;
		_field.Keys = keys;
	}

	/// <summary>The text typed.</summary>
	public string Text
	{
		get => _field.Text ?? "";
		set
		{
			_field.Text = value ?? "";
			_field.CaretPosition = _field.Text.Length;
			_typed = _field.Text;
			_typedAt = -1f;
		}
	}

	/// <summary>Takes at most <paramref name="most"/> characters.</summary>
	public void Limit( int most ) => _field.MaxLength = most;

	/// <summary>The grey words shown while the field is empty.</summary>
	public string Placeholder
	{
		get => _field.Placeholder;
		set => _field.Placeholder = value ?? "";
	}

	public bool IsOpen => _popover is not null && _popover.IsOpen;

	/// <summary>The row a Tab would complete, never a stale result from the previous input.</summary>
	public SuperuserSuggestion Highlighted => IsOpen && _highlight >= 0 && Text == _source ? _items[_highlight] : null;

	/// <summary>Whether the inner text field currently owns keyboard focus.</summary>
	public bool HasFieldFocus => _field.HasFocus;

	public void FocusField()
	{
		_field.Focus();
	}
	/// <summary>Gives the keyboard back: a field taken out of the panel tree keeps the focus (and every key) otherwise.</summary>
	public void BlurField()
	{
		// Hiding a suggestion list must not clear focus from the search field filtering it.
		if ( _field.HasFocus ) _field.Blur();
	}

	/// <summary>The owner's rows for <paramref name="asked"/>. An answer for text no longer typed is ignored.</summary>
	public void Show( string asked, List<SuperuserSuggestion> items )
	{
		if ( (asked ?? "") != _asked || Text != _source ) return;
		_items.Clear();
		if ( items is not null )
		{
			for ( int i = 0; i < items.Count && _items.Count < SuperuserCompletion.MaximumZones; i++ )
				if ( items[i] is not null ) _items.Add( items[i] );
		}
		_selectable = _items.Count;
		_highlight = _selectable > 0 ? 0 : -1;
		Build();
	}

	/// <summary>Opt into synchronous, compact completion. The owner supplies two ordered groups and clears the text on a successful pick.</summary>
	public void SetRuleChoices( List<SuperuserSuggestion> available, List<SuperuserSuggestion> added )
	{
		var enabling = _available is null && available is not null;
		_available = available;
		_added = added;
		if ( available is null )
		{
			if ( IsOpen ) Close();
			return;
		}
		// An arriving host update must not undo an explicit Escape.
		if ( IsOpen || (enabling && HasFieldFocus) ) Lookup( Text );
	}

	void MatchRules( List<SuperuserSuggestion> choices )
	{
		foreach ( var choice in choices )
		{
			if ( _asked == "" || choice.Name.IndexOf( _asked, System.StringComparison.OrdinalIgnoreCase ) >= 0 ||
				choice.Key.IndexOf( _asked, System.StringComparison.OrdinalIgnoreCase ) >= 0 ) _items.Add( choice );
		}
	}

	void ShowRules()
	{
		_items.Clear();
		MatchRules( _available );
		_selectable = _items.Count;
		MatchRules( _added );
		if ( _items.Count == 0 && _asked != "" )
		{
			if ( _custom is null ) _custom = new SuperuserSuggestion();
			_custom.Key = _asked;
			_custom.Name = SuperuserLocale.Format( "Add \"{0}\" as custom class", _asked, null, null );
			_custom.Icon = "add";
			_items.Add( _custom );
			_selectable = 1;
		}
		_highlight = _selectable > 0 ? 0 : -1;
		Build();
	}

	void FitRules()
	{
		var width = MathF.Max( 280f, Box.Rect.Width * ScaleFromScreen );
		if ( MathF.Abs( width - _ruleWidth ) < 0.5f ) return;
		_ruleWidth = width;
		_popover.Style.Width = Sandbox.UI.Length.Pixels( width );
	}

	// A full host catalog can be much larger than the command palette. Only build the visible rows
	// plus overscan. Keep the scrolling parent and its scrollbar alive while moving this window.
	void WindowRules()
	{
		var top = (int)(_list.ScrollOffset.y * ScaleFromScreen / RuleHeight);
		var first = Math.Clamp( top / 4 * 4 - 4, 0, Math.Max( 0, _items.Count - RuleWindow ) );
		if ( first == _firstRow ) return;
		_firstRow = first;
		_ruleRows.DeleteChildren( true );
		_rows.Clear();
		if ( first > 0 ) Spacer( first );
		var end = Math.Min( first + RuleWindow, _items.Count );
		for ( int i = first; i < end; i++ ) _rows.Add( AddRow( _ruleRows, i, _items[i] ) );
		if ( end < _items.Count ) Spacer( _items.Count - end );
		MarkHighlight();
	}

	void Spacer( int count )
	{
		var space = _ruleRows.AddChild<Sandbox.UI.Panel>( "rule-spacer" );
		space.Style.Height = Sandbox.UI.Length.Pixels( count * RuleHeight );
	}

	void RevealRule()
	{
		var height = _list.Box.Rect.Height;
		_reveal = height <= 0f;
		if ( _reveal ) return;
		var top = _highlight * RuleHeight * ScaleToScreen;
		var bottom = top + RuleHeight * ScaleToScreen;
		var offset = _list.ScrollOffset;
		if ( top < offset.y ) offset.y = top;
		else if ( bottom > offset.y + height ) offset.y = bottom - height;
		else return;
		_list.ScrollOffset = offset;
		WindowRules();
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( _available is null || e.MouseButton != MouseButtons.Left || IsOpen ) return;
		_field.Focus();
		Lookup( Text );
	}

	public override void Tick()
	{
		base.Tick();
		var text = _field.Text ?? "";
		var focused = _field.HasFocus;
		if ( _available is not null )
		{
			if ( !focused && IsOpen && !_popover.HasHovered ) Close();
			if ( focused && ((!_focused && !IsOpen) || text != _typed || (IsOpen && text != _source)) ) Lookup( text );
			_focused = focused;
			if ( IsOpen )
			{
				FitRules();
				if ( _reveal ) RevealRule();
				if ( _items.Count > RuleWindow ) WindowRules();
			}
			return;
		}
		// Debounced: strings compared, nothing made until typing stops
		if ( text != _typed )
		{
			_typed = text;
			_typedAt = RealTime.Now;
		}
		if ( PassOutsideClicks && !focused && IsOpen && !_popover.HasHovered ) Close();
		if ( focused && !_focused && text.Trim() == "" ) Lookup( "" );
		_focused = focused;
		if ( _typedAt < 0f || RealTime.Now - _typedAt < Delay ) return;
		_typedAt = -1f;
		// Leading spaces go; a trailing one stays ("kick " asks for the next argument, not "kick" again)
		Lookup( text.TrimStart() );
	}

	public void Lookup( string typed )
	{
		if ( typed == "" && !_field.HasFocus )
		{
			Close();
			return;
		}
		_source = Text;
		_typed = _source;
		_typedAt = -1f;
		_asked = typed;
		_highlight = -1;
		if ( _available is not null )
		{
			_focused = HasFieldFocus;
			_asked = typed.Trim();
			ShowRules();
			return;
		}
		var asked = Asked;
		if ( asked is not null ) asked.Invoke( typed );
	}

	// The list under the field: the rows, or the empty line
	void Build()
	{
		if ( !IsOpen )
		{
			var anchor = ListAnchor;
			_popover = SuperuserPopover.Below( anchor is not null && anchor.IsValid() ? anchor : this );
			_popover.AddClass( "suggest-popover" );
			if ( _available is not null )
			{
				_popover.AddClass( "rule-popover" );
				_popover.Gap = 4f;
				// A press on the scrollbar or a disabled row should not give up the keyboard.
				System.Action focus = FocusField;
				_popover.AddEventListener( "onmousedown", focus );
				_ruleWidth = 0f;
				FitRules();
			}
			if ( PassOutsideClicks ) _popover.Layer.AddClass( "submenu-layer" );
			_popover.Layer.Escaped = Escaped;
			_popover.StyleSheet.Load( StyleSheetPath );
			_list = _popover.AddChild<Sandbox.UI.Panel>( "suggest-list superuser-scroll" );
		}
		_list.DeleteChildren( true );
		_list.ScrollOffset = Vector2.Zero;
		_rows.Clear();
		_firstRow = 0;
		_reveal = false;
		if ( _items.Count == 0 )
		{
			_list.AddChild( new Sandbox.UI.Label( Empty ) ).AddClass( "suggest-state" );
			return;
		}
		if ( _available is not null )
		{
			_ruleRows = _list.AddChild<Sandbox.UI.Panel>( "rule-window" );
			_firstRow = -1;
			WindowRules();
			return;
		}
		for ( int i = 0; i < _items.Count; i++ ) _rows.Add( AddRow( _list, i, _items[i] ) );
		MarkHighlight();
	}

	Sandbox.UI.Panel AddRow( Sandbox.UI.Panel parent, int index, SuperuserSuggestion item )
	{
		var row = parent.AddChild<Sandbox.UI.Panel>( "suggest-row" );
		var rule = _available is not null;
		if ( rule ) row.Style.Height = Sandbox.UI.Length.Pixels( RuleHeight );
		if ( rule && SuperuserIcons.Glyph( item.Icon ) == "" )
			row.AddChild( new Sandbox.UI.IconPanel( "build" ) ).AddClass( "suggest-icon rule-wrench" );
		else if ( (item.Picture ?? "") != "" )
		{
			var picture = row.AddChild<Sandbox.UI.Panel>( "suggest-picture" );
			picture.SetClass( "round", item.Round );
			picture.Style.SetBackgroundImage( item.Picture );
		}
		else SuperuserIcons.Add( row, (item.Icon ?? "") != "" ? item.Icon : "search" ).AddClass( "suggest-icon" );
		var words = row.AddChild<Sandbox.UI.Panel>( "suggest-words" );
		var name = words.AddChild<Sandbox.UI.Panel>( "suggest-name superuser-clip-joined" );
		var text = item.Name ?? "";
		var at = _asked == "" || item == _custom ? -1 : rule ? text.IndexOf( _asked, System.StringComparison.OrdinalIgnoreCase )
			: text.ToLowerInvariant().IndexOf( _asked.ToLowerInvariant() );
		var length = _asked.Length;
		if ( at < 0 ) name.AddChild( new Sandbox.UI.Label( text ) );
		else
		{
			if ( at > 0 ) name.AddChild( new Sandbox.UI.Label( text.Substring( 0, at ) ) );
			name.AddChild( new Sandbox.UI.Label( text.Substring( at, length ) ) ).AddClass( "matched" );
			if ( at + length < text.Length ) name.AddChild( new Sandbox.UI.Label( text.Substring( at + length ) ) );
		}
		var sub = rule && item != _custom ? item.Key : item.Sub;
		if ( (sub ?? "") != "" ) SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( sub ) ) ).AddClass( "suggest-sub" );
		if ( index >= _selectable )
		{
			row.AddClass( "added" );
			row.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Added" ), "rule-added" ) );
			return row;
		}
		System.Action pick = () => Pick( index );
		row.AddEventListener( "onclick", pick );
		return row;
	}

	void MarkHighlight()
	{
		for ( int i = 0; i < _rows.Count; i++ ) _rows[i].SetClass( "highlight", i + _firstRow == _highlight );
	}

	bool Key( string button )
	{
		if ( button == "pad_enter" ) button = "enter";
		// Enter and Tab can arrive before Tick, or while the previous list is still visible during debounce.
		// Synchronous owners can supply the new selection now; older results never become a pick.
		if ( button == "tab" || button == "up" || button == "down" || (button == "enter" && EnterPicks) )
		{
			var raw = Text;
			if ( raw != _typed || _typedAt >= 0f || (IsOpen && raw != _source) || (_available is not null && !IsOpen) ) Lookup( raw.TrimStart() );
		}
		var open = IsOpen;
		if ( button == "escape" )
		{
			var escaped = Escaped;
			if ( escaped is null && !open && _typedAt < 0f && Text == _typed ) return false;
			SuperuserEscape.Take();
			Close();
			if ( escaped is not null ) escaped();
			return true;
		}
		if ( button == "down" || button == "up" )
		{
			if ( Highlighted is null ) return open;
			var step = button == "down" ? 1 : -1;
			_highlight = Math.Clamp( _highlight + step, 0, _selectable - 1 );
			MarkHighlight();
			if ( _available is not null )
			{
				RevealRule();
				return true;
			}
			var view = _list.Box.Rect;
			var rect = _rows[_highlight].Box.Rect;
			var offset = _list.ScrollOffset;
			if ( rect.Top < view.Top ) offset.y -= view.Top - rect.Top;
			else if ( rect.Bottom > view.Bottom ) offset.y += rect.Bottom - view.Bottom;
			_list.ScrollOffset = offset;
			return true;
		}
		if ( button == "enter" || button == "tab" )
		{
			if ( Highlighted is not null && (button == "tab" || EnterPicks) )
			{
				Pick( _highlight );
				return true;
			}
			if ( _available is not null && open ) return true;
			if ( button == "tab" ) return open;
			_typedAt = -1f;
			Close();
			var entered = Entered;
			if ( entered is not null ) entered.Invoke( (_field.Text ?? "").Trim() );
			return true;
		}
		return false;
	}

	void Pick( int index )
	{
		if ( Highlighted is null || index < 0 || index >= _selectable ) return;
		var item = _items[index];
		if ( _available is null )
		{
			Close();
			_field.Text = KeepText ? item.Name ?? "" : "";
			_typed = _field.Text;
			_typedAt = -1f;
		}
		var picked = Picked;
		if ( picked is not null ) picked.Invoke( item );
	}

	/// <summary>Closes the list.</summary>
	public void Close()
	{
		if ( IsOpen ) _popover.Close();
		_popover = null;
		_ruleRows = null;
		_asked = null;
		_source = null;
		_typedAt = -1f;
		_typed = Text;
		_rows.Clear();
		_highlight = -1;
	}

	/// <summary>Moves the highlight as Up/Down would and picks as Enter would (probes): "down", "up", "enter", "tab", "escape".</summary>
	public bool Press( string button ) => Key( button );
}
