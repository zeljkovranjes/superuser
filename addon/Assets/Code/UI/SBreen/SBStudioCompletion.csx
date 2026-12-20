/// <summary>A caret-anchored list, not a modal layer: typing, undo and Tab stay with the code entry.</summary>
public sealed class SBStudioCompletion : Sandbox.UI.Panel
{
	SBStudioHints _hints;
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
		if ( _index < 0 ) return false;
		_index = -1;
		AddClass( "hidden" );
		return true;
	}

	public void Reset()
	{
		Dismiss();
		_text = _entry.Source;
		_caret = _entry.CaretAt;
	}

	public void Inventory( JsonObject reply )
	{
		_hints ??= new SBStudioHints();
		_hints.Inventory( reply );
		if ( _index >= 0 )
		{
			Dismiss();
			_due = RealTime.Now + 0.08f;
		}
	}

	public void UpdateFor( SBStudioProject project )
	{
		if ( !_entry.HasFocus && !HasHovered ) { Dismiss(); return; }
		var text = _entry.Source;
		var caret = _entry.CaretAt;
		if ( text != _text )
		{
			var c = caret == 0 ? ' ' : text[caret - 1];
			var trigger = c == '.' || c == '@' || c == '"' || ((_index >= 0 || _due > 0f) && (c == '/' || c == ':' || c == '-' || SuperuserCodeText.IsWordCharacter( c )));
			Reset();
			if ( trigger ) _due = RealTime.Now + 0.08f;
		}
		else if ( caret != _caret || _index >= 0 && _entry.ScrollOffset != _scroll ) Reset();
		if ( _due > 0f && RealTime.Now >= _due ) ShowFor( project );
		if ( _index < 0 || !_reveal || _labels[_index].Box.Rect.Height <= 0f ) return;
		_reveal = false;
		_list.ScrollIntoView( _labels[_index].Box.Rect );
	}

	public bool Key( string key, SBStudioProject project )
	{
		if ( key == "ctrl+space" ) { ShowFor( project ); return true; }
		if ( key == "escape" || key == "onescape" ) return Dismiss();
		if ( _due > 0f && (key == "tab" || key == "up" || key == "down") ) ShowFor( project );
		if ( _index < 0 ) return false;
		if ( _entry.Source != _text || _entry.CaretAt != _caret ) ShowFor( project );
		if ( _index < 0 ) return false;
		if ( key == "tab" || key == "enter" || key == "pad_enter" ) { Accept( _index ); return true; }
		if ( key == "up" || key == "down" )
		{
			var count = _hints.Rows.Count;
			Select( (_index + count + (key == "down" ? 1 : -1)) % count );
			return true;
		}
		if ( key.StartsWith( "ctrl+" ) || key == "left" || key == "right" || key == "shift+tab" ) Dismiss();
		return false;
	}

	void ShowFor( SBStudioProject project )
	{
		Reset();
		if ( _entry.SelectionFrom != _entry.SelectionTo ) return;
		if ( _hints is null ) _hints = new SBStudioHints();
		_hints.Find( project, _text, _caret );
		var count = _hints.Rows.Count;
		if ( count == 0 ) return;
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
		_list.ScrollOffset = Vector2.Zero;
		Select( 0 );
	}

	void Select( int index )
	{
		if ( _index >= 0 ) _labels[_index].RemoveClass( "active" );
		_index = index;
		_labels[index].AddClass( "active" );
		_signature.Text = _hints.Rows[index].Name;
		_help.Text = _hints.Rows[index].Sub;
		_details.ScrollOffset = Vector2.Zero;
		_reveal = true;
	}

	void Accept( int index )
	{
		if ( !Dismiss() || _entry.ReadOnly || _entry.Source != _text || _entry.CaretAt != _caret ) return;
		var item = _hints.Rows[index];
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
	}
}
