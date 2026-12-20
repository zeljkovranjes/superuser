/// <summary>Single-line styled text. The native entry owns selection, IME and scrolling; edits are one undo step.</summary>
public sealed class SBStyleInput : Sandbox.UI.Panel
{
	public const string Sheet = "/Code/UI/SBreen/SBStyleInput.scss";
	const int Limit = 512;
	SuperuserCodeEntry _entry;
	SBStyleInputTools _tools;
	SBStyleInputHints _hints;
	SBStyleInputMenu _menu;
	Sandbox.UI.Label _measure;
	int[] _colors = new int[Limit];
	string _last = "";
	int _from;
	int _to;
	int _anchor;
	int _tip;
	bool _browse;

	public string Value => _entry.Source;
	public string RankColor { get; set; } = "#FFFFFF";
	public System.Action<string> Changed { get; set; }
	bool Showing => _menu is not null && _menu.Open;

	public SBStyleInput()
	{
		AddClass( "sb-style-input" );
		StyleSheet.Load( Sheet );
		var bar = AddChild<Sandbox.UI.Panel>( "style-bar" );
		_entry = bar.AddChild( new SuperuserCodeEntry() );
		_entry.AddClass( "style-field" );
		_entry.Placeholder = SuperuserLocale.Text( "Type text or [ for effects" );
		_entry.IsCode = false;
		_entry.AllowEmojiReplace = false;
		_entry.MostLength = Limit;
		_entry.MaxLength = Limit;
		System.Func<string, bool> key = Key;
		_entry.Keys = key;
		System.Action<string> refused = text => TooLong();
		_entry.Refused = refused;
		System.Action browse = Browse;
		bar.AddChild( new SuperuserIconButton( "code", SuperuserLocale.Text( "Browse effects" ), "Ctrl+Space", browse ) );
		_tools = AddChild( new SBStyleInputTools( this ) );
	}

	public void Set( string source )
	{
		HideHints();
		_tools.Dismiss();
		_last = SingleLine( source ?? "" );
		_entry.LoadText( _last );
		_entry.PutCaret( _entry.TextLength );
		Remember();
		Paint();
	}

	static string SingleLine( string text )
	{
		// Keep joiners inside emoji. Strip controls from public output at the renderer, not from the draft.
		if ( text.Length > Limit ) text = text.Substring( 0, char.IsHighSurrogate( text[Limit - 1] ) ? Limit - 1 : Limit );
		return text.Replace( "\r\n", " " ).Replace( '\r', ' ' ).Replace( '\n', ' ' );
	}

	public void FocusField()
	{
		_entry.FocusEditor();
	}

	void TooLong()
	{
		SuperuserToasts.Show( this, SuperuserLocale.Text( "Styled text can contain up to 512 characters including tags." ), "warn", "", null );
	}

	// Native selection uses graphemes. Source, syntax spans and history use UTF-16. Ask the engine for the
	// boundary only on non-trivial text, without disturbing the direction or visibility of the live selection.
	Sandbox.UI.Label Measure( string text )
	{
		if ( _measure is null )
		{
			_measure = AddChild( new Sandbox.UI.Label( "", "style-measure" ) );
			_measure.Tokenize = false;
		}
		if ( _measure.Text != text ) _measure.Text = text;
		return _measure;
	}

	int SourceOffset( int index )
	{
		if ( index == 0 || _entry.TextLength == Value.Length ) return index;
		if ( index == _entry.TextLength ) return Value.Length;
		var label = Measure( Value );
		label.SetSelection( 0, index );
		return label.GetSelectedText().Length;
	}

	int ElementOffset( int offset )
	{
		if ( offset == 0 || _entry.TextLength == Value.Length ) return offset;
		if ( offset == Value.Length ) return _entry.TextLength;
		return Measure( Value.Substring( 0, offset ) ).TextLength;
	}

	// Tool buttons and color pickers take focus. Keep the last range, including a backwards drag.
	void Remember()
	{
		_anchor = _entry.SelectionFrom;
		_tip = _entry.SelectionTo;
		_from = SourceOffset( _anchor );
		_to = _anchor == _tip ? _from : SourceOffset( _tip );
	}

	public void SelectText( int start, int end )
	{
		HideHints();
		FocusField();
		if ( start == end ) _entry.PutCaret( ElementOffset( start ) );
		else _entry.SelectRange( ElementOffset( start ), ElementOffset( end ) );
		Remember();
	}

	void Replace( int start, int end, string text, int select, int count )
	{
		if ( !_entry.ReplaceRange( start, end, text ) ) { TooLong(); return; }
		SelectText( select, select + count );
		Publish();
	}

	/// <summary>An empty paired tag wraps the selection or leaves the caret in its body. Other snippets replace it.</summary>
	public void Insert( string snippet )
	{
		if ( string.IsNullOrEmpty( snippet ) ) return;
		if ( snippet.Length > Limit ) { TooLong(); return; }
		if ( _entry.HasFocus ) Remember();
		var text = SingleLine( snippet );
		if ( text.StartsWith( "[" ) && text.EndsWith( "][/]" ) )
		{
			var open = text.Substring( 0, text.Length - 3 );
			Replace( _from, _to, open + Value.Substring( _from, _to - _from ) + "[/]", _from + open.Length, _to - _from );
		}
		else Replace( _from, _to, text, _from + text.Length, 0 );
	}

	public void InsertColor( string color )
	{
		if ( _entry.HasFocus ) Remember();
		_hints ??= new SBStyleInputHints();
		_hints.Find( Value, _from );
		if ( (_hints.ColorSlot || _hints.Head) && _to <= _hints.End ) Complete( color, "" );
		else Insert( "[" + color + "][/]" );
	}

	public void HideHints()
	{
		if ( Showing ) _menu.Dismiss();
		_menu = null;
	}

	void Browse()
	{
		SelectText( _from, _to );
		Lookup( true );
	}

	void Lookup( bool explicitRequest )
	{
		_hints ??= new SBStyleInputHints();
		_hints.Find( Value, _from );
		_browse = explicitRequest && (_from != _to || _hints.Rows.Count == 0);
		if ( _browse ) _hints.Find( "[", 1 );
		if ( _hints.Rows.Count == 0 || !explicitRequest && _from != _to ) { HideHints(); return; }
		if ( !Showing )
		{
			System.Action<int> pick = Accept;
			_menu = new SBStyleInputMenu( _entry, pick );
		}
		_menu.Show( _hints.Rows, RankColor );
	}

	void Accept( int index )
	{
		if ( !Showing || Value != _last || index < 0 || index >= _hints.Rows.Count ) return;
		if ( _entry.HasFocus && (_anchor != _entry.SelectionFrom || _tip != _entry.SelectionTo) ) { HideHints(); return; }
		var item = _hints.Rows[index];
		if ( _browse )
		{
			var tag = Tag( item.Name, item.Parameters );
			Insert( "[" + tag + "]" + (Standalone( item.Name ) ? "" : "[/]") );
		}
		else Complete( item.Name, item.Parameters );
	}

	static bool Standalone( string name ) => name == "/" || name == "dots" || name == "stars" || name == "...." || name == "****";

	static string Tag( string name, string args )
	{
		if ( args == "" || Standalone( name ) ) return name;
		return name + (args.StartsWith( ":" ) || args.StartsWith( "=" ) ? "" : " ") + args;
	}

	void Complete( string token, string args )
	{
		var start = _hints.Start;
		var end = Math.Max( _to, _hints.End );
		var text = token;
		var move = 0;
		if ( _hints.Pair )
		{
			text = Tag( token, args ) + "]";
			if ( !Standalone( token ) ) { text += "[/]"; move = -3; }
		}
		else if ( _hints.Head && end < Value.Length && Value[end] == ']' ) move = 1;
		Replace( start, end, text, start + text.Length + move, 0 );
		if ( token.EndsWith( "=" ) && !Showing ) Lookup( false );
	}

	bool Key( string key )
	{
		if ( key == "escape" || key == "onescape" )
		{
			if ( Value != _last ) Refresh();
			if ( !Showing ) return false;
			SuperuserEscape.Take();
			HideHints();
			return true;
		}
		if ( key == "ctrl+z" || key == "ctrl+y" || key == "ctrl+shift+z" )
		{
			HideHints();
			var before = Value;
			if ( key == "ctrl+z" ) _entry.UndoStep();
			else _entry.RedoStep();
			if ( before != Value && Value.Length != _entry.TextLength )
			{
				var suffix = SuperuserCodeHistory.CommonSuffix( before, Value, Math.Min( before.Length, Value.Length ) );
				_entry.PutCaret( ElementOffset( Value.Length - suffix ) );
			}
			Remember();
			Publish();
			return true;
		}
		if ( key == "ctrl+space" ) { Refresh(); Browse(); return true; }
		if ( key != "up" && key != "down" && key != "tab" && key != "enter" && key != "pad_enter" ) return false;
		// Enter or Tab can arrive in the same frame as the last typed character.
		Refresh();
		if ( !Showing ) return false;
		if ( key == "up" || key == "down" ) _menu.Move( key == "up" ? -1 : 1 );
		else Accept( _menu.Index );
		return true;
	}

	void Publish()
	{
		if ( _last == Value ) return;
		_last = Value;
		Paint();
		var changed = Changed;
		if ( changed is not null ) changed( _last );
	}

	void Refresh()
	{
		var edited = _last != Value;
		if ( edited && Value.Length > Limit )
		{
			// IME and drag/drop changes can bypass the entry's paste guard.
			Set( _last );
			TooLong();
			return;
		}
		if ( edited && (Value.Contains( "\r" ) || Value.Contains( "\n" )) ) _entry.Rewrite( SingleLine( Value ) );
		if ( !edited && _anchor == _entry.SelectionFrom && _tip == _entry.SelectionTo ) return;
		Remember();
		if ( _from != _to || !_entry.HasFocus ) HideHints();
		else if ( (edited || Showing) && (Value.Contains( "[" ) || Value.Contains( "{" )) ) Lookup( false );
		else HideHints();
		Publish();
	}

	public override void Tick()
	{
		base.Tick();
		if ( _entry.HasFocus || Value != _last ) Refresh();
		if ( !Showing ) return;
		if ( !_entry.HasFocus && !_menu.Hovered ) HideHints();
		else _menu.Update();
	}

	public override void OnDeleted()
	{
		HideHints();
		_tools.Dismiss();
		base.OnDeleted();
	}

	// Paint runs directly on the entry label. No mirrored line, HTML interpretation or scroll synchronization.
	void Paint()
	{
		var text = Value;
		var tag = false;
		var variable = false;
		var tone = 0;
		for ( int i = 0; i < text.Length; i++ )
		{
			var c = text[i];
			if ( !tag && i + 1 < text.Length && (c == '[' && text[i + 1] == '[' || c == '^' && text[i + 1] == '^') )
			{
				_colors[i] = 0;
				i++;
				_colors[i] = 0;
				continue;
			}
			if ( !tag && c == '^' && i + 1 < text.Length && char.IsDigit( text[i + 1] ) )
			{
				_colors[i] = 6;
				i++;
				_colors[i] = 6;
				continue;
			}
			if ( c == '[' ) { tag = true; variable = false; tone = 7; }
			if ( c == '{' ) variable = true;
			if ( tag && c == ' ' ) tone = 8;
			if ( tag && (c == ':' || c == '=' || c == '#') ) tone = 4;
			_colors[i] = variable ? 2 : tag ? tone : 0;
			if ( c == '}' ) variable = false;
			if ( c == ']' && tag ) { _colors[i] = 7; tag = false; variable = false; }
		}
		_entry.Paint( _colors, 0 );
	}
}
