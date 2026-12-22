/// <summary>A caret-anchored list, not a modal layer: typing, undo and Tab stay with the code entry.</summary>
public sealed class SBStudioCompletion : Sandbox.UI.Panel
{
	public const float Debounce = 0.08f;
	SBStudioHints _hints = new SBStudioHints();
	int _foundRevision = -1;
	bool _requested;
	bool _moved;
	SuperuserCodeEntry _entry;
	Sandbox.UI.Panel _list;
	Sandbox.UI.Panel _details;
	Sandbox.UI.Label _signature;
	Sandbox.UI.Label _help;
	List<Sandbox.UI.Label> _labels = new List<Sandbox.UI.Label>();
	string _text = "";
	int _caret;
	int _index = -1;
	bool _reveal;
	float _due;
	Vector2 _scroll;
	SBStudioSnippet _snippet;
	int _start;
	int _stop;
	int _length;
	bool _signatureOnly;

	public SBStudioCompletion( SuperuserCodeEntry entry )
	{
		_entry = entry;
		AddClass( "studio-completion hidden" );
		_list = AddChild<Sandbox.UI.Panel>( "studio-suggestions superuser-scroll" );
		_details = AddChild<Sandbox.UI.Panel>( "studio-doc superuser-scroll" );
		_signature = _details.AddChild( new Sandbox.UI.Label( "", "studio-signature" ) );
		_help = _details.AddChild( new Sandbox.UI.Label( "", "studio-help" ) );
		_signature.Tokenize = false;
		_help.Tokenize = false;
	}

	public bool Dismiss()
	{
		_due = 0f;
		_inventoryDue = 0f;
		_foundRevision = -1;
		if ( _index < 0 && !_signatureOnly ) return false;
		_index = -1;
		_signatureOnly = false;
		AddClass( "hidden" );
		return true;
	}

	public void Reset()
	{
		Dismiss();
		_text = _entry.Source;
		_caret = _entry.CaretAt;
	}

	public SBStudioInventoryClient Inventory;
	float _inventoryDue;

	// The anchor runs after completion. Reuse the current scope and file index; Probe
	// clears Rows, so never run it over an active list for the same caret.
	public SBStudioAssist ProbeFor( SBStudioProject project )
	{
		var assist = _hints.Assist;
		if ( _foundRevision == project.Revision && _text == _entry.Source && _caret == _entry.CaretAt ) return assist;
		if ( _index >= 0 || _signatureOnly || _inventoryDue > 0f ) Dismiss();
		assist.Probe( project.Files, project.Active, _entry.Source, _entry.CaretAt );
		return assist;
	}

	void RefreshNames( SBStudioProject project )
	{
		var assist = _hints.Assist;
		var group = assist.Source;
		var query = assist.Query;
		if ( group == "game.events" && query.StartsWith( "hook:" ) ) { group = "hooks"; query = query.Substring( 5 ); }
		var page = Inventory.Read( group, query, 0, assist.Module );
		if ( page is null ) return;
		_inventoryDue = 0f;
		if ( page.Values.Count == 0 ) return;
		var selected = _index < 0 ? "" : _hints.Rows[_index].Key;
		assist.Inventory[group] = page.Values;
		_hints.Find( project, _text, _caret );
		Dismiss();
		_foundRevision = project.Revision;
		DrawList( selected );
	}

	public void CancelSnippet() => _snippet = null;

	bool TabStop( string key )
	{
		if ( _snippet is null ) return false;
		if ( key == "escape" || key == "onescape" ) { CancelSnippet(); Dismiss(); return true; }
		if ( key != "tab" && key != "shift+tab" ) return false;
		var delta = _entry.Source.Length - _length;
		var stops = _snippet.Stops;
		if ( _entry.SelectionFrom < _start + stops[_stop] || _entry.SelectionTo > _start + stops[_stop + 1] + delta )
		{
			CancelSnippet();
			return false;
		}
		for ( int i = _stop + 1; i < stops.Count; i++ ) stops[i] += delta;
		_length += delta;
		_stop = Math.Max( 0, _stop + (key == "tab" ? 2 : -2) );
		if ( _stop >= stops.Count )
		{
			_entry.PutCaret( _start + _snippet.Text.Length + _length - _originalLength );
			CancelSnippet();
		}
		else _entry.SelectRange( _start + stops[_stop], _start + stops[_stop + 1] );
		Reset();
		return true;
	}

	int _originalLength;

	public void UpdateFor( SBStudioProject project )
	{
		if ( !_entry.HasFocus && !HasHovered ) { Dismiss(); return; }
		var text = _entry.Source;
		var caret = _entry.CaretAt;
		if ( text != _text )
		{
			var c = caret == 0 ? ' ' : text[caret - 1];
			var trigger = c == '.' || c == '@' || c == '"' || c == '(' || c == ',' || c == ':' || SuperuserCodeText.IsWordCharacter( c )
				|| (_index >= 0 || _due > 0f) && (c == '/' || c == '-' || c == '+' || c == ' ');
			Reset();
			if ( trigger ) _due = RealTime.Now + Debounce;
		}
		else if ( caret != _caret || _index >= 0 && _entry.ScrollOffset != _scroll ) Reset();
		if ( _due > 0f && RealTime.Now >= _due ) ShowFor( project, false );
		if ( _inventoryDue > 0f && RealTime.Now >= _inventoryDue ) RefreshNames( project );
		if ( _index < 0 || !_reveal || _labels[_index].Box.Rect.Height <= 0f ) return;
		_reveal = false;
		_list.ScrollIntoView( _labels[_index].Box.Rect );
	}

	public bool Key( string key, SBStudioProject project )
	{
		if ( TabStop( key ) ) return true;
		if ( key == "ctrl+space" ) { ShowFor( project, true ); return true; }
		if ( key == "escape" || key == "onescape" ) return Dismiss();
		if ( _due > 0f && (key == "tab" || key == "up" || key == "down") ) ShowFor( project, false );
		if ( _index < 0 ) return false;
		if ( _entry.Source != _text || _entry.CaretAt != _caret ) ShowFor( project, false );
		if ( _index < 0 ) return false;
		if ( key == "tab" || key == "enter" || key == "pad_enter" )
		{
			// Ctrl+Space invites Tab. Even then, Enter is a newline unless a prefix
			// matched or the author explicitly moved the highlight.
			if ( !_moved && !(key == "tab" && _requested) && !_hints.Assist.Prefix( _hints.Rows[_index] ) )
			{
				Dismiss();
				return false;
			}
			Accept( _index );
			return true;
		}
		if ( key == "up" || key == "down" )
		{
			_moved = true;
			var count = _hints.Rows.Count;
			Select( (_index + count + (key == "down" ? 1 : -1)) % count );
			return true;
		}
		if ( key.StartsWith( "ctrl+" ) || key == "left" || key == "right" || key == "shift+tab" ) Dismiss();
		return false;
	}

	void ShowFor( SBStudioProject project, bool requested )
	{
		Reset();
		if ( _entry.SelectionFrom != _entry.SelectionTo ) return;
		_requested = requested;
		_moved = false;
		var assist = _hints.Assist;
		assist.Inventory.Clear();
		assist.InventoryPage = 0;
		_hints.Find( project, _text, _caret );
		_foundRevision = project.Revision;
		if ( Inventory is not null && assist.Query.Length <= SBStudioInventoryPage.MaxQuery && SBStudioInventoryClient.Provides( assist.Source )
			&& (assist.Source == "game.events" || assist.Quoted) )
			_inventoryDue = RealTime.Now + 0.1f;
		DrawList( "" );
	}

	void DrawList( string selected )
	{
		var count = _hints.Rows.Count;
		if ( count == 0 && _hints.Signature == "" ) return;
		_scroll = _entry.ScrollOffset;
		for ( int i = 0; i < count && i < SuperuserUiLimits.MostChoices; i++ )
		{
			if ( i >= _labels.Count )
			{
				var label = SuperuserText.Clip( _list.AddChild( new Sandbox.UI.Label( "", "studio-suggestion no-clip-tip" ) ) );
				label.Tokenize = false;
				var index = i;
				System.Action click = () => Accept( index );
				label.AddEventListener( "onclick", click );
				_labels.Add( label );
			}
			_labels[i].Text = _hints.Rows[i].Name;
			_labels[i].RemoveClass( "hidden" );
			_labels[i].RemoveClass( "active" );
		}
		for ( int i = count; i < _labels.Count; i++ ) _labels[i].AddClass( "hidden" );
		var rect = _entry.RectAt( _caret );
		var frame = Parent.Box.Rect;
		var w = MathF.Min( 520f, frame.Width * ScaleFromScreen );
		var h = MathF.Min( 112f + Math.Min( count, 5 ) * 26f, frame.Height * ScaleFromScreen );
		var top = (rect.Bottom - frame.Top) * ScaleFromScreen;
		if ( top + h > frame.Height * ScaleFromScreen ) top = (rect.Top - frame.Top) * ScaleFromScreen - h;
		Style.Left = Sandbox.UI.Length.Pixels( Math.Clamp( (rect.Left - frame.Left) * ScaleFromScreen, 0f, frame.Width * ScaleFromScreen - w ) );
		Style.Top = Sandbox.UI.Length.Pixels( MathF.Max( 0f, top ) );
		Style.Width = Sandbox.UI.Length.Pixels( w );
		Style.Height = Sandbox.UI.Length.Pixels( h );
		RemoveClass( "hidden" );
		var indexToKeep = -1;
		if ( selected != "" )
			for ( int i = 0; i < count; i++ )
				if ( _hints.Rows[i].Key == selected ) { indexToKeep = i; break; }
		if ( indexToKeep < 0 )
		{
			if ( selected != "" ) _requested = _moved = false;
			_list.ScrollOffset = Vector2.Zero;
		}
		if ( count > 0 ) Select( Math.Max( 0, indexToKeep ) );
		else
		{
			_signatureOnly = true;
			_signature.Text = _hints.Signature;
			_help.Text = "";
		}
	}

	void Select( int index )
	{
		if ( _index >= 0 ) _labels[_index].RemoveClass( "active" );
		_index = index;
		_labels[index].AddClass( "active" );
		var active = _hints.Signature;
		_signature.Text = active == "" ? _hints.Rows[index].Name : active;
		_help.Text = (active == "" ? "" : _hints.Rows[index].Name + " · ") + _hints.Rows[index].Sub;
		_details.ScrollOffset = Vector2.Zero;
		_reveal = true;
	}

	void Accept( int index )
	{
		if ( !Dismiss() || _entry.ReadOnly || _entry.Source != _text || _entry.CaretAt != _caret ) return;
		var item = _hints.Rows[index];
		if ( item.Kind == "snippet" )
		{
			var indent = SuperuserCodeText.Indentation( _text, _hints.Start );
			var snippet = new SBStudioSnippet( SBStudioSnippet.Template( item.Key, _hints.Module ), indent );
			if ( !_entry.ReplaceRange( _hints.Start, _hints.End, snippet.Text ) ) return;
			_snippet = snippet;
			_start = _hints.Start;
			_stop = 0;
			_originalLength = _length = _entry.Source.Length;
			_entry.FocusEditor();
			_entry.SelectRange( _start + snippet.Stops[0], _start + snippet.Stops[1] );
			Reset();
			return;
		}
		var insert = item.Key;
		var back = 0;
		if ( item.Kind == "call" && (_hints.End == _text.Length || _text[_hints.End] != '(') )
		{
			insert += "()";
			back = item.Name.Contains( "()" ) ? 0 : 1;
		}
		if ( item.Kind == "event" )
		{
			var spec = SBCatalog.Find( item.Key );
			insert = "on(\"" + item.Key + "\") (" + string.Join( ", ", spec.Keys ) + ") {\n\t\n}";
			back = 2;
		}
		if ( _entry.ReplaceRange( _hints.Start, _hints.End, insert ) ) _entry.PutCaret( _hints.Start + insert.Length - back );
		_entry.FocusEditor();
		Reset();
		if ( back == 1 || item.Key.EndsWith( ": " ) ) _due = RealTime.Now + Debounce;
	}
}
