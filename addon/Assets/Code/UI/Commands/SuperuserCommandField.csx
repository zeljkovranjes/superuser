/// <summary>One registry argument. The picker displays a name, but its value and any saved draft use the stable ID.</summary>
public sealed class SuperuserCommandField : Sandbox.UI.Panel
{
	const int MostSuggested = 8;
	SuperuserArgumentDescriptor _argument;
	SuperuserUserPickerField _text;
	SuperuserSecretField _secret;
	SuperuserUserPicker _picker;
	SuperuserSuggestField _maps;
	Task _loading;
	string _pending;
	SuperuserAvatar _avatar;
	SuperuserSegmented _presets;
	SuperuserDropdown _choice;
	System.Action _submit;
	System.Action _changed;
	string _pickedId = "";
	string _pickedName = "";
	string _seen = "";

	public SuperuserArgumentDescriptor Argument => _argument;

	public SuperuserCommandField( string command, SuperuserArgumentDescriptor argument, System.Action submit, System.Action changed )
	{
		_argument = argument;
		_submit = submit;
		_changed = changed;
		AddClass( "command-field" );
		var kind = argument.Kind;
		if ( kind == SuperuserArgumentKind.Player ) MakePicker();
		else if ( kind == SuperuserArgumentKind.Text && argument.Description == SBModule.MapHint ) MakeMaps();
		else if ( kind == SuperuserArgumentKind.Choice || kind == SuperuserArgumentKind.Boolean ) MakeChoice();
		else if ( SuperuserCommandLine.Secret( command, argument.Name ) )
		{
			_secret = AddChild( new SuperuserSecretField() );
			_secret.AddEventListener( "onsubmit", submit );
		}
		else MakeText();
	}

	void MakeMaps()
	{
		_maps = AddChild( new SuperuserSuggestField( SuperuserLocale.Text( SBModule.MapHint ) ) );
		_maps.Limit( 64 );
		_maps.KeepText = true;
		System.Action<string> search = typed => { _pending = typed; };
		_maps.Asked = search;
		System.Action<SuperuserSuggestion> picked = item => { _maps.Text = item.Key; _maps.Close(); Edited(); };
		_maps.Picked = picked;
		System.Action<string> submit = value => _submit();
		_maps.Entered = submit;
	}

	async Task MapChoices( string typed )
	{
		var matches = new List<SuperuserSuggestion>();
		var result = await Package.FindAsync( "type:map sort:popular " + typed.Replace( ':', ' ' ).Trim(), MostSuggested, 0 );
		if ( _pending is not null || !_maps.HasFieldFocus || _maps.Text != typed ) return;
		if ( result is not null && result.Packages is not null )
			foreach ( var map in result.Packages )
			{
				if ( map is null || string.IsNullOrEmpty( map.FullIdent ) ) continue;
				var id = map.FullIdent.ToLowerInvariant();
				var option = new SuperuserSuggestion();
				option.Name = map.Title ?? id;
				option.Key = id;
				option.Sub = id;
				matches.Add( option );
			}
		_maps.Show( typed, matches );
	}

	void MakePicker()
	{
		_avatar = AddChild( new SuperuserAvatar() );
		_avatar.AddClass( "hidden" );
		_picker = AddChild( new SuperuserUserPicker( SuperuserLocale.Text( "Name or Steam ID" ) ) );
		System.Action<string> asked = Suggest;
		_picker.Asked = asked;
		System.Action<SuperuserUserSuggestion> picked = user => { PickPlayer( user.SteamId, user.Name ); };
		_picker.Picked = picked;
		System.Action<string> resolved = id => { PickPlayer( id, Named( id ) ); };
		_picker.Resolved = resolved;
		System.Action<string> entered = text => { _submit(); };
		_picker.Entered = entered;
	}

	void MakeChoice()
	{
		// An optional boolean has three states: omitted, false, true. Never send false for an untouched optional.
		_choice = AddChild( new SuperuserDropdown() );
		_choice.Mono = true;
		if ( _argument.IsOptional ) _choice.Add( "", SuperuserLocale.Text( "Leave out" ) );
		var choices = _argument.Kind == SuperuserArgumentKind.Boolean ? new List<string> { "false", "true" } : _argument.Choices;
		for ( int i = 0; i < choices.Count && i < SuperuserUiLimits.MostChoices; i++ ) _choice.Add( choices[i], choices[i] );
		_choice.Default = _argument.IsOptional ? "" : choices[0];
		_choice.Set( _choice.Default, false );
		System.Action<string> changed = value => { Edited(); Focus(); };
		AcceptsFocus = true;
		_choice.Changed = changed;
	}

	void MakeText()
	{
		_text = AddChild( new SuperuserUserPickerField() );
		_text.AddClass( "superuser-field" );
		_text.MaxLength = SuperuserTokenizer.MaximumTokenLength;
		_text.AllowEmojiReplace = false;
		System.Func<string, bool> key = Key;
		_text.Keys = key;
		var kind = _argument.Kind;
		_text.SetClass( "mono", kind != SuperuserArgumentKind.Text );
		if ( kind == SuperuserArgumentKind.Integer || kind == SuperuserArgumentKind.Number )
			_text.Placeholder = _argument.HasBounds ? SuperuserArgumentParser.Format( _argument.Minimum ) + " to " + SuperuserArgumentParser.Format( _argument.Maximum ) : SuperuserLocale.Text( kind == SuperuserArgumentKind.Integer ? "A whole number" : "A number" );
		else if ( kind == SuperuserArgumentKind.Text ) _text.Placeholder = _argument.Description;
		if ( kind != SuperuserArgumentKind.Duration ) return;
		AddClass( "duration" );
		_text.Placeholder = SuperuserLocale.Text( "Custom" );
		_presets = AddChild( new SuperuserSegmented() );
		_presets.AddClass( "command-presets" );
		_presets.Add( "10m", "10m", "", "" );
		_presets.Add( "1h", "1h", "", "" );
		_presets.Add( "1d", "1d", "", "" );
		_presets.Add( "perm", SuperuserLocale.Text( "Perm" ), "", "" );
		System.Action<string> preset = value => { _text.Text = value; _text.CaretPosition = value.Length; _text.Focus(); };
		_presets.Changed = preset;
	}

	bool Key( string button )
	{
		if ( button != "enter" && button != "pad_enter" ) return false;
		_submit();
		return true;
	}

	public string Typed()
	{
		if ( _maps is not null ) return _maps.Text.Trim();
		if ( _secret is not null ) return _secret.Secret;
		if ( _choice is not null ) return _choice.Value ?? "";
		if ( _picker is null ) return (_text.Text ?? "").Trim();
		var typed = _picker.Text.Trim();
		if ( _pickedId != "" && typed == _pickedName ) return _pickedId;
		var id = SuperuserSteamIdText.Find( typed );
		if ( id != "" ) return id;
		// Typing an exact name and pressing Enter before the debounced list opens must be as safe as picking it.
		if ( typed == "" || SuperuserSteamId.IsDigits( typed ) ) return typed;
		var lower = typed.ToLowerInvariant();
		var players = SuperuserMenuSections.Data( this ).Players();
		for ( int i = 0; i < players.Count && i < SuperuserArgumentParser.MaximumOnlinePlayers; i++ )
		{
			var player = players[i];
			if ( !player.Online || (player.Name ?? "").ToLowerInvariant() != lower ) continue;
			if ( id != "" ) return typed;
			id = player.SteamId;
		}
		if ( id == "" ) return typed;
		// Keep the resolved ID if another player takes this exact name between preview and submit.
		_pickedId = id;
		_pickedName = typed;
		return id;
	}

	public void Restore( string value )
	{
		if ( _maps is not null ) _maps.Text = value;
		else if ( _secret is not null ) _secret.Fill( value );
		else if ( _choice is not null ) _choice.Set( value, false );
		else if ( _picker is not null )
		{
			var id = SuperuserSteamIdText.Find( value );
			if ( id != "" ) PickPlayer( id, Named( id ) );
			else PickPlayer( "", value );
		}
		else
		{
			_text.Text = value;
			_text.CaretPosition = value.Length;
			MarkPreset();
		}
	}

	public void Clear()
	{
		Restore( _choice is not null ? _choice.Default : "" );
		Edited();
	}

	public void Close()
	{
		if ( _maps is not null ) { _pending = null; _maps.Close(); }
		if ( _picker is not null ) _picker.Close();
		if ( _choice is not null ) _choice.Close();
		if ( _secret is not null ) _secret.Forget();
	}

	public void FocusFirst()
	{
		if ( _maps is not null ) _maps.FocusField();
		else if ( _picker is not null ) _picker.FocusField();
		else if ( _choice is not null ) _choice.Focus();
		else if ( _secret is not null ) _secret.Focus();
		else _text.Focus();
	}

	void Edited()
	{
		RemoveClass( "invalid" );
		_changed();
	}

	public override void Tick()
	{
		base.Tick();
		if ( _pending is not null && (_loading is null || _loading.IsCompleted) )
		{
			var search = _pending;
			_pending = null;
			_loading = MapChoices( search );
		}
		var raw = _maps is not null ? _maps.Text : _picker is not null ? _picker.Text : _text is not null ? _text.Text : _secret is not null ? _secret.Text : null;
		if ( raw is null || raw == _seen ) return;
		_seen = raw;
		if ( _picker is not null && _pickedId != "" && raw.Trim() != _pickedName )
		{
			_pickedId = "";
			_pickedName = "";
			_avatar.AddClass( "hidden" );
		}
		MarkPreset();
		Edited();
	}

	void MarkPreset()
	{
		if ( _presets is null ) return;
		var typed = (_text.Text ?? "").Trim().ToLowerInvariant();
		_presets.Set( typed == "permanent" ? "perm" : typed, false );
	}

	void PickPlayer( string steamId, string name )
	{
		_pickedId = steamId;
		// The shared picker consumes Enter on a bare ID to resolve it. A resolved offline ID is already selected.
		_pickedName = string.IsNullOrWhiteSpace( name ) || name == steamId ? steamId : name.Trim();
		if ( steamId != "" && SuperuserSteamIdText.IsId( _pickedName ) ) _pickedName = SuperuserLocale.Text( "Steam ID" ) + ": " + steamId;
		_picker.Text = _pickedName;
		_seen = _picker.Text;
		_avatar.Show( _pickedId );
		_avatar.SetClass( "hidden", _pickedId == "" );
		Edited();
	}

	// The host checks every target again. Never suggest a known self/immune target for a punitive argument.
	public static string Refusal( SuperuserArgumentDescriptor argument, SuperuserMenuData data, string id, SuperuserMenuPlayer player )
	{
		var policy = argument.TargetPolicy;
		if ( policy != SuperuserTargetPolicy.PunitiveOnlinePlayer && policy != SuperuserTargetPolicy.PunitiveAnyPlayer ) return "";
		if ( id == data.SteamId() ) return SuperuserLocale.Text( "You can't do this to yourself." );
		return player is null ? "" : player.Refused ?? "";
	}

	void Suggest( string typed )
	{
		var data = SuperuserMenuSections.Data( this );
		var players = data.Players();
		var lower = typed.ToLowerInvariant();
		var found = new List<SuperuserUserSuggestion>();
		for ( int i = 0; i < players.Count && found.Count < MostSuggested; i++ )
		{
			var player = players[i];
			if ( !player.Online || Refusal( _argument, data, player.SteamId, player ) != "" ) continue;
			if ( !(player.Name ?? "").ToLowerInvariant().Contains( lower ) && !player.SteamId.StartsWith( typed ) ) continue;
			var user = new SuperuserUserSuggestion();
			user.SteamId = player.SteamId;
			user.Name = player.Name;
			user.Role = player.RankTitle;
			found.Add( user );
		}
		_picker.Show( typed, found, "" );
	}

	string Named( string steamId )
	{
		var player = SuperuserLogActions.Online( SuperuserMenuSections.Data( this ), steamId );
		return player is null ? steamId : player.Name;
	}
}
