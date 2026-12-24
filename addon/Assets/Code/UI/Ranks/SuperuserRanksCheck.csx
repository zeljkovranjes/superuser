/// <summary>Read-only permission and immunity preview. Only show an answer for the current inputs.</summary>
public sealed class SuperuserRanksCheck : Sandbox.UI.Panel
{
	SuperuserRanksContext _context;
	SuperuserModal _modal;
	SuperuserUserPicker _player;
	SuperuserUserPicker _target;
	SuperuserSuggestField _key;
	SuperuserChip _badge;
	SuperuserStatusMark _reason;
	string _subject = "";
	string _against = "";
	string _playerText = "";
	string _targetText = "";
	string _permission = "";
	string _asked;
	int _version = -1;
	float _due = -1f;

	public static void Open( Sandbox.UI.Panel parent, SuperuserRanksContext context )
	{
		if ( !context.Data.Has( SuperuserPermissions.PermissionsExplain ) ) return;
		var modal = SuperuserModal.Open( parent, "sm", SuperuserLocale.Text( "Check Access" ), SuperuserLocale.Text( "Choose a permission, a target, or both." ) );
		modal.StyleSheet.Load( SuperuserRanksSection.StyleSheetPath );
		var check = modal.Body.AddChild( new SuperuserRanksCheck() );
		check.Fill( modal, context );
	}

	void Fill( SuperuserModal modal, SuperuserRanksContext context )
	{
		_modal = modal;
		_context = context;
		AddClass( "rank-check" );
		_player = Picker( SuperuserLocale.Text( "Player" ), false );
		SuperuserSectionHeader.Add( this, SuperuserLocale.Text( "Permission" ) );
		_key = AddChild( new SuperuserSuggestField( "admin.players.ban" ) );
		_key.KeepText = true;
		_key.Limit( SuperuserKey.MaximumLength );
		System.Action<string> keys = text => { _asked = text; _version = -1; };
		_key.Asked = keys;
		System.Action<SuperuserSuggestion> picked = item => { _asked = null; CheckNow(); };
		_key.Picked = picked;
		System.Action<string> enter = text => { _asked = null; CheckNow(); };
		_key.Entered = enter;
		_target = Picker( SuperuserLocale.Text( "Target player" ), true );
		var result = AddChild<Sandbox.UI.Panel>( "role-result" );
		_badge = SuperuserStatusBadge.Add( result, "", "neutral" );
		_reason = result.AddChild( new SuperuserStatusMark( "" ) );
		_reason.AddClass( "ranks-note" );
		Answer( "", SuperuserLocale.Text( "Pick a player first." ) );
		_player.FocusField();
	}

	SuperuserUserPicker Picker( string title, bool target )
	{
		SuperuserSectionHeader.Add( this, title );
		var picker = AddChild( new SuperuserUserPicker( SuperuserLocale.Text( "Name or Steam ID" ) ) );
		System.Action<string> ask = text => Find( picker, text );
		picker.Asked = ask;
		System.Action<string> resolve = id =>
		{
			// Identity is explicit even for two online players with the same name.
			if ( target ) { _against = id; _targetText = picker.Text; }
			else { _subject = id; _playerText = picker.Text; _key.FocusField(); }
			CheckNow();
		};
		picker.Resolved = resolve;
		System.Action<SuperuserUserSuggestion> pick = user => resolve.Invoke( user.SteamId );
		picker.Picked = pick;
		return picker;
	}

	void Find( SuperuserUserPicker picker, string text )
	{
		var found = new List<SuperuserUserSuggestion>();
		var lower = text.ToLowerInvariant();
		foreach ( var player in _context.Data.Players() )
		{
			if ( !player.Online || (!player.Name.ToLowerInvariant().Contains( lower ) && !player.SteamId.Contains( lower )) ) continue;
			var user = new SuperuserUserSuggestion();
			user.SteamId = player.SteamId;
			user.Name = player.Name;
			user.Role = player.RankTitle;
			found.Add( user );
			if ( found.Count == 8 ) break;
		}
		picker.Show( text, found, "" );
	}

	void Keys()
	{
		if ( !_key.HasFieldFocus || _key.Text != _asked ) { _asked = null; return; }
		var page = _context.Data.Page( SuperuserRanksRules.Query( "permissions", "", _asked, 0 ) );
		if ( page.State == "pending" ) return;
		var found = new List<SuperuserSuggestion>();
		foreach ( var row in page.Items )
		{
			if ( row is not SuperuserMenuPermission permission ) continue;
			var item = new SuperuserSuggestion();
			item.Key = permission.Key;
			item.Name = permission.Key;
			item.Sub = permission.Description;
			item.Icon = "lock";
			found.Add( item );
			if ( found.Count == 8 ) break;
		}
		_key.Show( _asked, found );
		_asked = null;
	}

	void Answer( string tone, string text )
	{
		_badge.SetClass( "hidden", tone == "" );
		if ( tone != "" ) _badge.Set( SuperuserLocale.Text( tone == "ok" ? "Allowed" : "Denied" ), tone );
		_reason.Loading( text is null );
		_reason.Text = text ?? "";
	}

	void CheckNow()
	{
		_due = -1f;
		_permission = _key.Text;
		_version = -1;
	}

	void Inspect()
	{
		if ( !SuperuserSteamId.IsValid( _subject ) ) { Answer( "", SuperuserLocale.Text( "Pick a player first." ) ); return; }
		var key = _permission.Trim().ToLowerInvariant();
		if ( _targetText != "" && !SuperuserSteamId.IsValid( _against ) ) { Answer( "", SuperuserLocale.Text( "Choose a target or clear the target field." ) ); return; }
		if ( key == "" && _against == "" ) { Answer( "", SuperuserLocale.Text( "Choose a permission or a target." ) ); return; }
		if ( key != "" && !SuperuserKey.IsValid( key ) ) { Answer( "", SuperuserLocale.Text( "Choose a valid permission." ) ); return; }
		var ids = _against == "" ? _subject : _subject + ":" + _against;
		var page = _context.Data.Page( SuperuserRanksRules.Query( "rankaccess", ids, key, 0 ) );
		if ( page.State == "failed" ) { Answer( "", page.Problem ); return; }
		if ( page.State != "ok" || !page.Sent || page.Items.Count == 0 ) { Answer( "", null ); return; }
		var result = (JsonObject)page.Items[0];
		Answer( result["allowed"].GetValue<bool>() ? "ok" : "error", result["reason"].GetValue<string>() );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _context is null ) return;
		if ( !_context.Data.Has( SuperuserPermissions.PermissionsExplain ) ) { _modal.Close(); return; }
		if ( _playerText != _player.Text || _targetText != _target.Text || _permission != _key.Text )
		{
			if ( _playerText != _player.Text ) { _playerText = _player.Text; _subject = ""; }
			if ( _targetText != _target.Text ) { _targetText = _target.Text; _against = ""; }
			_permission = _key.Text;
			_due = RealTime.Now + 0.2f;
			Answer( "", null );
		}
		if ( _due >= 0f && RealTime.Now >= _due ) CheckNow();
		if ( _version == _context.Data.Version() ) return;
		_version = _context.Data.Version();
		if ( _asked is not null ) Keys();
		if ( _due < 0f ) Inspect();
	}
}
