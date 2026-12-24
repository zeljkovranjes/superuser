/// <summary>Bindings write only to the local config object, including catalog and rule list edits.</summary>
public sealed class SBRecordFieldEditor : Sandbox.UI.Panel
{
	SBRecordField _field;
	JsonObject _config;
	SuperuserTextField _entry;
	Sandbox.UI.Label _problem;
	string _value;

	public SBRecordFieldEditor( SBRecordField field, JsonObject config, List<SuperuserSuggestion> tools )
	{
		_field = field;
		_config = config;
		_value = config[field.Id].GetValue<string>();
		AddClass( "sb-stack record-field" );
		if ( field.Kind == "list" )
		{
			Rules( tools );
			return;
		}
		var line = AddChild<Sandbox.UI.Panel>( "record-property" );
		var label = field.Label;
		if ( field.Kind == "number" ) label += " (" + SuperuserArgumentParser.Format( field.Min ) + " – " + SuperuserArgumentParser.Format( field.Max ) + ")";
		SuperuserText.Clip( line.AddChild( new Sandbox.UI.Label( label, "record-key" ) ) ).Tooltip = label;
		if ( field.Kind == "toggle" )
		{
			var toggle = line.AddChild( new SuperuserToggle() );
			toggle.Set( _value == "true", false );
			System.Action<bool> change = on => { Set( on ? "true" : "false" ); };
			toggle.Changed = change;
		}
		else if ( field.Kind == "select" )
		{
			var select = line.AddChild( new SuperuserDropdown() );
			foreach ( var option in field.Options.Split( '|' ) ) select.Add( option, option );
			select.Set( _value, false );
			System.Action<string> change = Set;
			select.Changed = change;
		}
		else if ( field.Kind == "color" )
		{
			System.Action<string> change = Set;
			ColorField( line, _value, change );
		}
		else if ( field.Kind == "assets" ) Assets( line );
		else
		{
			var sound = field.Kind == "sound";
			_entry = SuperuserSearchInput.Plain( line, sound ? "sounds/...sound" : field.Initial, label, sound ? 256 : 512 );
			_entry.Text = _value;
		}
	}

	public static void ColorField( Sandbox.UI.Panel parent, string initial, System.Action<string> changed )
	{
		var line = parent.AddChild<Sandbox.UI.Panel>( "record-line" );
		var swatch = line.AddChild( new SuperuserColourSwatch() );
		swatch.Show( initial );
		System.Action<string> choose = hex => { swatch.Show( hex ); changed( hex ); };
		System.Action pick = () => { SuperuserColourPanel.OpenBelow( swatch, swatch.Hex, choose, choose ); };
		swatch.Clicked = pick;
		swatch.EditHex( choose, choose );
	}

	void Set( string value )
	{
		if ( value == _value ) return;
		_value = value;
		_config[_field.Id] = JsonValue.Create( value );
	}

	public void Flush()
	{
		if ( _entry is not null ) Set( _entry.Text ?? "" );
	}

	void Assets( Sandbox.UI.Panel parent )
	{
		SuperuserButton browse = null;
		System.Action open = () =>
		{
			var setting = new SuperuserMenuSetting();
			setting.Kind = "list";
			setting.ListUI = "asset_picker";
			setting.Title = _field.Label;
			setting.Catalog = _field.Options;
			setting.AllowManualId = true;
			setting.Value = _value;
			System.Action<string> changed = value =>
			{
				if ( !browse.IsValid() || IsDeleting ) return;
				Set( value );
				browse.Text = SuperuserMenuSettingRow.AssetLabel( value );
			};
			var picker = SuperuserListPicker.Catalog( setting.Catalog ) ?? new SuperuserListPicker();
			picker.OpenDraft( this, setting, changed );
		};
		browse = parent.AddChild( new SuperuserButton( SuperuserMenuSettingRow.AssetLabel( _value ), "secondary", open ) );
	}

	void Rules( List<SuperuserSuggestion> tools )
	{
		var tab = new SuperuserRuleListTab();
		tab.Id = _field.Id;
		tab.Label = _field.Label;
		tab.Default = _field.Initial;
		tab.Limit = SuperuserSettingDefinition.MaximumBlocklistItemLength;
		tab.Placeholder = SuperuserLocale.Text( "Add an item..." );
		tab.Description = SuperuserLocale.Text( "Enter to add an item" );
		if ( _field.Options == "registered_tools" )
		{
			tab.Autocomplete = tools;
			tab.Suggestions = SuperuserListPicker.Catalog( _field.Options );
		}
		tab.Read( _value );
		var header = AddChild<Sandbox.UI.Panel>( "record-rule-actions" );
		var editor = AddChild( new SuperuserRuleListEditor( header ) );
		_problem = AddChild( new Sandbox.UI.Label( "", "record-notice error hidden" ) );
		System.Action<string, string, bool> edit = ( id, item, add ) =>
		{
			if ( add )
			{
				if ( tab.Entries.Count >= 64 || _value.Length + item.Length + 1 > 4096 )
				{
					_problem.Text = SuperuserLocale.Text( "The list is full." );
					_problem.RemoveClass( "hidden" );
					return;
				}
				tab.Entries.Add( item );
			}
			else tab.Entries.Remove( item );
			_problem.AddClass( "hidden" );
			Set( string.Join( ",", tab.Entries ) );
			editor.Refresh( tab, _value );
		};
		System.Action<string> reset = id =>
		{
			_problem.AddClass( "hidden" );
			Set( tab.Default );
			editor.Refresh( tab, _value );
		};
		editor.Edit = edit;
		editor.Reset = reset;
		editor.SetTabs( new List<SuperuserRuleListTab> { tab } );
	}
}
