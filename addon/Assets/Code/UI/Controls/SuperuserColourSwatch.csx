/// <summary>
/// A live colour swatch for a field that holds a colour: it shows what the text says as you type (hex, a name or
/// rgb( … )), and a struck-through swatch with a hint when the text isn't a colour. Give it the field with
/// <see cref="Watch"/>, or the text with <see cref="Show"/>. Clicking it calls <see cref="Clicked"/> (open the
/// picker). Re-reads the text only when it changes.
/// </summary>
public sealed class SuperuserColourSwatch : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _fill;
	Sandbox.UI.TextEntry _watched;
	SuperuserTextField _editor;
	System.Action<string> _preview;
	string _editStart;
	string _draft;
	string _shown;

	/// <summary>The opaque RGB value shown, or empty when the text is not a colour.</summary>
	public string Hex { get; private set; } = "";

	/// <summary>Whether the last text was a colour.</summary>
	public bool IsValidColour { get; private set; }

	/// <summary>Told when the swatch is clicked.</summary>
	public System.Action Clicked
	{
		get => _clicked;
		set
		{
			_clicked = value;
			AcceptsFocus = value is not null;
			SetClass( "interactive", AcceptsFocus );
		}
	}

	System.Action _clicked;

	public SuperuserColourSwatch()
	{
		AddClass( "superuser-swatch" );
		_fill = AddChild<Sandbox.UI.Panel>( "swatch-fill" );
		AddChild<Sandbox.UI.Panel>( "swatch-strike" );
		TooltipClass = "superuser-tooltip";
		Show( "" );
	}

	/// <summary>Follows a text field's text every frame.</summary>
	public void Watch( Sandbox.UI.TextEntry field )
	{
		_watched = field;
		field.AddClass( "swatch-text" );
		System.Action select = () => SelectText( field );
		field.AddEventListener( "onfocus", select );
	}

	static void SelectText( Sandbox.UI.TextEntry field )
	{
		var label = field.Children.OfType<Sandbox.UI.Label>().FirstOrDefault();
		if ( label is not null ) label.SetSelection( 0, field.Text.Length );
	}

	/// <summary>Adds an editable hex field beside this swatch. Valid drafts preview live; Enter or blur
	/// keeps the edit, Escape or invalid text restores the colour it started with.</summary>
	public void EditHex( System.Action<string> preview, System.Action<string> commit )
	{
		_preview = preview;
		_editor = Parent.AddChild( new SuperuserTextField() );
		_editor.AddClass( "superuser-field" );
		_editor.AddClass( "swatch-text" );
		_editor.AddClass( "swatch-hex" );
		_editor.Text = Hex;
		System.Action begin = () =>
		{
			_editStart = _editor.Text;
			_draft = _editStart;
			SelectText( _editor );
		};
		System.Func<string, bool> keys = key =>
		{
			if ( key != "escape" && key != "enter" && key != "pad_enter" ) return false;
			if ( key == "escape" )
			{
				SuperuserEscape.Take();
				_editor.Text = _editStart;
			}
			_editor.Blur();
			return true;
		};
		System.Action finish = () =>
		{
			var start = _editStart;
			_editStart = null;
			var parsed = SuperuserColours.Parse( _editor.Text );
			var value = parsed.HasValue ? SuperuserColours.Hex( parsed.Value ) : start;
			var changed = value != Hex;
			_editor.RemoveClass( "invalid" );
			_editor.Text = value;
			Show( value );
			if ( changed && value != "" ) preview( value );
			if ( value == start ) return;
			SuperuserColours.Remember( value );
			commit( value );
		};
		_editor.Keys = keys;
		_editor.AddEventListener( "onfocus", begin );
		_editor.AddEventListener( "onblur", finish );
	}

	public void Show( string text )
	{
		if ( text == _shown ) return;
		_shown = text;

		var colour = SuperuserColours.Parse( text );
		IsValidColour = colour.HasValue;
		SetClass( "invalid", !IsValidColour );
		if ( IsValidColour ) _fill.Style.BackgroundColor = colour.Value;
		Hex = IsValidColour ? SuperuserColours.Hex( colour.Value ) : "";
		Tooltip = IsValidColour ? Hex : SuperuserLocale.Text( "Not a colour yet: try #FF5A47, red or rgb( 255, 90, 71 )" );
		if ( _editor is not null && _editStart is null && _editor.Text != Hex ) _editor.Text = Hex;
	}

	public override void Tick()
	{
		base.Tick();
		if ( _watched is not null && _watched.IsValid() ) Show( _watched.Text ?? "" );
		if ( _editStart is null || _editor.Text == _draft ) return;

		_draft = _editor.Text;
		var before = Hex;
		Show( _draft );
		_editor.SetClass( "invalid", !IsValidColour );
		if ( IsValidColour && before != Hex ) _preview( Hex );
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		var key = e.Button.ToLowerInvariant();
		if ( _clicked is not null && (key == "enter" || key == "pad_enter" || key == "space") )
		{
			e.StopPropagation = true;
			_clicked();
			return;
		}
		base.OnButtonTyped( e );
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		var clicked = Clicked;
		if ( clicked is not null )
		{
			e.StopPropagation();
			clicked();
		}
	}
}
