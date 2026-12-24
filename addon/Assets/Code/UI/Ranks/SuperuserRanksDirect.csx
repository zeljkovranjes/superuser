/// <summary>
/// One player in the owner directory. Direct allows and denies win over ranks; clearing restores inheritance.
/// </summary>
public sealed class SuperuserRanksDirect : Sandbox.UI.Panel
{
	SuperuserRanksContext _context;
	SuperuserStatusMark _empty;
	Sandbox.UI.Panel _content;
	SuperuserAvatar _avatar;
	Sandbox.UI.Label _name;
	Sandbox.UI.Label _rank;
	SuperuserButton _change;
	SuperuserSuggestField _add;
	SuperuserButton _allow;
	SuperuserButton _deny;
	SuperuserButton _clear;
	SuperuserTable _table;
	SuperuserRanksTarget _target;
	int _access;
	List<SuperuserTableRow> _rows = new List<SuperuserTableRow>();
	SuperuserMenuRankMember _member;
	string _steamId = "";
	string _extra = "";
	string _asked;
	int _version = -1;
	int _stamp = -1;
	int _keysStamp = -1;

	/// <summary>The selected Steam ID, or "" while browsing the directory.</summary>
	public string SteamId => _steamId;

	public SuperuserRanksDirect( SuperuserRanksContext context )
	{
		_context = context;
		_access = context.Data.LogAccessVersion;
		AddClass( "ranks-direct" );
		_empty = SuperuserEmptyState.Add( this, SuperuserLocale.Text( "Select a player" ) );
		BuildContent();
	}

	bool Allowed() => _context.Data.IsOwner() && _context.Data.Has( SuperuserPermissions.RanksDefine )
		&& _access == _context.Data.LogAccessVersion;

	void BuildContent()
	{
		_content = AddChild<Sandbox.UI.Panel>( "ranks-direct-content hidden" );
		var head = _content.AddChild<Sandbox.UI.Panel>( "ranks-person" );
		_avatar = head.AddChild( new SuperuserAvatar() );
		_avatar.AddClass( "large" );
		var words = head.AddChild<Sandbox.UI.Panel>( "ranks-person-words" );
		_name = SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( "" ) ) );
		_name.AddClass( "ranks-direct-name" );
		_rank = SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( "" ) ) );
		_rank.AddClass( "ranks-who-rank" );
		System.Action change = () =>
		{
			if ( Allowed() && _target is not null && _target.Current( _context.Data ) is not null )
				SuperuserRanksGrant.Open( this, _context, "", _member );
		};
		_change = head.AddChild( new SuperuserButton( SuperuserLocale.Text( "Change rank" ), "secondary", change ) );
		SUNetGate.Over( _change, _context.Data, "rank" );
		var find = _content.AddChild<Sandbox.UI.Panel>( "ranks-toolbar" );
		_add = find.AddChild( new SuperuserSuggestField( SuperuserLocale.Text( "Find a permission to give or deny" ) ) );
		_add.AddClass( "ranks-add-key" );
		System.Action<string> asked = text => { _asked = text; _keysStamp = -1; _version = -1; };
		_add.Asked = asked;
		System.Action<SuperuserSuggestion> picked = item => { Extra( item.Key ); };
		_add.Picked = picked;
		_table = _content.AddChild( new SuperuserTable() );
		_table.AddClass( "dense" );
		_table.Empty = SuperuserLocale.Text( "No direct permissions. This player's rank decides." );
		_table.AddColumn( SuperuserLocale.Text( "Permission" ), 0f, true, false );
		var effect = _table.AddColumn( SuperuserLocale.Text( "Effect" ), 106f, true, false );
		_table.HeaderCell( effect ).AddClass( "outcome" );
		var bar = _content.AddChild<Sandbox.UI.Panel>( "ranks-toolbar ranks-actions" );
		_allow = Button( bar, SuperuserLocale.Text( "Allow" ), "secondary", "allow" );
		_deny = Button( bar, SuperuserLocale.Text( "Deny" ), "ghost destructive", "deny" );
		_clear = Button( bar, SuperuserLocale.Text( "Clear" ), "ghost", "unset" );
		SUNetGate.Over( bar, _context.Data, "user" );
		System.Action<string> selected = key => { Buttons(); };
		_table.SelectionChanged = selected;
	}

	SuperuserButton Button( Sandbox.UI.Panel bar, string label, string kind, string how )
	{
		System.Action act = () => { Set( _table.Selected, how ); };
		return bar.AddChild( new SuperuserButton( label, kind, act ) );
	}

	/// <summary>Shows player <paramref name="steamId"/> (asked from the host).</summary>
	public void Open( string steamId )
	{
		if ( !Allowed() || !SuperuserSteamId.IsValid( steamId ) || steamId == _steamId ) return;
		_steamId = steamId;
		_target = new SuperuserRanksTarget( steamId );
		_extra = "";
		_member = null;
		_version = -1;
		_stamp = -1;
		_avatar.Show( steamId );
		_table.Select( "" );
		_table.Pager.Turn( 0 );
		_table.ScrollBody.ScrollOffset = Vector2.Zero;
		Pulse();
	}

	/// <summary>Once a frame while shown: the player's page and the key suggestions follow the data.</summary>
	public void Pulse()
	{
		if ( _steamId == "" || _context.Data.Version() == _version ) return;
		if ( !Allowed() ) { Back(); return; }
		_version = _context.Data.Version();
		_member = _target.Read( _context.Data );
		_empty.SetClass( "hidden", _member is not null );
		_content.SetClass( "hidden", _member is null );
		if ( _member is null )
		{
			_add.Close();
			_empty.Text = _target.Problem != "" ? _target.Problem : SuperuserLocale.Text( "Loading..." );
			_empty.Loading( _target.Problem == "" );
			return;
		}
		if ( _asked is not null ) Keys();
		_change.SetClass( "hidden", !SuperuserRanksGrant.MayChange( _context, _member ) );
		if ( _stamp == _target.Stamp ) return;
		_stamp = _target.Stamp;
		_name.Text = SuperuserRanksRules.Name( _member );
		var rank = _member.Rank == SuperuserRanksRules.Player ? SuperuserLocale.Text( "No rank" ) : _context.Title( _member.Rank ) + " / " + SuperuserRanksRules.Until( _member.ExpiresTicks );
		_rank.Text = _member.Name == "" ? rank : _member.SteamId + " / " + rank;
		_rows.Clear();
		for ( int i = 0; i < _member.Allowed.Count && i < 1024; i++ ) _rows.Add( Row( _member.Allowed[i], "allow" ) );
		for ( int i = 0; i < _member.Denied.Count && i < 1024; i++ ) _rows.Add( Row( _member.Denied[i], "deny" ) );
		if ( _extra != "" && Effect( _extra ) == "" ) _rows.Insert( 0, Row( _extra, "" ) );
		_table.SetRows( _rows );
		if ( _table.Selected != "" && _table.Selected != _extra && Effect( _table.Selected ) == "" ) _table.Select( "" );
		Buttons();
	}

	static SuperuserTableRow Row( string key, string effect )
	{
		var row = new SuperuserTableRow();
		row.Key = key;
		row.Cells.Add( key );
		row.Cells.Add( SuperuserLocale.Text( effect == "allow" ? "Allowed" : effect == "deny" ? "Denied" : "Not set" ) );
		row.Tones.Add( "" );
		row.Tones.Add( effect == "allow" ? "ok" : effect == "deny" ? "error" : "muted" );
		return row;
	}

	string Effect( string key )
	{
		if ( _member is null ) return "-";
		return _member.Allowed.Contains( key ) ? "allow" : _member.Denied.Contains( key ) ? "deny" : "";
	}

	// Keys holding the typed text, with what they allow: the host's first page for the search
	void Keys()
	{
		var keys = _context.Data.Page( SuperuserRanksRules.Query( "permissions", "", _asked, 0 ) );
		if ( keys.State == "pending" || keys.Stamp == _keysStamp ) return;
		_keysStamp = keys.Stamp;
		_add.Empty = keys.State == "failed" ? keys.Problem : SuperuserLocale.Text( "Nothing matches" );
		var found = new List<SuperuserSuggestion>();
		for ( int i = 0; keys.State == "ok" && i < keys.Items.Count && found.Count < 8; i++ )
		{
			var permission = keys.Items[i] as SuperuserMenuPermission;
			if ( permission is null ) continue;
			var item = new SuperuserSuggestion();
			item.Key = permission.Key;
			item.Name = permission.Key;
			item.Sub = permission.Description;
			item.Icon = "lock";
			found.Add( item );
		}
		_add.Show( _asked, found );
	}

	// A key picked from the field: listed (Not set) and selected, ready for Allow or Deny
	void Extra( string key )
	{
		if ( !Allowed() || _target is null || _target.Current( _context.Data ) is null ) return;
		_asked = null;
		_extra = key;
		_stamp = -1;
		_version = -1;
		Pulse();
		var order = _table.SortColumn < 0 ? null : SuperuserTableView.Arrange( _rows, "", _table.SortColumn, _table.SortDescending );
		for ( int i = 0; i < _rows.Count && i < SuperuserUiLimits.MostTableRows; i++ )
		{
			if ( _rows[order is null ? i : order[i]].Key != key ) continue;
			_table.Pager.Turn( i / SuperuserTable.PageSize );
			_table.Select( key );
			_table.ScrollBody.ScrollIntoView( _table.ViewAt( i % SuperuserTable.PageSize ).Box.Rect );
			break;
		}
	}

	void Buttons()
	{
		var key = _table.Selected;
		var effect = key == "" ? "-" : Effect( key );
		var pick = SuperuserLocale.Text( "Pick a permission first." );
		_allow.SetEnabled( effect != "-" && effect != "allow", effect == "-" ? pick : SuperuserLocale.Text( "Already allowed to this player." ) );
		_deny.SetEnabled( effect != "-" && effect != "deny", effect == "-" ? pick : SuperuserLocale.Text( "Already denied to this player." ) );
		_clear.SetEnabled( effect == "allow" || effect == "deny", effect == "-" ? pick : SuperuserLocale.Text( "Nothing is set for this player." ) );
	}

	void Set( string key, string how )
	{
		if ( !Allowed() || _target is null || _target.Current( _context.Data ) is null || !SuperuserKey.IsValid( key ) ) return;
		var before = Effect( key );
		if ( before == "-" ) return;
		var undo = before == "" ? "unset" : before;
		if ( undo == how ) return;
		SuperuserMenuSections.Change( this, "user " + how + " " + _steamId + " " + key, "", "user " + undo + " " + _steamId + " " + key );
	}

	/// <summary>Escape: clears the picked player.</summary>
	public bool Back()
	{
		if ( _steamId == "" ) return false;
		_steamId = "";
		_asked = null;
		_target = null;
		_member = null;
		_add.Close();
		_add.Text = "";
		_content.AddClass( "hidden" );
		_empty.RemoveClass( "hidden" );
		return true;
	}
}
