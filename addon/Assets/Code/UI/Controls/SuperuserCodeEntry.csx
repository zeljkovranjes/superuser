/// <summary>
/// The code editor's text: a multi-line text entry (selecting, pasting, the caret and scrolling to the caret are the
/// engine's own) that edits the way a code editor does when <see cref="IsCode"/>: Enter keeps the line's indent (one
/// more after a {, and a } typed on an empty line steps back), brackets and quotes close themselves (typing the closer
/// steps over it), Backspace between an empty pair takes both, Tab and Shift+Tab indent the selected lines, and the
/// common IDE keys (<see cref="SuperuserCodeLineEdits"/>): Ctrl+D duplicate, Ctrl+Shift+K delete, Alt+Up/Down move the
/// lines; Ctrl+Enter / Ctrl+Shift+Enter a new line below / above; Ctrl+X / Ctrl+C with nothing selected take the whole
/// line; Home to the first non-blank (again: the line's start), End; Ctrl+Left / Ctrl+Right by word (Shift selects);
/// Ctrl+Backspace / Ctrl+Delete by word; Ctrl+A all; Ctrl+Z undo, Ctrl+Y / Ctrl+Shift+Z redo (its own history,
/// <see cref="SuperuserCodeHistory"/>). Colours what it shows (<see cref="Paint"/>: a class per character, with bits
/// for underlined errors and marked matches). Keys the editor takes first go to <see cref="Keys"/> ("ctrl+f",
/// "escape", ...). Places are character offsets in <see cref="Source"/>.
/// </summary>
public sealed class SuperuserCodeEntry : SuperuserEntry
{
	/// <summary>Bits over a character's class in <see cref="Paint"/>: an error's underline, a find match, the current match or a matching bracket.</summary>
	public const int ErrorBit = 16;
	public const int MatchBit = 32;
	public const int CurrentBit = 64;

	public const string Indent = "\t";

	/// <summary>Code editing (indents, pairs); off for a one-line entry (find, replace) that only wants <see cref="Keys"/>.</summary>
	public bool IsCode { get; set; } = true;

	/// <summary>Gets each key with its modifiers ("ctrl+shift+f"); true when it took the key.</summary>
	public System.Func<string, bool> Keys { get; set; }

	/// <summary>The most characters a paste may make the text (0: <see cref="SuperuserUiLimits.MostCodeLength"/>); a longer paste is refused before the engine's entry gets it.</summary>
	public int MostLength { get; set; }

	/// <summary>Told the text of a refused paste.</summary>
	public System.Action<string> Refused { get; set; }

	Sandbox.UI.Label _label;
	SuperuserCodeHistory _history = new SuperuserCodeHistory();
	bool _swallowSpace;
	// Ctrl+Enter was taken: the line break the same key types next is not typed again
	bool _swallowNewLine;
	// An Escape went on up past it: the panels above blur the focus on the way, so it takes it back next tick
	bool _refocus;
	// The whole line Ctrl+C / Ctrl+X last put on the clipboard with nothing selected ("" for none)
	string _lineCopy = "";
	Dictionary<int, Sandbox.UI.Styles> _styles = new Dictionary<int, Sandbox.UI.Styles>();
	// The text's colour for each class a language's highlighter gives (0 plain; VS Code's Dark+ order)
	List<Color> _colours = new List<Color>();
	Color _error = new Color( 1f, 0.42f, 0.36f, 1f );
	Color _match = new Color( 0.98f, 0.69f, 0.01f, 0.28f );
	Color _current = new Color( 0.98f, 0.69f, 0.01f, 0.55f );

	public SuperuserCodeEntry()
	{
		AddClass( "code-entry" );
		foreach ( var child in Children )
		{
			if ( child is Sandbox.UI.Label label && child.HasClass( "content-label" ) ) _label = label;
		}
		var hexes = new List<string> { "#d4d4d4", "#569cd6", "#c586c0", "#b5cea8", "#ce9178", "#6a9955", "#dcdcaa", "#4ec9b0", "#9cdcfe", "#9cdcfe", "#4fc1ff", "#4fc1ff", "#d4d4d4" };
		foreach ( var hex in hexes ) _colours.Add( SuperuserColours.Parse( hex ) ?? Color.White );
		if ( _label is null ) return;
		_label.Tokenize = false;
		_label.SelectionColor = new Color( 0.16f, 0.37f, 0.77f, 0.55f );
	}

	/// <summary>How many classes <see cref="Paint"/> colours (0 to this less one; higher reads as 0).</summary>
	public int ClassCount => _colours.Count;

	/// <summary>Multi-line code: lines don't wrap.</summary>
	public void MakeCode()
	{
		Multiline = true;
		KeepLines();
	}

	// The entry sets its label to wrap when made multi-line; code scrolls sideways instead
	void KeepLines()
	{
		if ( _label is not null ) _label.Style.WhiteSpace = Sandbox.UI.WhiteSpace.Pre;
	}

	/// <summary>The whole text: what is saved, checked and searched.</summary>
	public string Source => _history.Text;

	/// <summary>Whether there is an edit to undo / redo (the entry's own history).</summary>
	public bool HasUndo => _history.CanUndo;
	public bool HasRedo => _history.CanRedo;

	// The engine edits graphemes. Parsing, history, highlight spans and all editor
	// callers use UTF-16. Measure only non-trivial strings, without touching the live selection.
	Sandbox.UI.Label _measure;
	Dictionary<int, int> _offsets;

	Sandbox.UI.Label Measure( string text )
	{
		if ( _measure is null )
		{
			_measure = AddChild( new Sandbox.UI.Label() );
			_measure.Style.Display = Sandbox.UI.DisplayMode.None;
			_measure.Tokenize = false;
			_measure.IsRich = false;
		}
		if ( _measure.Text != text ) _measure.Text = text;
		return _measure;
	}

	int SourceOffset( string text, int element )
	{
		if ( element <= 0 ) return 0;
		var length = TextLength;
		if ( element >= length ) return text.Length;
		if ( length == text.Length ) return element;
		if ( _offsets is null ) _offsets = new Dictionary<int, int>();
		if ( _offsets.ContainsKey( element ) ) return _offsets[element];
		var label = Measure( text );
		// Hidden labels never lay out a selection. RemoveText slices by grapheme
		// directly on StringInfo, even before layout. Keep the shorter side.
		var prefix = element <= length / 2;
		if ( prefix ) label.RemoveText( element, length - element );
		else label.RemoveText( 0, element );
		var offset = prefix ? label.Text.Length : text.Length - label.Text.Length;
		if ( _offsets.Count >= 32 ) _offsets.Clear();
		_offsets[element] = offset;
		return offset;
	}

	int ElementOffset( int offset )
	{
		if ( offset <= 0 ) return 0;
		var text = Text;
		var length = TextLength;
		if ( offset >= text.Length ) return length;
		if ( length == text.Length ) return offset;
		if ( _offsets is not null )
			foreach ( var element in _offsets.Keys ) if ( _offsets[element] == offset ) return element;
		return Measure( text.Substring( 0, offset ) ).TextLength;
	}

	// TextEntry owns graphemes, IME, hit testing and selection within the visible slice. History,
	// the caret and the selection anchor stay in document coordinates, even after scrolling away.
	Sandbox.UI.Panel _canvas;
	int _caret;
	int _anchor;
	int _shownCaret;
	int _shownStart;
	int _shownEnd;
	int _dragAnchor;
	int _dragWordEnd;
	bool _dragText;
	int _reveal;
	char _highSurrogate;
	float _widest;
	public bool Previewing { get; private set; }
	string _slice = "";
	float _line = 20f;
	float _height;
	float _scroll = float.NaN;
	const int Margin = 8;
	public SuperuserCodeTextLines Lines { get; private set; }
	public int WindowStart { get; private set; }
	public int FirstRow { get; private set; }
	public int EndRow { get; private set; }
	public float RowTop => FirstRow * _line;

	public void WindowLines()
	{
		Lines = new SuperuserCodeTextLines();
		// A non-scrolling parent keeps Label's local caret scroll from pulling the viewport
		// back to the selection when the user scrolls away. The canvas sets the scroll range.
		_canvas = AddChild<Sandbox.UI.Panel>();
		_canvas.Style.FlexShrink = 0;
		_canvas.Style.AlignItems = Sandbox.UI.Align.FlexStart;
		_label.Parent = _canvas;
		_label.Style.FlexShrink = 0;
	}

	public int CaretAt => Lines is null ? SourceOffset( Source, CaretPosition ) : _caret;
	bool RangeSelected => _label is not null && _label.SelectionStart != _label.SelectionEnd;
	public int SelectionFrom => Lines is not null ? Math.Min( _anchor, _caret ) : RangeSelected ? SourceOffset( Source, Math.Min( _label.SelectionStart, _label.SelectionEnd ) ) : CaretAt;
	public int SelectionTo => Lines is not null ? Math.Max( _anchor, _caret ) : RangeSelected ? SourceOffset( Source, Math.Max( _label.SelectionStart, _label.SelectionEnd ) ) : CaretAt;

	int Most => MostLength > 0 ? MostLength : SuperuserUiLimits.MostCodeLength;

	void RememberSelection()
	{
		_shownStart = _label.SelectionStart;
		_shownEnd = _label.SelectionEnd;
		_shownCaret = CaretPosition;
	}

	void ShowSelection()
	{
		var end = ElementOffset( _caret - WindowStart );
		_label.SetSelection( _anchor == _caret ? end : ElementOffset( _anchor - WindowStart ), end );
		CaretPosition = end;
		RememberSelection();
	}

	void ReadSelection( bool fresh = false )
	{
		if ( Lines is null || Previewing || (!fresh && _shownCaret == CaretPosition && _shownStart == _label.SelectionStart && _shownEnd == _label.SelectionEnd) ) return;
		_caret = WindowStart + SourceOffset( Text, CaretPosition );
		if ( !RangeSelected ) _anchor = _caret;
		else if ( fresh || _label.SelectionStart != _shownStart || _shownStart == _shownEnd )
			_anchor = WindowStart + SourceOffset( Text, _label.SelectionStart );
		RememberSelection();
		Reveal();
	}

	void Reveal()
	{
		var top = Lines.Row( _caret ) * _line;
		var y = ScrollOffset.y * ScaleFromScreen;
		var height = MathF.Max( _line, Box.RectInner.Height * ScaleFromScreen );
		if ( top < y || top + _line > y + height )
			ScrollOffset = new Vector2( ScrollOffset.x, (top < y ? top : top + _line - height) * ScaleToScreen );
		// ScrollIntoView compensates for pending scroll changes. Wait until the new
		// slice has actually been laid out before using its screen-space caret.
		_reveal = 2;
	}

	// Leave several lines on either side for native arrow movement and smooth wheel scrolling.
	// Rebase only when the margin is nearly exhausted, not on every scroll event.
	public bool UpdateWindow( bool changed )
	{
		if ( Previewing ) return false;
		ReadSelection();
		var scroll = ScrollOffset.y * ScaleFromScreen;
		var height = Box.Rect.Height * ScaleFromScreen;
		if ( !changed && scroll == _scroll && height == _height ) return false;
		_scroll = scroll;
		_height = height;
		var top = Math.Clamp( (int)(scroll / _line), 0, Lines.Count - 1 );
		var bottom = top + (int)MathF.Ceiling( height / _line ) + 1;
		if ( !changed && (FirstRow == 0 || FirstRow + 2 <= top) && (EndRow == Lines.Count || EndRow >= bottom + 2) ) return false;
		// A narrow slice must not pull the horizontal scrollbar back to the left.
		var width = _widest < 0f ? 0f : TextWidth * ScaleFromScreen;
		if ( width > 0f && width > _widest )
		{
			_widest = width;
			_canvas.Style.MinWidth = Sandbox.UI.Length.Pixels( width );
		}
		FirstRow = Math.Max( 0, top - Margin );
		EndRow = Math.Min( Lines.Count, bottom + Margin );
		WindowStart = Lines.Start( FirstRow );
		var end = EndRow == Lines.Count ? Source.Length : Lines.Start( EndRow ) - 1;
		_slice = Source.Substring( WindowStart, end - WindowStart );
		if ( _offsets is not null ) _offsets.Clear();
		_canvas.Style.Height = Sandbox.UI.Length.Pixels( Lines.Count * _line );
		_label.Style.MarginTop = Sandbox.UI.Length.Pixels( RowTop );
		if ( Text != _slice ) Text = _slice;
		ShowSelection();
		ClearUndoHistory();
		return true;
	}

	void UpdateLines( int start, int end, int caret, int anchor = -1 )
	{
		EndPreview();
		Lines.Change( Source, start, end );
		_caret = Math.Clamp( caret, 0, Source.Length );
		_anchor = anchor < 0 ? _caret : anchor;
		RememberSelection();
		Reveal();
		UpdateWindow( true );
	}

	/// <summary>Sets the whole text (cut at the most it may hold), the undo starting over.</summary>
	public void LoadText( string text )
	{
		text = Clean( text );
		if ( text.Length > Most ) text = text.Substring( 0, char.IsHighSurrogate( text[Most - 1] ) ? Most - 1 : Most );
		_history.Load( text );
		if ( Lines is null ) ShowText();
		else
		{
			EndPreview();
			_highSurrogate = (char)0;
			ScrollOffset = Vector2.Zero;
			Lines.Load( text );
			_caret = _anchor = 0;
			RememberSelection();
			// Restoring a file's saved caret can rebase again before its first layout.
			// Ignore the previous label's width until the new caret has been laid out.
			_widest = -1f;
			_canvas.Style.MinWidth = Sandbox.UI.Length.Pixels( 0 );
			UpdateWindow( true );
		}
		PutCaret( 0 );
		KeepLines();
	}

	// The entry shows the history's text (the engine's own undo is never used: its history is let go)
	void ShowText()
	{
		if ( _offsets is not null ) _offsets.Clear();
		if ( (Text ?? "") != _history.Text ) Text = _history.Text;
		ClearUndoHistory();
	}

	/// <summary>Selects <paramref name="start"/> to <paramref name="end"/>, the caret at the end.</summary>
	public void SelectRange( int start, int end )
	{
		if ( _label is null ) return;
		if ( Lines is not null )
		{
			EndPreview();
			_anchor = Math.Clamp( start, 0, Source.Length );
			_caret = Math.Clamp( end, 0, Source.Length );
			RememberSelection();
			Reveal();
			if ( !UpdateWindow( false ) ) ShowSelection();
			return;
		}
		start = ElementOffset( start );
		end = ElementOffset( end );
		_label.SetSelection( start, end );
		CaretPosition = end;
	}

	/// <summary>Puts the caret at <paramref name="at"/>, nothing selected.</summary>
	public void PutCaret( int at )
	{
		if ( Lines is not null ) { SelectRange( at, at ); return; }
		if ( _label is not null ) _label.SetSelection( 0, 0 );
		CaretPosition = ElementOffset( at );
	}

	/// <summary>Replaces <paramref name="start"/> to <paramref name="end"/> with <paramref name="text"/>, as one step undo takes back; refused (false) past the most it may hold.</summary>
	public bool ReplaceRange( int start, int end, string text )
	{
		text = Clean( text );
		start = Math.Clamp( start, 0, Source.Length );
		end = Math.Clamp( end, start, Source.Length );
		if ( Source.Length - (end - start) + text.Length > Most ) return false;
		_history.Edit( start, end, text, SuperuserCodeHistory.EditSingle, RealTime.Now );
		if ( Lines is not null ) UpdateLines( start, end, start + text.Length );
		else { ShowText(); PutCaret( start + text.Length ); }
		base.OnValueChanged();
		return true;
	}

	public void UndoStep() => Arrive( Source, _history.Undo() );

	public void RedoStep() => Arrive( Source, _history.Redo() );

	void Arrive( string old, int caret )
	{
		if ( caret < 0 ) return;
		if ( Lines is null ) { ShowText(); PutCaret( caret ); }
		else
		{
			var end = caret + old.Length - Source.Length;
			UpdateLines( SuperuserCodeHistory.CommonPrefix( old, Source, Math.Min( caret, end ) ), end, caret );
		}
		base.OnValueChanged();
	}

	/// <summary>The engine changed the shown text (typing, Backspace, Delete, a paste, a drop): the change goes into the history.</summary>
	public override void OnValueChanged()
	{
		if ( _offsets is not null ) _offsets.Clear();
		var text = Text ?? "";
		if ( Lines is null )
		{
			if ( text != Source ) _history.Become( text, SourceOffset( text, CaretPosition ), RealTime.Now );
		}
		else if ( text != _slice )
		{
			var caret = SourceOffset( text, CaretPosition );
			var suffix = SuperuserCodeHistory.CommonSuffix( _slice, text, text.Length - caret );
			var start = SuperuserCodeHistory.CommonPrefix( _slice, text, Math.Min( _slice.Length, text.Length ) - suffix );
			var end = _slice.Length - suffix;
			var insert = text.Substring( start, text.Length - suffix - start );
			var kind = SuperuserCodeHistory.EditSingle;
			if ( end == start && insert.Length == 1 && insert != " " && insert != "\n" && insert != "\t" ) kind = SuperuserCodeHistory.EditTyping;
			else if ( end == start + 1 && insert.Length == 0 ) kind = SuperuserCodeHistory.EditDeleting;
			_history.Edit( WindowStart + start, WindowStart + end, insert, kind, RealTime.Now );
			// Native move and copy drags leave the inserted text selected.
			var anchor = RangeSelected ? WindowStart + SourceOffset( text, _label.SelectionStart ) : -1;
			UpdateLines( WindowStart + start, WindowStart + end, WindowStart + caret, anchor );
		}
		base.OnValueChanged();
	}

	// Pasted text (Ctrl+V): line breaks as \n; a whole line copied with nothing selected goes in above the caret's line,
	// as an IDE does. A paste that would make the text longer than the most it may hold never reaches the engine's
	// entry (laying out a huge paste hangs the game)
	public override void InsertText( string text )
	{
		if ( Disabled || ReadOnly || string.IsNullOrEmpty( text ) ) return;
		// Drops move the native caret before calling InsertText, even if the document had a selection.
		BeginInput();
		text = Clean( text );
		// The engine indexes selections by text element, but the limit counts UTF-16 units.
		var available = Most - Source.Length + SelectionTo - SelectionFrom;
		if ( text.Length > available )
		{
			var refused = Refused;
			if ( refused is not null ) refused.Invoke( text );
			return;
		}

		if ( IsCode && _lineCopy != "" && text == _lineCopy && SelectionFrom == SelectionTo )
		{
			var at = CaretAt;
			var lineStart = SuperuserCodeText.LineStart( Source, at );
			if ( ReplaceRange( lineStart, lineStart, text ) ) PutCaret( at + text.Length );
			return;
		}

		if ( ClippedSelection ) { ReplaceRange( SelectionFrom, SelectionTo, text ); return; }
		base.InsertText( text );
	}

	/// <summary>Makes the text <paramref name="text"/> as one undoable step, changing only what differs and keeping the caret near where it was.</summary>
	public void Rewrite( string text )
	{
		text = Clean( text );
		var now = Source;
		if ( now == text ) return;
		var caret = CaretAt;
		var most = Math.Min( now.Length, text.Length );
		var suffix = SuperuserCodeHistory.CommonSuffix( now, text, most );
		var prefix = SuperuserCodeHistory.CommonPrefix( now, text, most - suffix );
		if ( !ReplaceRange( prefix, now.Length - suffix, text.Substring( prefix, text.Length - suffix - prefix ) ) ) return;
		PutCaret( caret <= prefix ? caret : Math.Clamp( caret + text.Length - now.Length, 0, text.Length ) );
	}

	/// <summary>Where <paramref name="at"/> is drawn now, in screen pixels (a caret's box); empty before the text is laid out.</summary>
	public Rect RectAt( int at )
	{
		if ( _label is null || _label.Box.Rect.Width <= 0f ) return new Rect( 0, 0, 0, 0 );
		if ( Lines is not null && (at < WindowStart || at > WindowStart + _slice.Length) ) return new Rect( 0, 0, 0, 0 );
		return _label.GetCaretRect( ElementOffset( at - WindowStart ) );
	}

	/// <summary>The place under <paramref name="screen"/> (screen pixels; the nearest on that line), or -1.</summary>
	public int OffsetAt( Vector2 screen )
	{
		if ( _label is null ) return -1;
		var element = _label.GetCharacterAtScreenPosition( screen );
		return element < 0 ? -1 : WindowStart + SourceOffset( Text, element );
	}

	/// <summary>
	/// Colours places <paramref name="from"/> on: <paramref name="keys"/> holds a class per character (0 to
	/// <see cref="ClassCount"/> less one) with <see cref="ErrorBit"/>, <see cref="MatchBit"/> and
	/// <see cref="CurrentBit"/> over it; the rest of the text stays plain. One style per look, made once.
	/// </summary>
	public void Paint( int[] keys, int from )
	{
		if ( _label is null ) return;
		_label.ClearStyleSpans();
		from -= WindowStart;
		var length = Math.Min( keys.Length, Source.Length - from );
		var run = 0;
		for ( int i = 1; i <= length; i++ )
		{
			if ( i < length && keys[i] == keys[run] ) continue;
			_label.SetStyleSpan( from + run, from + i, StyleOf( keys[run] ) );
			run = i;
		}
	}

	/// <summary>How wide the text is laid out (screen pixels; the longest line).</summary>
	public float TextWidth => _label is null ? 0f : _label.Box.Rect.Width;

	Sandbox.UI.Styles StyleOf( int key )
	{
		if ( _styles.ContainsKey( key ) ) return _styles[key];
		var style = new Sandbox.UI.Styles();
		var kind = key & 15;
		style.FontColor = _colours[kind < _colours.Count ? kind : 0];
		if ( (key & ErrorBit) != 0 )
		{
			style.TextDecorationLine = Sandbox.UI.TextDecoration.Underline;
			style.TextDecorationColor = _error;
		}
		if ( (key & CurrentBit) != 0 ) style.BackgroundColor = _current;
		else if ( (key & MatchBit) != 0 ) style.BackgroundColor = _match;
		_styles[key] = style;
		return style;
	}

	/// <summary>
	/// The engine's Escape: offered to <see cref="Keys"/> as "onescape"; what they don't take goes on up (the menu's
	/// Esc backs out one level) with the focus kept, instead of the engine's entry blurring and swallowing it.
	/// </summary>
	protected override void OnEscape( Sandbox.UI.PanelEvent e )
	{
		var keys = Keys;
		if ( keys is not null && keys.Invoke( "onescape" ) )
		{
			e.StopPropagation();
			SuperuserEscape.Take();
			return;
		}
		_refocus = true;
	}

	bool _requestedFocus;

	public bool CancelFocus()
	{
		var pending = _requestedFocus;
		_requestedFocus = false;
		_refocus = false;
		return pending;
	}

	public override void Tick()
	{
		base.Tick();
		_requestedFocus = false;
		if ( _reveal > 0 && --_reveal == 0 )
		{
			if ( _widest < 0f ) _widest = 0f;
			var rect = Previewing ? _label.GetCaretRect( CaretPosition ) : RectAt( _caret );
			if ( rect.Height > 0f ) ScrollIntoView( rect );
		}
		if ( !_refocus ) return;
		_refocus = false;
		FocusEditor();
	}

	// A late file load or Escape can arrive after Studio closed or the menu was detached.
	public void FocusEditor()
	{
		Sandbox.UI.Panel at = this;
		for ( int level = 0; at is not null && level < SuperuserUiLimits.MostDepth; level++ )
		{
			if ( at.IsDeleting || at.HasClass( "hidden" ) ) return;
			if ( at is SuperuserMenuRoot root )
			{
				if ( root.IsOpen && root.Parent is not null ) _requestedFocus = Focus();
				return;
			}
			at = at.Parent;
		}
	}

	public override void OnDeleted()
	{
		AcceptsFocus = false;
		if ( CancelFocus() || HasFocus ) Blur();
		base.OnDeleted();
	}

	bool ClippedSelection => Lines is not null && _anchor != _caret && (SelectionFrom < WindowStart || SelectionTo > WindowStart + _slice.Length);

	// TextEntry keeps a temporary copy of this slice during composition. Never interpret
	// its preview as a change to the source, or replace the slice until it is restored.
	protected override void OnEvent( Sandbox.UI.PanelEvent e )
	{
		if ( Lines is null || (e.Name != "onimestart" && e.Name != "onime" && e.Name != "onimeend") )
		{
			base.OnEvent( e );
			return;
		}
		if ( !Previewing && e.Name != "onimeend" )
		{
			BeginInput();
			Reveal();
		}
		base.OnEvent( e );
		Previewing = e.Name == "onime" && !Disabled && !ReadOnly && !string.IsNullOrEmpty( (string)e.Value );
		if ( _offsets is not null ) _offsets.Clear();
		if ( Previewing ) _reveal = 2;
		else RememberSelection();
	}

	void EndPreview()
	{
		if ( Previewing ) OnEvent( new Sandbox.UI.PanelEvent( "onimeend", this ) );
	}

	void BeginInput()
	{
		if ( Lines is null ) return;
		EndPreview();
		ReadSelection();
		if ( _caret < WindowStart || _caret > WindowStart + _slice.Length ) SelectRange( _anchor, _caret );
	}

	protected override void OnBlur( Sandbox.UI.PanelEvent e )
	{
		EndPreview();
		base.OnBlur( e );
	}

	static bool OnScrollbar( Sandbox.UI.Panel target ) => target is Sandbox.UI.ScrollBar || target.Parent is Sandbox.UI.ScrollBar;

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		if ( Lines is null || e.Button != "mouseleft" || OnScrollbar( e.Target ) )
		{
			base.OnMouseDown( e );
			return;
		}
		EndPreview();
		ReadSelection();
		var anchor = _anchor;
		var single = e.ClickCount == 1;
		// A drag from a clipped range would hand only part of the selection to the OS.
		// Treat the press as the start of a fresh selection instead.
		if ( single && !e.HasShift && ClippedSelection ) _label.SetSelection( 0, 0 );
		base.OnMouseDown( e );
		ReadSelection( true );
		if ( single && e.HasShift ) { _anchor = anchor; ShowSelection(); }
		_dragText = single && !e.HasShift && RangeSelected;
		_dragAnchor = _anchor;
		_dragWordEnd = e.ClickCount == 2 ? _caret : -1;
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		ReadSelection();
	}

	protected override void OnDragSelect( Sandbox.UI.SelectionEvent e )
	{
		if ( Lines is null || _dragText || OnScrollbar( e.Target ) ) { base.OnDragSelect( e ); return; }
		// A rebase moves the label beneath the original mouse position. Both ends
		// of the initial word (or the single press) stay in document coordinates.
		if ( _dragWordEnd >= 0 )
		{
			var at = _label.GetLetterAtScreenPosition( e.EndPoint );
			var left = WindowStart + SourceOffset( Text, at ) < _dragAnchor;
			_label.SelectWord( left ? at : at - 1 );
			var edge = WindowStart + SourceOffset( Text, left ? _label.SelectionStart : _label.SelectionEnd );
			SelectRange( left ? _dragWordEnd : _dragAnchor, left ? edge : Math.Max( _dragWordEnd, edge ) );
			return;
		}
		base.OnDragSelect( e );
		ReadSelection();
		_anchor = _dragAnchor;
		ShowSelection();
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		_swallowNewLine = false;
		if ( Previewing && (e.Button == "backspace" || e.Button == "delete" || e.Button == "escape") ) EndPreview();
		ReadSelection();
		var name = (e.HasCtrl ? "ctrl+" : "") + (e.HasAlt ? "alt+" : "") + (e.HasShift ? "shift+" : "") + e.Button;
		var keys = Keys;
		if ( keys is not null && keys.Invoke( name ) )
		{
			if ( e.Button == "space" ) _swallowSpace = true;
			// A completion accepted on Enter must not also insert a line break.
			if ( IsCode && (e.Button == "enter" || e.Button == "pad_enter") ) _swallowNewLine = true;
			e.StopPropagation = true;
			return;
		}
		if ( Lines is not null )
		{
			if ( name == "ctrl+a" || name == "ctrl+home" || name == "ctrl+end" || name == "ctrl+shift+home" || name == "ctrl+shift+end" )
			{
				if ( name == "ctrl+a" ) SelectRange( 0, Source.Length );
				else if ( e.HasShift ) Extend( e.Button == "home" ? 0 : Source.Length );
				else PutCaret( e.Button == "home" ? 0 : Source.Length );
				e.StopPropagation = true;
				return;
			}
			if ( ClippedSelection && (name == "left" || name == "right") )
			{
				PutCaret( name == "left" ? SelectionFrom : SelectionTo );
				e.StopPropagation = true;
				return;
			}
			if ( ClippedSelection && !ReadOnly && !Disabled && (e.Button == "delete" || e.Button == "backspace") )
			{
				ReplaceRange( SelectionFrom, SelectionTo, "" );
				e.StopPropagation = true;
				return;
			}
		}
		if ( IsCode && !Disabled && !ReadOnly && CodeKey( e, name ) )
		{
			e.StopPropagation = true;
			return;
		}
		// Mouse presses and bare modifiers arrive here before the click. They must
		// not scroll the old caret into view underneath the pointer.
		var button = e.Button;
		if ( !Previewing && (button == "left" || button == "right" || button == "up" || button == "down"
			|| button == "home" || button == "end" || button == "backspace" || button == "delete") ) BeginInput();
		base.OnButtonTyped( e );
		ReadSelection();
	}

	// Tab, Backspace between a pair, the line keys and the moves; true when it took the key
	bool CodeKey( Sandbox.UI.ButtonEvent e, string name )
	{
		if ( e.Button == "tab" && !e.HasCtrl )
		{
			var from = SelectionFrom;
			var to = SelectionTo;
			if ( from == to && !e.HasShift ) ReplaceRange( from, to, Indent );
			else IndentLines( from, to, e.HasShift );
			return true;
		}
		if ( e.Button == "backspace" && !e.HasCtrl && SelectionFrom == SelectionTo && DeletePair() ) return true;
		return LineKey( name ) || MoveKey( name );
	}

	// The line operations, undo and redo
	bool LineKey( string name )
	{
		var text = Source;
		var from = SelectionFrom;
		var to = SelectionTo;
		var caret = CaretAt;
		switch ( name )
		{
			case "ctrl+d": Use( SuperuserCodeLineEdits.Duplicate( text, from, to ) ); return true;
			case "ctrl+shift+k": Use( SuperuserCodeLineEdits.Delete( text, from, to ) ); return true;
			case "alt+up": Use( SuperuserCodeLineEdits.Move( text, from, to, true ) ); return true;
			case "alt+down": Use( SuperuserCodeLineEdits.Move( text, from, to, false ) ); return true;
			case "ctrl+enter":
			case "ctrl+pad_enter":
				Use( SuperuserCodeLineEdits.NewLineBelow( text, caret, Indent ) );
				_swallowNewLine = true;
				return true;
			case "ctrl+shift+enter":
			case "ctrl+shift+pad_enter":
				Use( SuperuserCodeLineEdits.NewLineAbove( text, caret ) );
				_swallowNewLine = true;
				return true;
			case "ctrl+z": UndoStep(); return true;
			case "ctrl+y":
			case "ctrl+shift+z": RedoStep(); return true;
			case "ctrl+backspace": Use( SuperuserCodeLineEdits.DeleteWordLeft( text, from, to ) ); return true;
			case "ctrl+delete": Use( SuperuserCodeLineEdits.DeleteWordRight( text, from, to ) ); return true;
		}
		return false;
	}

	// Caret moves and selections the engine's entry doesn't do the IDE way
	bool MoveKey( string name )
	{
		var text = Source;
		var from = SelectionFrom;
		var to = SelectionTo;
		var caret = CaretAt;
		switch ( name )
		{
			case "ctrl+a": SelectRange( 0, text.Length ); return true;
			case "home": PutCaret( SuperuserCodeLineEdits.SmartHome( text, caret ) ); return true;
			case "shift+home": Extend( SuperuserCodeLineEdits.SmartHome( text, caret ) ); return true;
			case "end": PutCaret( SuperuserCodeText.LineEnd( text, caret ) ); return true;
			case "shift+end": Extend( SuperuserCodeText.LineEnd( text, caret ) ); return true;
			case "ctrl+left": PutCaret( to > from ? from : SuperuserCodeLineEdits.WordLeft( text, caret ) ); return true;
			case "ctrl+right": PutCaret( to > from ? to : SuperuserCodeLineEdits.WordRight( text, caret ) ); return true;
			case "ctrl+shift+left": Extend( SuperuserCodeLineEdits.WordLeft( text, caret ) ); return true;
			case "ctrl+shift+right": Extend( SuperuserCodeLineEdits.WordRight( text, caret ) ); return true;
		}
		return false;
	}

	// A line operation as one undo step, then its selection (or caret)
	void Use( SuperuserCodeLineEdit edit )
	{
		if ( edit is null ) return;
		if ( !ReplaceRange( edit.Start, edit.End, edit.Text ) ) return;
		if ( edit.SelectFrom == edit.SelectTo ) PutCaret( edit.SelectFrom );
		else SelectRange( edit.SelectFrom, edit.SelectTo );
	}

	// Shift with a caret move: the selection from where it was anchored to `at`
	void Extend( int at )
	{
		var from = SelectionFrom;
		var to = SelectionTo;
		var anchor = from == to ? CaretAt : CaretAt == from ? to : from;
		if ( anchor == at ) PutCaret( at );
		else SelectRange( anchor, at );
	}

	// Ctrl+C / Ctrl+X: the selection; with nothing selected, the whole line with its newline; a cut takes it out as one undo step
	public override string GetClipboardValue( bool cut )
	{
		var from = SelectionFrom;
		var to = SelectionTo;
		if ( !IsCode )
		{
			_lineCopy = "";
			return base.GetClipboardValue( cut );
		}

		var text = Source;
		if ( to > from )
		{
			_lineCopy = "";
			var part = text.Substring( from, to - from );
			if ( cut && !Disabled && !ReadOnly ) ReplaceRange( from, to, "" );
			return part;
		}

		var line = SuperuserCodeLineEdits.WholeLines( text, from, to );
		_lineCopy = line;
		if ( cut && !Disabled && !ReadOnly ) Use( SuperuserCodeLineEdits.Cut( text, CaretAt ) );
		return line;
	}

	/// <summary>The code's text size and line height (UI units), for the editor's zoom.</summary>
	public void SetTextSize( float size, float line )
	{
		Style.FontSize = Sandbox.UI.Length.Pixels( size );
		if ( _label is null ) return;
		_label.Style.FontSize = Sandbox.UI.Length.Pixels( size );
		_label.Style.LineHeight = Sandbox.UI.Length.Pixels( line );
		if ( Lines is null ) _line = line;
		else SetRowHeight( line );
	}

	public void SetRowHeight( float line )
	{
		if ( _line == line ) return;
		ScrollOffset = new Vector2( ScrollOffset.x, ScrollOffset.y * line / _line );
		_line = line;
		UpdateWindow( true );
	}

	public override void OnKeyTyped( char k )
	{
		var swallowSpace = _swallowSpace;
		_swallowSpace = false;
		if ( swallowSpace && k == ' ' ) return;
		if ( _swallowNewLine && (k == '\n' || k == '\r') )
		{
			_swallowNewLine = false;
			return;
		}

		// Characters a held Ctrl types (Ctrl+Backspace's DEL, Ctrl+D's 0x04, …) are not text
		if ( k == (char)127 || (k < ' ' && k != '\n' && k != '\r' && k != '\t') ) return;
		BeginInput();
		if ( Lines is not null )
		{
			// A non-BMP character arrives in two callbacks. Commit one replacement,
			// including when only part of the selected text is in the native label.
			var high = _highSurrogate;
			_highSurrogate = (char)0;
			if ( char.IsHighSurrogate( k ) ) { _highSurrogate = k; return; }
			if ( char.IsLowSurrogate( k ) )
			{
				if ( high != (char)0 && !Disabled && !ReadOnly ) ReplaceRange( SelectionFrom, SelectionTo, high.ToString() + k );
				return;
			}
		}
		if ( Source.Length >= Most && SelectionFrom == SelectionTo ) return;
		if ( !IsCode || Disabled || ReadOnly )
		{
			base.OnKeyTyped( k );
			return;
		}

		if ( k == '\r' ) k = '\n';
		if ( k == '\n' )
		{
			NewLine();
			return;
		}
		if ( TypePaired( k ) ) return;
		if ( ClippedSelection ) { ReplaceRange( SelectionFrom, SelectionTo, k.ToString() ); return; }
		base.OnKeyTyped( k );
	}

	// Enter: the line's indent, one more after {, and a } right after the caret goes to its own line
	void NewLine()
	{
		var text = Source;
		var from = SelectionFrom;
		var to = SelectionTo;
		var indent = SuperuserCodeText.Indentation( text, from );
		var opens = SuperuserCodeText.Before( text, from ) == '{';
		var after = to < text.Length ? text[to] : '\0';
		if ( opens && after == '}' )
		{
			if ( ReplaceRange( from, to, "\n" + indent + Indent + "\n" + indent ) ) PutCaret( from + 1 + indent.Length + Indent.Length );
			return;
		}
		ReplaceRange( from, to, "\n" + indent + (opens ? Indent : "") );
	}

	// ( [ { " close themselves; a closer typed before the same closer steps over it; a } on an empty line steps back
	bool TypePaired( char k )
	{
		var text = Source;
		var from = SelectionFrom;
		var to = SelectionTo;
		var next = to < text.Length ? text[to] : '\0';
		if ( from == to && (k == ')' || k == ']' || k == '}' || k == '"') && next == k )
		{
			PutCaret( to + 1 );
			return true;
		}
		if ( k == '}' && from == to ) return StepBack( text, from );

		var close = k == '(' ? ")" : k == '[' ? "]" : k == '{' ? "}" : k == '"' ? "\"" : "";
		if ( close == "" ) return false;

		// Only before a space, a closer or the end of the line, and a quote only when it doesn't end a text
		var free = next == '\0' || next == ' ' || next == '\t' || next == '\n' || next == ')' || next == ']' || next == '}' || next == ';' || next == ',';
		if ( !free || from != to ) return false;
		if ( k == '"' && from > 0 && SuperuserCodeText.IsWordCharacter( text[from - 1] ) ) return false;
		if ( ReplaceRange( from, to, k.ToString() + close ) ) PutCaret( from + 1 );
		return true;
	}

	// A } typed on a line of only indentation takes one indent back
	bool StepBack( string text, int at )
	{
		var start = SuperuserCodeText.LineStart( text, at );
		var before = text.Substring( start, at - start );
		if ( before.Length == 0 || before.Trim().Length != 0 || !before.EndsWith( Indent ) ) return false;
		ReplaceRange( at - Indent.Length, at, "}" );
		return true;
	}

	// Backspace between an empty pair takes both
	bool DeletePair()
	{
		var text = Source;
		var at = CaretAt;
		if ( at <= 0 || at >= text.Length ) return false;
		var pair = text.Substring( at - 1, 2 );
		if ( pair != "()" && pair != "[]" && pair != "{}" && pair != "\"\"" ) return false;
		ReplaceRange( at - 1, at + 1, "" );
		return true;
	}

	// Tab / Shift+Tab over a selection: every line in it one indent in or out
	void IndentLines( int from, int to, bool outdent )
	{
		var text = Source;
		var first = SuperuserCodeText.LineStart( text, from );
		var lastEnd = SuperuserCodeText.LineEnd( text, to > from && to > 0 && text[to - 1] == '\n' ? to - 1 : to );
		var lines = text.Substring( first, lastEnd - first ).Split( '\n' );
		var result = new System.Text.StringBuilder();
		for ( int i = 0; i < lines.Length; i++ )
		{
			if ( i > 0 ) result.Append( '\n' );
			var line = lines[i];
			if ( !outdent ) result.Append( line.Length > 0 ? Indent + line : line );
			else if ( line.StartsWith( "\t" ) ) result.Append( line.Substring( 1 ) );
			else if ( line.StartsWith( "    " ) ) result.Append( line.Substring( 4 ) );
			else result.Append( line.TrimStart( ' ' ) );
		}

		var written = result.ToString();
		if ( ReplaceRange( first, lastEnd, written ) ) SelectRange( first, first + written.Length );
	}

	static string Clean( string text ) => (text ?? "").Replace( "\r\n", "\n" ).Replace( '\r', '\n' );
}
