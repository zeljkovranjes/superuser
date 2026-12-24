/// <summary>List editor and explicit override dialog. A source pill lets a rank pin even the value it already inherits.</summary>
public sealed class SuperuserRanksRule : Sandbox.UI.Panel
{
	SuperuserModal _modal;
	SuperuserRanksContext _context;
	SuperuserMenuSetting _setting;
	string _rank;
	string _inherited;
	int _version = -1;
	SuperuserJellyRadio _radio;
	SuperuserDropdown _choice;
	SuperuserTextField _field;
	SuperuserRanksList _list;
	Sandbox.UI.Label _problem;

	public static void Open( Sandbox.UI.Panel owner, SuperuserRanksContext context, SuperuserMenuRank rank, SuperuserMenuSetting setting )
	{
		if ( rank is null || setting is null || !owner.IsValid() ) return;
		var current = context.Find( rank.Id );
		if ( !SuperuserRanksGameplay.MayEdit( context.Data, current ) ) return;
		var rule = SuperuserRanksGameplay.Find( context.Data, setting.Key );
		if ( rule is null || SuperuserRanksGameplay.Unlimited( current, rule ) ) return;
		var title = SuperuserRanksRules.Title( current ) + " / " + SuperuserLocale.Text( rule.Title );
		var modal = SuperuserModal.Open( owner, rule.Kind == "list" ? "lg" : "md", title, rule.Key );
		var editor = modal.Body.AddChild( new SuperuserRanksRule() );
		editor.Fill( modal, context, current, rule );
	}

	void Fill( SuperuserModal modal, SuperuserRanksContext context, SuperuserMenuRank rank, SuperuserMenuSetting setting )
	{
		_modal = modal;
		_context = context;
		_rank = rank.Id;
		_setting = setting;
		_inherited = SuperuserRanksGameplay.InheritedRank( rank, setting );
		StyleSheet.Load( "Code/UI/Ranks/SuperuserRanks.scss" );
		AddClass( "ranks-rule" );
		var own = setting.Override( _rank );
		var inherited = SuperuserRanksGameplay.ValueAt( setting, _inherited );
		var value = own ?? inherited;
		if ( setting.Description != "" ) AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( setting.Description ), "modal-text" ) );
		var source = SuperuserRanksGameplay.SourceLabel( context, _rank, _inherited );
		AddChild( new Sandbox.UI.Label( source + ": " + SuperuserRanksGameplay.Display( inherited ), "ranks-note" ) );
		if ( _inherited != "" )
			AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Server" ) + ": " + SuperuserRanksGameplay.Display( setting.Value ), "ranks-note" ) );
		if ( setting.Kind == "bool" )
		{
			_radio = AddChild( new SuperuserJellyRadio() );
			var protection = setting.Key.StartsWith( "gameplay.protect_" );
			_radio.Choices( new List<string> { "true", "false" }, new List<string> {
				SuperuserLocale.Text( protection ? "On" : "Allow" ), SuperuserLocale.Text( protection ? "Off" : "Deny" ) }, value, false );
		}
		else if ( setting.Kind == "list" ) _list = AddChild( new SuperuserRanksList( setting, value ) );
		else if ( ShortChoices( setting ) ) _radio = Radio( this, setting, value );
		else if ( setting.Kind == "choice" )
		{
			_choice = AddChild( new SuperuserDropdown() );
			foreach ( var choice in setting.Choices ) _choice.Add( choice, SuperuserLocale.Text( choice ) );
			_choice.Set( value, false );
		}
		else
		{
			if ( setting.Kind == "integer" || setting.Kind == "number" )
			{
				var range = SuperuserArgumentParser.Format( setting.Min ) + " – " + SuperuserArgumentParser.Format( setting.Max );
				AddChild( new Sandbox.UI.Label( range ) ).AddClass( "ranks-field-title" );
			}
			_field = AddChild( new SuperuserTextField() );
			_field.AddClass( "superuser-field" );
			_field.MaxLength = SuperuserSettingDefinition.MaximumTextLength;
			_field.Text = value;
			System.Func<string, bool> keys = button =>
			{
				if ( button != "enter" && button != "pad_enter" ) return false;
				Save();
				return true;
			};
			_field.Keys = keys;
			_field.Focus();
		}
		_problem = AddChild( new Sandbox.UI.Label( "" ) );
		_problem.AddClass( "ranks-problem hidden" );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "ghost", cancel );
		System.Action reset = () => { Send( null ); };
		var inherit = modal.AddAction( SuperuserLocale.Text( "Inherit" ), "secondary", reset );
		inherit.SetEnabled( own is not null, SuperuserLocale.Text( "Already inherited." ) );
		System.Action save = Save;
		modal.AddAction( SuperuserLocale.Text( "Save override" ), "primary", save );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _modal is null || _modal.Layer.IsClosing ) return;
		var data = _context.Data;
		if ( _version == data.Version() ) return;
		_version = data.Version();
		if ( !SuperuserRanksGameplay.MayEdit( data, _context.Find( _rank ) ) || SuperuserRanksGameplay.Find( data, _setting.Key ) is null )
			_modal.Close();
	}

	void Problem( string text )
	{
		_problem.Text = SuperuserLocale.Text( text );
		_problem.RemoveClass( "hidden" );
	}

	void Save()
	{
		if ( _list is not null && !_list.FinishEntry() ) return;
		var value = _list is not null ? _list.Value : _radio is not null ? _radio.Value
			: _choice is not null ? _choice.Value : (_field.Text ?? "").Trim();
		if ( value.Length > SuperuserTokenizer.MaximumTokenLength )
		{
			Problem( "This list is too long for one command. Remove some entries before saving." );
			return;
		}
		Send( value );
	}

	void Send( string value )
	{
		if ( _modal.Layer.IsClosing ) return;
		if ( value == _setting.Override( _rank ) )
		{
			_modal.Close();
			return;
		}
		var request = Submit( this, _context, _rank, _setting, _inherited, value );
		if ( request > 0 ) _modal.Close();
		else Problem( request < 0 ? "This rule or your access changed. Reopen the rule before editing." : "That command is empty or too long." );
	}

	// Check the draft's *effective* baseline too: an ancestor can change while the server value stays the same.
	public static int Submit( Sandbox.UI.Panel owner, SuperuserRanksContext context, string id, SuperuserMenuSetting setting, string inherited, string value )
	{
		var rank = context.Find( id );
		if ( !SuperuserRanksGameplay.MayEdit( context.Data, rank ) ) return -1;
		var current = SuperuserRanksGameplay.Find( context.Data, setting.Key );
		if ( current is null || current.Kind != setting.Kind || current.Value != setting.Value
			|| current.Override( id ) != setting.Override( id ) || SuperuserRanksGameplay.InheritedRank( rank, current ) != inherited
			|| SuperuserRanksGameplay.ValueAt( current, inherited ) != SuperuserRanksGameplay.ValueAt( setting, inherited ) ) return -1;
		// The host records the inverse of the actual stored override. An empty list is a set, never a reset.
		var line = value is null ? "reset " + current.Key : "set " + current.Key + " " + SuperuserMenuLines.Quote( value );
		return SuperuserMenuSections.Change( owner, line + " --rank " + id, "", "" );
	}

	public static bool ShortChoices( SuperuserMenuSetting setting )
	{
		if ( setting.Kind != "choice" || setting.Choices.Count < 2 || setting.Choices.Count > 4 ) return false;
		int length = 0;
		foreach ( var value in setting.Choices ) length += SuperuserLocale.Text( value ).Length;
		return length <= 24;
	}

	public static SuperuserJellyRadio Radio( Sandbox.UI.Panel parent, SuperuserMenuSetting setting, string value )
	{
		var labels = new List<string>();
		foreach ( var choice in setting.Choices ) labels.Add( SuperuserLocale.Text( choice ) );
		var radio = parent.AddChild( new SuperuserJellyRadio() );
		radio.Choices( setting.Choices, labels, value, false );
		return radio;
	}
}

/// <summary>Settings-style controls, bound only to rank commands. Search and schema comparison reuse Settings metadata.</summary>
public sealed class SuperuserRankRuleRow : Sandbox.UI.Panel
{
	SuperuserRanksContext _context;
	SuperuserPropertySection _section;
	SuperuserSettingsItem _item;
	string _rank;
	string _inherited;
	string _value;
	string _words;
	bool _own;
	bool _unlimited;
	SuperuserButton _source;
	SuperuserStepper _stepper;
	SuperuserJellyRadio _radio;
	SuperuserTextField _field;
	SuperuserButton _list;
	float _movedAt = -1f;
	int _request;
	bool _updated;

	public static SuperuserRankRuleRow Make( SuperuserPropertySection section, SuperuserRanksContext context, SuperuserMenuRank rank, SuperuserMenuSetting setting )
	{
		var row = section.Add( new SuperuserPropertyRow( SuperuserLocale.Text( setting.Title ), "rank-" + setting.Kind ) );
		var control = row.AddChild( new SuperuserRankRuleRow() );
		control.Build( section, context, rank, setting, row );
		return control;
	}

	void Build( SuperuserPropertySection section, SuperuserRanksContext context, SuperuserMenuRank rank, SuperuserMenuSetting setting, SuperuserPropertyRow row )
	{
		_context = context;
		_section = section;
		_rank = rank.Id;
		_item = new SuperuserSettingsItem( setting.Key, setting.Title, setting.Description );
		_item.Row = row;
		_item.Setting = setting;
		var label = row.GetChild( 0, false );
		label.Tooltip = "";
		var name = label.GetChild( 0, false );
		var heading = label.AddChild<Sandbox.UI.Panel>( "rule-heading" );
		name.Parent = heading;
		System.Action edit = Edit;
		_source = SuperuserTagPill.Add( heading, "", "", edit );
		if ( setting.Description != "" ) label.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( setting.Description ), "settings-description" ) );
		_unlimited = SuperuserRanksGameplay.Unlimited( rank, setting );
		if ( _unlimited )
		{
			row.AddClass( "studio-readonly" );
			AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Never limited" ), "settings-studio-value" ) );
			Refresh( rank, setting );
			return;
		}
		System.Func<bool> modified = () => _own;
		row.ChangedWhen = modified;
		System.Action reset = () => { if ( _own ) Send( null ); };
		row.ResetWith = reset;
		AddClass( "setting-keeper" );
		SUNetGate.Over( row, context.Data, "set" );
		if ( setting.Kind == "bool" )
		{
			var toggle = row.AddToggle();
			System.Action<bool> flip = on => { Send( on ? "true" : "false" ); };
			toggle.Changed = flip;
		}
		else if ( setting.Kind == "integer" )
		{
			_stepper = AddChild( new SuperuserStepper() );
			_stepper.Min = (long)MathF.Round( setting.Min );
			_stepper.Max = (long)MathF.Round( setting.Max );
			System.Action<long> step = number => { Send( SuperuserArgumentParser.Whole( number ) ); };
			_stepper.Changed = step;
		}
		else if ( setting.Kind == "number" )
		{
			var slider = row.AddSlider();
			slider.Min = setting.Min;
			slider.Max = setting.Max;
			slider.Step = setting.Step;
			slider.Decimals = setting.Step > 0f && setting.Step < 0.01f ? 3 : 2;
			System.Action<float> moved = number => { _movedAt = RealTime.Now; };
			slider.Changed = moved;
		}
		else if ( SuperuserRanksRule.ShortChoices( setting ) )
		{
			AddClass( "rule-radio" );
			_radio = SuperuserRanksRule.Radio( this, setting, setting.Value );
			System.Action<string> choose = value => { Send( value ); };
			_radio.Changed = choose;
		}
		else if ( setting.Kind == "choice" )
		{
			var dropdown = row.AddDropdown();
			foreach ( var choice in setting.Choices ) dropdown.Add( choice, SuperuserLocale.Text( choice ) );
			System.Action<string> choose = value => { Send( value ); };
			dropdown.Changed = choose;
		}
		else if ( setting.Kind == "list" )
		{
			_list = AddChild( new SuperuserButton( "", "secondary rule-list-value", edit ) );
			SuperuserIcons.Add( _list, "pop-out" );
		}
		else
		{
			_field = AddChild( new SuperuserTextField() );
			_field.AddClass( "superuser-field setting-field" );
			_field.MaxLength = SuperuserSettingDefinition.MaximumTextLength;
			System.Func<string, bool> enter = key =>
			{
				if ( key != "enter" && key != "pad_enter" ) return false;
				Send( (_field.Text ?? "").Trim() );
				return true;
			};
			_field.Keys = enter;
		}
		if ( ChildrenCount == 0 ) AddClass( "binding-only" );
		Refresh( rank, setting );
	}

	public bool Refresh( SuperuserMenuRank rank, SuperuserMenuSetting setting )
	{
		if ( !_item.Refresh( setting ) ) return false;
		if ( _unlimited )
		{
			var why = SuperuserLocale.Text( rank.Id == SuperuserRanksRules.Owner ? "Owner default" : "Excluded rank" );
			SuperuserTagPill.Set( _source, why, "" );
			_words = (_section.Title + " " + why).ToLowerInvariant();
			return true;
		}
		_inherited = SuperuserRanksGameplay.InheritedRank( rank, setting );
		_own = setting.Override( _rank ) is not null;
		var source = _own ? _rank : _inherited;
		var label = SuperuserRanksGameplay.SourceLabel( _context, _rank, source );
		SuperuserTagPill.Set( _source, label, _own ? "config" : "" );
		_item.Row.SetClass( "is-modified", _own );
		var value = SuperuserRanksGameplay.ValueAt( setting, source );
		_words = (_section.Title + " " + SuperuserLocale.Text( _section.Title ) + " " + source + " " + label + " "
			+ value + " " + SuperuserRanksGameplay.Display( value )).ToLowerInvariant();
		var fallback = SuperuserRanksGameplay.ValueAt( setting, _inherited );
		var row = _item.Row;
		if ( row.Toggle is not null ) row.Toggle.Default = fallback == "true";
		if ( row.Dropdown is not null ) row.Dropdown.Default = fallback;
		if ( _stepper is not null ) _stepper.Default = SuperuserArgumentParser.ReadInteger( fallback );
		var movedDefault = false;
		if ( row.Slider is not null )
		{
			var number = (float)SuperuserArgumentParser.ReadNumber( fallback );
			movedDefault = row.Slider.Default != number;
			row.Slider.Default = number;
		}
		if ( _value != value || movedDefault && _movedAt < 0f )
		{
			_value = value;
			if ( _request == 0 ) Apply();
			else _updated = true;
		}
		return true;
	}

	public bool Show( string[] terms, bool own )
	{
		var visible = (!own || _own) && _item.Matches( terms, _words );
		_item.Row.SetClass( "hidden", !visible );
		if ( visible ) _section.RemoveClass( "hidden" );
		return visible;
	}

	void Apply()
	{
		_movedAt = -1f;
		_updated = false;
		var row = _item.Row;
		if ( row.Toggle is not null ) row.Toggle.Set( _value == "true", false );
		else if ( row.Slider is not null ) row.Slider.Set( (float)SuperuserArgumentParser.ReadNumber( _value ), false );
		else if ( row.Dropdown is not null ) row.Dropdown.Set( _value, false );
		else if ( _radio is not null ) _radio.Set( _value, false );
		else if ( _stepper is not null ) _stepper.Set( SuperuserArgumentParser.ReadInteger( _value ), false );
		else if ( _list is not null ) _list.Text = SuperuserRanksGameplay.Display( _value );
		else _field.Text = _value;
	}

	void Edit()
	{
		if ( IsValid ) SuperuserRanksRule.Open( this, _context, _context.Find( _rank ), _item.Setting );
	}

	void Send( string value )
	{
		_movedAt = -1f;
		if ( !IsValid || _request == 0 && _item.Setting.Override( _rank ) == value ) return;
		_updated = false;
		_request = SuperuserRanksRule.Submit( this, _context, _rank, _item.Setting, _inherited, value );
		if ( _request <= 0 )
		{
			_request = 0;
			Apply();
		}
	}

	public override void Tick()
	{
		base.Tick();
		if ( _movedAt >= 0f && RealTime.Now - _movedAt >= 0.5f )
		{
			var slider = _item.Row.Slider;
			if ( slider.IsDragging ) return;
			var places = slider.Decimals == 3 ? 1000.0 : 100.0;
			var rounded = Math.Round( slider.Value * places ) / places;
			Send( SuperuserArgumentParser.Format( Math.Clamp( rounded, (double)slider.Min, (double)slider.Max ) ) );
		}
		if ( _request == 0 ) return;
		var result = _context.Data.Result( _request );
		if ( result is not null && result.State == "pending" ) return;
		_request = 0;
		if ( _movedAt < 0f && (_updated || result is null || result.State != "ok") ) Apply();
	}
}
