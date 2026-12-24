/// <summary>
/// One setting as a property row, the same everywhere (Settings, a module's page): a toggle for "bool", a slider for
/// "number" (sent once it settles), a stepper for "integer", a dropdown for "choice", a list editor for "list" (each
/// add or remove sends), a field for "text" (Enter sends). A change runs
/// <c>set &lt;key&gt; &lt;value&gt;</c> on the host with the menu's feedback; a refused change puts the control back.
/// <see cref="Show"/> takes a new value from the host without sending anything.
/// </summary>
public sealed class SuperuserMenuSettingRow : Sandbox.UI.Panel
{
	const float SettleSeconds = 0.5f;

	SuperuserMenuSetting _setting;
	SuperuserPropertyRow _row;
	SuperuserTextField _field;
	SuperuserCodeEntry _document;
	SuperuserButton _saveDocument;
	SuperuserStepper _stepper;
	SuperuserListEditor _list;
	SuperuserListSuggestions _suggestions;
	SuperuserSuggestField _suggest;
	Sandbox.UI.Panel _chips;
	SuperuserButton _assets;
	string _hostValue = "";
	string _sent = "";
	string _waiting = "";
	float _changedAt = -1f;
	int _request;
	bool _hostUpdated;
	System.Action DraftChanged;
	public bool Stage( System.Action changed )
	{
		if ( _setting.Kind == "list" || DraftChanged is not null || _row.Parent is null ) return false;
		DraftChanged = changed;
		if ( _saveDocument is not null ) _saveDocument.AddClass( "hidden" );
		return true;
	}
	public bool PendingEdit => _request == 0 && _waiting != _sent;
	public string DraftKey => _setting.Key;
	public string DraftText => _waiting;

	public void CommitDraft()
	{
		if ( DraftChanged is null || _request != 0 ) return;
		if ( !IsVisible || _row.IsDeleting ) return;
		if ( _field is not null ) _waiting = (_field.Text ?? "").Trim();
		if ( _document is not null ) _waiting = _document.Source;
		if ( _waiting != _sent ) Send();
	}

	/// <summary>Adds <paramref name="setting"/>'s row to <paramref name="section"/> and returns it.</summary>
	public static SuperuserPropertyRow Make( SuperuserMenuSetting setting, SuperuserPropertySection section )
	{
		var title = setting.Title != "" ? SuperuserLocale.Text( setting.Title ) : setting.Key;
		var description = setting.Description != "" ? SuperuserLocale.Text( setting.Description ) : "";
		var row = section.Add( new SuperuserPropertyRow( title, "setting-" + setting.Kind ) );
		if ( setting.Editor != "" )
		{
			row.AddClass( "studio-readonly" );
			row.SetTip( SuperuserLocale.Format( "Now edited in {0}", setting.Editor ) );
			row.AddControl( new Sandbox.UI.Label( SuperuserLocale.Text( "Read only" ), "settings-studio-value" ) );
			row.Style.PointerEvents = Sandbox.UI.PointerEvents.None;
			return row;
		}
		row.SetTip( description );
		var keeper = new SuperuserMenuSettingRow( setting, row, Catalog( setting ) );
		// Toggle, dropdown and slider controls are direct children of the row. Their binding owns no layout space.
		if ( row.Toggle is not null || row.Dropdown is not null || row.Slider is not null ) keeper.AddClass( "binding-only" );
		row.AddControl( keeper );
		SUNetGate.Over( row, SuperuserMenuSections.Data( section ), "set" );
		return row;
	}

	public static SuperuserListPicker Catalog( SuperuserMenuSetting setting ) => SuperuserListPicker.Catalog( setting.Catalog );

	SuperuserMenuSettingRow( SuperuserMenuSetting setting, SuperuserPropertyRow row, SuperuserListPicker catalog )
	{
		_setting = setting;
		_row = row;
		_hostValue = setting.Value ?? "";
		_sent = _hostValue;
		_waiting = _hostValue;
		AddClass( "setting-keeper" );
		var kind = setting.Kind ?? "text";
		if ( setting.ListUI == "asset_picker" ) MakeAssetPicker( setting.Catalog == "" && !SuperuserDupePolicy.IsList( setting.Key ) ? null : catalog ?? SuperuserListPicker.Find( setting.Key ) );
		else if ( kind == "bool" ) MakeToggle();
		else if ( kind == "number" ) MakeSlider();
		else if ( kind == "integer" ) MakeStepper();
		else if ( kind == "choice" ) MakeDropdown();
		else if ( kind == "list" ) MakeList( catalog );
		else if ( setting.Document ) MakeDocument();
		else MakeField();
		System.Action reset = ResetSetting;
		_row.ResetWith = reset;
	}

	void MakeToggle()
	{
		var toggle = _row.AddToggle();
		toggle.Default = IsTrue( _setting.Default ) != _setting.Inverted;
		toggle.Set( IsTrue( _setting.Value ) != _setting.Inverted, false );
		System.Action<bool> changed = on => { Want( on != _setting.Inverted ? "true" : "false", true ); };
		toggle.Changed = changed;
	}

	void MakeSlider()
	{
		var slider = _row.AddSlider();
		slider.Min = _setting.Min;
		slider.Max = _setting.Max;
		slider.Step = _setting.Step;
		slider.Decimals = _setting.Step > 0f && _setting.Step < 0.01f ? 3 : 2;
		slider.Default = Number( _setting.Default );
		slider.Set( Number( _setting.Value ), false );
		System.Action<float> changed = value =>
		{
			var places = slider.Decimals == 3 ? 1000.0 : 100.0;
			var rounded = Math.Round( value * places ) / places;
			Want( SuperuserArgumentParser.Format( Math.Clamp( rounded, (double)slider.Min, (double)slider.Max ) ), false );
		};
		slider.Changed = changed;
	}

	void MakeDropdown()
	{
		var dropdown = _row.AddDropdown();
		var choices = _setting.Choices;
		for ( int i = 0; choices is not null && i < choices.Count && i < 256; i++ ) dropdown.Add( choices[i], choices[i] );
		dropdown.Default = _setting.Default ?? "";
		dropdown.Set( _setting.Value ?? "", false );
		System.Action<string> changed = value => { Want( value, true ); };
		dropdown.Changed = changed;
	}

	void MakeStepper()
	{
		_stepper = AddChild( new SuperuserStepper() );
		_stepper.Min = Whole( _setting.Min );
		_stepper.Max = Whole( _setting.Max );
		_stepper.Default = Whole( Number( _setting.Default ) );
		_stepper.Set( Whole( Number( _setting.Value ) ), false );
		System.Action<long> changed = value => { Want( value.ToString(), true ); };
		_stepper.Changed = changed;
		System.Func<bool> off = () => _stepper.Value != _stepper.Default;
		_row.ChangedWhen = off;
	}

	void MakeAssetPicker( SuperuserListPicker picker )
	{
		System.Action open = () =>
		{
			if ( picker is not null ) picker.Open( this, _setting.Key );
			else SuperuserAssetPickerModal.Open( this, _setting, _setting.Catalog, new List<SuperuserPropAsset>(), null );
		};
		_assets = AddChild( new SuperuserButton( AssetLabel( _hostValue ), "secondary", open ) );
		System.Func<bool> changed = () => _hostValue != _setting.Default;
		_row.ChangedWhen = changed;
	}

	public static string AssetLabel( string value )
	{
		var count = 0;
		foreach ( var part in value.Split( ',', ';', '\n' ) ) if ( !string.IsNullOrWhiteSpace( part ) ) count++;
		return SuperuserLocale.Text( "Browse" ) + " (" + count + ")";
	}

	void MakeList( SuperuserListPicker catalog )
	{
		AddClass( "with-list" );
		if ( _setting.Choices.Count > 0 )
		{
			_chips = AddChild<Sandbox.UI.Panel>( "superuser-list-editor" ).AddChild<Sandbox.UI.Panel>( "list-items" );
			ShowChoices( _hostValue );
			System.Func<bool> changedChoices = () => _waiting != _setting.Default;
			_row.ChangedWhen = changedChoices;
			return;
		}
		var picker = catalog ?? SuperuserListPicker.Find( _setting.Key );
		if ( picker is not null )
		{
			MakePicker( picker );
			System.Func<bool> changedFromDefault = () => _waiting != _setting.Default;
			_row.ChangedWhen = changedFromDefault;
			return;
		}

		_list = AddChild( new SuperuserListEditor( SuperuserLocale.Text( "Add an item, then Enter" ) ) );
		_list.Default = _setting.Default ?? "";
		_list.Set( _setting.Value ?? "", false );
		System.Action<string> changed = value => { Want( value, true ); };
		_list.Changed = changed;
		System.Func<bool> off = () => _list.Value != _list.Default;
		_row.ChangedWhen = off;
	}

	void MakePicker( SuperuserListPicker picker )
	{
		var editor = AddChild<Sandbox.UI.Panel>( "superuser-list-editor" );
		_chips = editor.AddChild<Sandbox.UI.Panel>( "list-items" );
		ShowChips( _hostValue );
		var controls = editor.AddChild<Sandbox.UI.Panel>( "list-add" );
		_suggest = controls.AddChild( new SuperuserSuggestField( "" ) );
		_suggest.Style.FlexGrow = 1;
		_suggest.Style.FlexShrink = 1;
		_suggest.Style.MinWidth = 0;
		System.Func<string> current = () => _hostValue;
		_suggestions = new SuperuserListSuggestions( picker, _suggest, _setting.Key, current );
		System.Action<SuperuserSuggestion> pick = item => { EditItem( item.Key, true ); };
		_suggest.Picked = pick;
		// Enter before a search finishes must not save part of a name. The browser accepts manual rules.
		_suggest.Empty = SuperuserLocale.Text( "No matches. Open the browser to enter an ID." );
		System.Action<string> search = text => { _suggest.Lookup( _suggest.Text.TrimStart() ); };
		_suggest.Entered = search;
		System.Action open = () => { _suggest.Close(); picker.Open( this, _setting.Key ); };
		controls.AddChild( new SuperuserIconButton( "pop-out", SuperuserLocale.Text( _setting.Title ), "", open ) );
	}

	// A list of a few known items: every one is there to click. One that is no longer offered can still be taken out.
	void ShowChoices( string value )
	{
		_chips.DeleteChildren( true );
		var on = value.Split( ',' ).ToList();
		for ( int i = 0; i < _setting.Choices.Count; i++ )
			AddChoice( _setting.Choices[i], i < _setting.Labels.Count ? _setting.Labels[i] : _setting.Choices[i], on.Contains( _setting.Choices[i] ) );
		foreach ( var item in on )
			if ( item != "" && !_setting.Choices.Contains( item ) ) AddChoice( item, item, true );
	}

	void AddChoice( string item, string label, bool on )
	{
		System.Action flip = () => { EditItem( item, !on ); };
		var chip = SuperuserFilterChip.Add( _chips, label, "", flip );
		if ( on ) chip.LeadingIcon( "check" );
		SuperuserFilterChip.SetActive( chip, on );
	}

	void ShowChips( string value )
	{
		_chips.DeleteChildren( true );
		var entries = SuperuserSettingDefinition.RuleList( _setting.ListUI ) ? value.Split( ',', ';', '\n' ) : value.Split( ',' );
		foreach ( var part in entries )
		{
			var item = part.Trim();
			if ( item == "" ) continue;
			System.Action remove = () => { EditItem( item, false ); };
			var chip = SuperuserTagPill.Add( _chips, item, "", remove );
			SuperuserIcons.Add( chip, "close" );
		}
		_chips.SetClass( "hidden", _chips.ChildrenCount == 0 );
	}

	// Apply one item against the host's current list, never replace another admin's concurrent edits.
	void EditItem( string item, bool add )
	{
		ChangeItem( this, _setting.Key, item, add );
	}

	public static int ChangeItem( Sandbox.UI.Panel origin, string key, string item, bool add )
	{
		var setting = SuperuserModulesDetail.Setting( SuperuserMenuSections.Data( origin ).Settings(), key );
		if ( setting is null || setting.Kind != "list" ) return 0;
		var command = "set " + SuperuserMenuLines.Clean( key ) + " " + SuperuserMenuLines.Quote( item ) + (add ? " --add" : " --remove");
		var callback = setting.ListUI == "asset_picker" ? setting.OnToggle : add ? setting.OnAdd : setting.OnRemove;
		return ChangeList( origin, setting, command, callback, item );
	}

	public static int ClearList( Sandbox.UI.Panel origin, SuperuserMenuSetting setting )
	{
		return ChangeList( origin, setting, "set " + setting.Key + " \"\"", setting.OnClear, "" );
	}

	public static void ResetList( Sandbox.UI.Panel origin, string key )
	{
		var setting = SuperuserModulesDetail.Setting( SuperuserMenuSections.Data( origin ).Settings(), key );
		if ( setting is not null ) ChangeList( origin, setting, "reset " + key, setting.OnReset, "" );
	}

	// The setting write is authoritative. Only offer optional script commands after a successful write,
	// with the command's real name, arguments and permissions, just like ui.button.
	static int ChangeList( Sandbox.UI.Panel origin, SuperuserMenuSetting setting, string line, string callback, string item )
	{
		var root = SuperuserMenuSections.Root( origin );
		if ( root is null ) return 0;
		var id = root.Change( line, "", "" );
		if ( id == 0 || string.IsNullOrEmpty( callback ) ) return id;
		var name = setting.Module + "." + callback;
		System.Action offer = () =>
		{
			if ( !root.IsOpen || root.Data.CommandInfo( name ).Module != setting.Module ) return;
			foreach ( var cmd in root.Data.Commands() )
			{
				if ( cmd.Name != name ) continue;
				var args = new List<string>();
				if ( item != "" ) args.Add( item );
				SuperuserCommandForm.Open( root, cmd, args, null, false );
				break;
			}
		};
		root.Data.Result( id ).OnSuccess = offer;
		return id;
	}

	void MakeDocument()
	{
		_row.AddClass( "setting-document" );
		_document = AddChild( new SuperuserCodeEntry() );
		_document.AddClass( "superuser-field" );
		_document.Multiline = true;
		_document.IsCode = false;
		_document.MostLength = SuperuserSettingDefinition.MaximumDocumentLength;
		_document.LoadText( _hostValue );
		System.Action save = () =>
		{
			if ( _request != 0 || DraftChanged is not null ) return;
			_waiting = _document.Source;
			Send();
		};
		_saveDocument = AddChild( new SuperuserButton( "Save document", "primary", save ) );
		_saveDocument.SetEnabled( false, "" );
		System.Func<bool> off = () => _setting.HasDefault && _waiting != _setting.Default;
		_row.ChangedWhen = off;
	}

	void MakeField()
	{
		_field = AddChild( new SuperuserTextField() );
		_field.AddClass( "superuser-field" );
		_field.AddClass( "setting-field" );
		if ( (_setting.Default ?? "").Length > 32 || _hostValue.Length > 32 ) _row.AddClass( "long-value" );
		_field.Text = _setting.Value ?? "";
		_field.MaxLength = 256;
		System.Func<string, bool> keys = button =>
		{
			if ( button != "enter" ) return false;
			Want( (_field.Text ?? "").Trim(), true );
			return true;
		};
		_field.Keys = keys;
		System.Func<bool> off = () => _setting.HasDefault && _waiting != _setting.Default;
		_row.ChangedWhen = off;
	}

	void ResetSetting()
	{
		if ( !_setting.HasDefault || !_row.IsChanged ) return;
		if ( DraftChanged is not null )
		{
			var sent = _sent;
			Apply( _setting.Default );
			_sent = sent;
			DraftChanged();
			return;
		}
		if ( _request == 0 && _hostValue == _setting.Default )
		{
			Apply( _hostValue );
			return;
		}
		var id = SuperuserMenuSections.Change( this, "reset " + SuperuserMenuLines.Clean( _setting.Key ), "", "" );
		FollowReset( id );
	}

	public void FollowReset( int id )
	{
		if ( id == 0 || !_setting.HasDefault ) return;
		_request = id;
		_hostUpdated = false;
		Apply( _setting.Default );
	}

	// A new value from the admin: sent now, or once a slider settles
	void Want( string value, bool now )
	{
		_waiting = value;
		if ( DraftChanged is not null ) { DraftChanged(); return; }
		_changedAt = now ? 0f : RealTime.Now;
		if ( now ) Send();
	}

	public override void Tick()
	{
		base.Tick();
		if ( DraftChanged is not null && _field is not null && _field.HasFocus && _field.Text != _waiting ) Want( _field.Text ?? "", false );
		if ( _document is not null && _document.Source != _waiting )
		{
			_waiting = _document.Source;
			if ( DraftChanged is not null ) DraftChanged();
		}
		if ( _changedAt > 0f && !Dragging() && RealTime.Now - _changedAt >= SettleSeconds ) Send();
		if ( _request != 0 )
		{
			Follow();
			if ( _request == 0 && DraftChanged is not null ) DraftChanged();
		}
		if ( _document is not null )
		{
			_document.ReadOnly = _request != 0;
			if ( DraftChanged is null ) _saveDocument.SetEnabled( PendingEdit, "" );
		}
		if ( _suggestions is not null ) _suggestions.Update();
	}

	bool Dragging() => _row.Slider is not null && _row.Slider.IsDragging;

	bool Busy() => _changedAt > 0f || _request != 0 || Dragging();

	void Send()
	{
		_changedAt = -1f;
		var value = _waiting;
		if ( value == _sent ) return;
		var old = _sent;
		_hostUpdated = false;
		var key = SuperuserMenuLines.Clean( _setting.Key );
		_request = _setting.Document ? SBDocumentEdit.Send( this, key, value ) : SuperuserMenuSections.Change( this, "set " + key + " " + SuperuserMenuLines.Quote( value ), "", "" );
		if ( _request != 0 ) _sent = value;
		else Apply( old );
	}

	// The host's answer: refused, the control goes back to the value the host has
	void Follow()
	{
		var result = SuperuserMenuSections.Data( this ).Result( _request );
		if ( result is not null && result.State == "pending" ) return;
		_request = 0;
		if ( result is null || result.State != "ok" )
		{
			_hostUpdated = false;
			Apply( _hostValue );
			return;
		}
		if ( _hostUpdated && !Busy() )
		{
			_hostUpdated = false;
			Apply( _hostValue );
		}
	}

	/// <summary>Shows <paramref name="value"/> (from the host) without sending it.</summary>
	public void Show( string value )
	{
		value = value ?? "";
		if ( value == _hostValue ) return;
		_hostValue = value;
		if ( Busy() )
		{
			_hostUpdated = true;
			return;
		}
		Apply( value );
		if ( DraftChanged is not null ) DraftChanged();
	}

	void Apply( string value )
	{
		_sent = value;
		_waiting = value;
		_changedAt = -1f;
		if ( _row.Toggle is not null ) _row.Toggle.Set( IsTrue( value ) != _setting.Inverted, false );
		else if ( _row.Slider is not null ) _row.Slider.Set( Number( value ), false );
		else if ( _row.Dropdown is not null ) _row.Dropdown.Set( value, false );
		else if ( _stepper is not null ) _stepper.Set( Whole( Number( value ) ), false );
		else if ( _list is not null ) _list.Set( value, false );
		else if ( _chips is not null && _setting.Choices.Count > 0 ) ShowChoices( value );
		else if ( _chips is not null ) ShowChips( value );
		else if ( _assets is not null ) _assets.Text = AssetLabel( value );
		else if ( _document is not null && _document.Source != value ) _document.LoadText( value );
		else if ( _field is not null && !_field.HasFocus ) _field.Text = value;
	}

	static bool IsTrue( string value ) => value == "true" || value == "1" || value == "True";

	static long Whole( float value ) => (long)MathF.Round( value );

	// Numbers travel as text written with a point; parsed by hand (CultureInfo is out of reach)
	static float Number( string text )
	{
		text = (text ?? "").Trim();
		var negative = text.StartsWith( "-" );
		if ( negative ) text = text.Substring( 1 );
		var whole = 0.0;
		var fraction = 0.0;
		var scale = 1.0;
		var point = false;
		for ( int i = 0; i < text.Length && i < 32; i++ )
		{
			var c = text[i];
			if ( c == '.' && !point ) { point = true; continue; }
			if ( c < '0' || c > '9' ) break;
			if ( point )
			{
				scale *= 10.0;
				fraction += (c - '0') / scale;
			}
			else whole = whole * 10.0 + (c - '0');
		}
		var value = (float)(whole + fraction);
		return negative ? -value : value;
	}
}
