/// <summary>One shared property row. Keep bounds and precision from the provider, even for an unfamiliar stat.</summary>
public sealed class SBStatInput
{
	SBStatEditor _editor;
	SBStatField _field;
	SuperuserPropertyRow _row;
	SuperuserTextField _entry;
	string _last;
	string _saved;
	string _typing;

	public SBStatInput( SBStatEditor editor, Sandbox.UI.Panel parent, SBStatField field, string saved, bool raw )
	{
		_editor = editor;
		_field = field;
		_saved = saved;
		_last = editor.Patch.ContainsKey( field.Id ) ? editor.Patch[field.Id] : saved;
		_row = parent.AddChild( new SuperuserPropertyRow( field.Label, field.Kind ) );
		var caption = _row.GetChild( 0, false );
		caption.Tooltip = "";
		SBRegistryRow.SetPlain( caption.GetChild( 0, false ) as Sandbox.UI.Label, field.Label );
		if ( raw && field.Id != field.Label ) SBRegistryRow.Plain( caption, "stat-id", field.Id );
		SBRegistryRow.Plain( caption, "stat-default", SuperuserLocale.Text( "Default" ) + ": " + field.Default );
		System.Action revert = Revert;
		_row.ResetWith = revert;
		_row.ShowReset( true );
		if ( field.Kind == "bool" )
		{
			var toggle = _row.AddToggle();
			toggle.Default = field.Default == "true";
			toggle.Set( _last == "true", false );
			System.Action<bool> change = flag => Change( flag ? "true" : "false" );
			toggle.Changed = change;
		}
		else if ( field.Kind == "choice" )
		{
			var select = _row.AddDropdown();
			select.Default = field.Default;
			foreach ( var choice in field.Choices ) select.Add( choice, choice );
			select.Set( _last, false );
			System.Action<string> change = Change;
			select.Changed = change;
		}
		else if ( SliderFits() )
		{
			var slider = _row.AddSlider();
			slider.Min = (float)field.Min;
			slider.Max = (float)field.Max;
			slider.Default = (float)SuperuserArgumentParser.ReadNumber( field.Default );
			slider.Decimals = field.Kind == "integer" ? 0 : 3;
			slider.Step = field.Kind == "integer" ? 1f : field.Max - field.Min <= 10 ? 0.001f : 0.01f;
			slider.Set( (float)SuperuserArgumentParser.ReadNumber( _last ), false );
			foreach ( var child in slider.Children ) if ( child.HasClass( "number" ) ) child.Tooltip = "";
			System.Action<float> change = Slide;
			slider.Changed = change;
		}
		else
		{
			_entry = SuperuserSearchInput.Plain( _row, field.Default, "", 32 );
			_entry.Text = _last;
		}
		Display( _last, _last == field.Default || field.Valid( _last ) );
	}

	// A float slider rounds to at most three places. Wide ranges and finer values use a live decimal entry instead.
	bool SliderFits()
	{
		if ( _field.Min >= _field.Max || Math.Max( Math.Abs( _field.Min ), Math.Abs( _field.Max ) ) > 10000 ) return false;
		if ( !_field.Valid( _last ) || !_field.Valid( _field.Default ) ) return false;
		if ( _field.Kind == "integer" ) return true;
		var initial = SuperuserArgumentParser.ReadNumber( _field.Default );
		var current = SuperuserArgumentParser.ReadNumber( _last );
		return Math.Round( initial, 3 ) == initial && Math.Round( current, 3 ) == current
			&& Math.Round( _field.Min, 3 ) == _field.Min && Math.Round( _field.Max, 3 ) == _field.Max;
	}

	void Slide( float value )
	{
		var slider = _row.Slider;
		var rounded = Math.Round( (double)value, slider.Decimals );
		if ( value != (float)rounded ) slider.Set( (float)rounded, false );
		Change( SuperuserArgumentParser.Format( rounded ) );
	}

	void Revert()
	{
		var value = _field.Default;
		if ( _row.Toggle is not null ) _row.Toggle.Set( value == "true", false );
		else if ( _row.Dropdown is not null ) _row.Dropdown.Set( value, false );
		else if ( _row.Slider is not null ) _row.Slider.Set( _row.Slider.Default, false );
		else _entry.Text = value;
		Change( value );
	}

	void Display( string value, bool valid )
	{
		var different = value != _field.Default;
		_row.SetClass( "is-modified", different );
		if ( _entry is null ) return;
		_entry.SetClass( "invalid", !valid );
		_row.SetHint( valid ? "" : SuperuserLocale.Text( _field.Kind == "integer" ? "Whole number" : "Number" ) + ": " +
			SuperuserArgumentParser.Format( _field.Min ) + " – " + SuperuserArgumentParser.Format( _field.Max ) );
	}

	void Change( string text )
	{
		if ( _last == text ) return;
		_last = text;
		var value = text;
		if ( _entry is not null ) value = value.Trim().Replace( ",", "." ).Replace( "−", "-" );
		var valid = value == _field.Default || _field.Valid( value );
		if ( valid && _entry is not null && value != _field.Default )
		{
			var number = SuperuserArgumentParser.ReadNumber( value );
			value = number == SuperuserArgumentParser.ReadNumber( _field.Default ) ? _field.Default : SuperuserArgumentParser.Format( number );
			valid = _field.Valid( value );
		}
		Display( value, valid );
		_editor.Change( _field, _saved, value, valid );
	}

	public void Flush()
	{
		if ( _entry is not null ) { Change( _entry.Text ?? "" ); return; }
		var slider = _row.Slider;
		if ( slider is null ) return;
		// Native sliders commit their text on Enter/blur. Preview the digits without putting an uncommitted
		// or cancelled edit in the save patch.
		if ( !slider.HasClass( "typing" ) )
		{
			if ( _typing is null ) return;
			_typing = null;
			_editor.Preview( _field, SuperuserArgumentParser.ReadNumber( _last ) );
			return;
		}
		foreach ( var child in slider.Children )
		{
			if ( child is not SuperuserUserPickerField entry || entry.Text == _typing ) continue;
			_typing = entry.Text ?? "";
			var text = _typing.Trim().Replace( ",", "." ).Replace( "−", "-" );
			var number = SuperuserArgumentParser.IsNumber( text ) ? SuperuserArgumentParser.ReadNumber( text ) : double.NaN;
			_editor.Preview( _field, Math.Round( Math.Clamp( number, _field.Min, _field.Max ), slider.Decimals ) );
			break;
		}
	}
}
