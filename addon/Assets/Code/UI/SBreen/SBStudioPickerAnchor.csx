/// <summary>Only lex again after an edit, file change or caret move. A stationary caret never fetches inventory.</summary>
public sealed class SBStudioPickerAnchor
{
	SBStudio _studio;
	SuperuserCodeEntry _entry;
	SBStudioCompletion _completion;
	SuperuserIconButton _button;
	SBStudioProject _project;
	SBStudioPicker _picker;
	SBStudioAssist _probe;
	float _due;
	public bool Showing => _picker is not null && _picker.IsValid() && _picker.Showing;
	string _text;
	int _caret;
	int _revision;
	string _file;
	Rect _frame;
	Vector2 _scroll;
	bool _shown;
	public SBStudioInventoryClient Inventory;

	public SBStudioPickerAnchor( SBStudio studio, SuperuserCodeEntry entry, SBStudioCompletion completion )
	{
		_studio = studio;
		_entry = entry;
		_completion = completion;
		System.Action open = () => { Open( _project ); };
		_button = studio.AddChild( new SuperuserIconButton( "search", SuperuserLocale.Text( "Search names" ), "Ctrl+Shift+Space", open ) );
		_button.AddClass( "studio-picker-anchor hidden" );
		_button.AcceptsFocus = false;
	}

	public void Reset()
	{
		if ( _picker is not null && _picker.IsValid() ) _picker.ClosePicker();
		_picker = null;
		_due = 0f;
		if ( _probe is not null )
		{
			_probe.Inventory.Clear();
			_probe.Rows.Clear();
			_probe = null;
		}
		_text = null;
		Hide();
	}

	void Hide()
	{
		if ( _shown ) _button.AddClass( "hidden" );
		_shown = false;
	}

	void Remember( SBStudioProject project )
	{
		_project = project;
		_text = _entry.Source;
		_file = project.Active;
		_caret = _entry.CaretAt;
		_revision = project.Revision;
	}

	public void UpdateFor( SBStudioProject project )
	{
		if ( _picker is not null )
		{
			if ( Showing ) return;
			_picker = null;
			_text = null;
		}
		if ( !_entry.HasFocus && !_button.HasHovered || _entry.SelectionFrom != _entry.SelectionTo ) { Hide(); return; }
		if ( _text != _entry.Source || _caret != _entry.CaretAt || _revision != project.Revision || _file != project.Active )
		{
			Remember( project );
			Hide();
			_due = RealTime.Now + SBStudioCompletion.Debounce;
		}
		if ( _due > 0f )
		{
			if ( RealTime.Now < _due ) return;
			_due = 0f;
			_probe = _completion.ProbeFor( project );
		}
		if ( _probe.Source == "" || _probe.Source != "game.events" && !_probe.Quoted ) return;
		var frame = _entry.Box.Rect;
		if ( _shown && _frame == frame && _scroll == _entry.ScrollOffset ) return;
		var at = _entry.RectAt( _caret );
		if ( at.Height <= 0f || at.Top < frame.Top || at.Bottom > frame.Bottom || at.Left < frame.Left || at.Left >= frame.Right ) { Hide(); return; }
		_frame = frame;
		_scroll = _entry.ScrollOffset;
		var scale = _entry.ScaleFromScreen;
		var bounds = _studio.Box.Rect;
		var left = MathF.Min( (frame.Right - bounds.Left) * scale - 24f, (at.Right - bounds.Left) * scale + 8f );
		var top = (at.Top - bounds.Top) * scale - 23f;
		if ( top < (frame.Top - bounds.Top) * scale ) top = (at.Top - bounds.Top) * scale;
		_button.Style.Left = Sandbox.UI.Length.Pixels( left );
		_button.Style.Top = Sandbox.UI.Length.Pixels( top );
		_button.RemoveClass( "hidden" );
		_shown = true;
	}

	public bool Open( SBStudioProject project )
	{
		if ( !_studio.Editable || project is null ) return false;
		Remember( project );
		_due = 0f;
		_probe = _completion.ProbeFor( project );
		var group = _probe.Source;
		if ( string.IsNullOrEmpty( group ) ) return false;
		_completion.Dismiss();
		_entry.CancelFocus();
		Hide();
		var file = _file;
		var text = _text;
		var caret = _caret;
		System.Func<bool> valid = () => _studio.IsValid() && _studio.Editable && project.Active == file && _entry.Source == text;
		System.Action<string> insert = value =>
		{
			if ( !valid() ) return;
			if ( !_entry.ReplaceRange( _probe.Start, _probe.End, value ) )
				SuperuserToasts.Show( _studio, SuperuserLocale.Text( "The snippet exceeds the file size limit." ), "warn", "", null );
			_completion.CancelSnippet();
			_completion.Reset();
			_entry.FocusEditor();
		};
		System.Func<string, List<SBStudioChoice>> choices = query =>
		{
			_probe.Pick( project.Files, file, text, caret, query );
			return _probe.Rows;
		};
		_picker = SBStudioPicker.Open( _studio, group, valid, choices, insert, Inventory, _probe );
		return true;
	}
}
