/// <summary>Assign a role, reassign a member or change an expiry. The host supplies both the current target and Undo.</summary>
public sealed class SuperuserRanksGrant : Sandbox.UI.Panel
{
	SuperuserRanksContext _context;
	SuperuserModal _modal;
	SuperuserUserPicker _picker;
	Sandbox.UI.Panel _who;
	Sandbox.UI.Label _name;
	SuperuserStatusMark _whoRank;
	SuperuserDropdown _rankChoice;
	Sandbox.UI.Panel _duration;
	SuperuserSegmented _lengths;
	SuperuserTextField _custom;
	Sandbox.UI.Label _problem;
	SuperuserButton _save;
	SuperuserMenuRankMember _original;
	SuperuserRanksTarget _target;
	string _rank = "";
	string _asked = "";
	string _typed = "";
	int _foundStamp = -1;
	int _access;
	int _seen = -1;
	long _originalSeconds;

	/// <summary>The host also checks the target's other groups, temporary restore groups and saved ownership.</summary>
	public static bool MayChange( SuperuserRanksContext context, SuperuserMenuRankMember member )
	{
		var data = context.Data;
		if ( member is null || context.Ranks.Count == 0 || !data.Has( SuperuserPermissions.RanksManage ) || data.SteamId() == "" || data.SteamId() == member.SteamId ) return false;
		if ( member.ExpiresTicks > 0 && member.ExpiresTicks <= System.DateTime.UtcNow.Ticks ) return false;
		if ( member.Rank == SuperuserRanksRules.Owner ) return data.IsOwner() && member.ReleaseOwner;
		if ( !member.AllowRank || (!data.IsOwner() && member.Immunity >= data.Immunity()) ) return false;
		return member.Rank == SuperuserRanksRules.Player || SuperuserRanksRules.AssignRefusal( data, context.Find( member.Rank ) ) == "";
	}

	/// <summary>An empty rank offers the eligible choices; a null member opens the online / Steam ID picker.</summary>
	public static void Open( Sandbox.UI.Panel anyPanel, SuperuserRanksContext context, string rankId, SuperuserMenuRankMember member )
	{
		if ( !context.Data.Has( SuperuserPermissions.RanksManage ) || (member is not null && !MayChange( context, member )) ) return;
		if ( rankId != "" && SuperuserRanksRules.AssignRefusal( context.Data, context.Find( rankId ) ) != "" ) return;
		if ( rankId == SuperuserRanksRules.Player || (rankId == SuperuserRanksRules.Owner && member is not null) ) return;
		var title = member is null ? "Assign Player" : rankId == "" ? "Change rank" : "Change length";
		var modal = SuperuserModal.Open( anyPanel, "sm", SuperuserLocale.Text( title ), rankId == "" ? "" : context.Title( rankId ) );
		var grant = modal.Body.AddChild( new SuperuserRanksGrant() );
		grant.Fill( modal, context, rankId, member );
	}

	public SuperuserRanksGrant()
	{
		AddClass( "ranks-grant ranks-assignment" );
		StyleSheet.Load( "/Code/UI/Ranks/SuperuserRanks.scss" );
	}

	void Fill( SuperuserModal modal, SuperuserRanksContext context, string rankId, SuperuserMenuRankMember member )
	{
		_modal = modal;
		_context = context;
		_access = context.Data.LogAccessVersion;
		_rank = rankId;
		if ( member is null ) AddPicker();
		_who = AddChild<Sandbox.UI.Panel>( "ranks-who hidden" );
		if ( rankId == "" ) AddRankChoice();
		AddLength();
		_problem = AddChild( new Sandbox.UI.Label( "", "ranks-problem hidden" ) );
		System.Action closed = () =>
		{
			if ( _picker is not null ) _picker.Close();
			if ( _rankChoice is not null ) _rankChoice.Close();
		};
		modal.Layer.Closed = closed;
		System.Action cancel = () => { modal.Close(); };
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		System.Action send = () => { Send(); };
		_save = modal.AddAction( SuperuserLocale.Text( member is null ? "Assign" : "Save" ), "primary", send );
		_save.SetEnabled( false, "" );
		if ( member is not null ) Chosen( member.SteamId, SuperuserRanksRules.Name( member ), member );
		Refresh();
	}

	void AddPicker()
	{
		_picker = AddChild( new SuperuserUserPicker( SuperuserLocale.Text( "Online player or Steam ID" ) ) );
		System.Action<string> asked = text => { _asked = text; _foundStamp = -1; _seen = -1; };
		_picker.Asked = asked;
		System.Action<SuperuserUserSuggestion> picked = user => { Chosen( user.SteamId, user.Name, null ); };
		_picker.Picked = picked;
		System.Action<string> resolved = id => { Chosen( id, id, null ); };
		_picker.Resolved = resolved;
		_picker.FocusField();
	}

	// Keep previously known members searchable, without listing online matches a second time.
	void Find()
	{
		var page = _context.Data.Page( SuperuserRanksRules.Query( "members", "", _asked, 0 ) );
		if ( page.State == "pending" || page.Stamp == _foundStamp ) return;
		_foundStamp = page.Stamp;
		var users = SuperuserRanksPlayers.Online( _context.Data, _asked );
		for ( int i = 0; page.State == "ok" && i < page.Items.Count && users.Count < 8; i++ )
		{
			var member = page.Items[i] as SuperuserMenuRankMember;
			if ( member is null ) continue;
			var listed = false;
			foreach ( var user in users ) if ( user.SteamId == member.SteamId ) listed = true;
			if ( listed ) continue;
			var suggestion = new SuperuserUserSuggestion();
			suggestion.SteamId = member.SteamId;
			suggestion.Name = SuperuserRanksRules.Name( member );
			suggestion.Role = _context.Title( member.Rank );
			users.Add( suggestion );
		}
		_picker.Show( _asked, users, page.State == "failed" ? page.Problem : "" );
	}

	void Chosen( string steamId, string name, SuperuserMenuRankMember member )
	{
		if ( !SuperuserSteamId.IsValid( steamId ) || _modal.Layer.IsClosing ) return;
		_asked = "";
		_seen = -1;
		_target = new SuperuserRanksTarget( steamId );
		_original = member;
		_who.RemoveClass( "hidden" );
		_who.DeleteChildren( true );
		_who.AddChild( new SuperuserAvatar() ).Show( steamId );
		_name = SuperuserText.Clip( _who.AddChild( new Sandbox.UI.Label( name, "player-name" ) ) );
		_whoRank = SuperuserStatusMark.Waiting( _who, "ranks-who-rank" );
		_whoRank.Clip();
		if ( _picker is not null ) _picker.Text = "";
		if ( _rankChoice is not null ) _rankChoice.Set( member is null ? SuperuserRanksRules.Player : member.Rank, false );
		if ( member is not null && member.ExpiresTicks > 0 )
		{
			_custom.Text = SuperuserRanksRules.Remaining( member.ExpiresTicks );
			_originalSeconds = SuperuserDuration.Parse( _custom.Text ).Seconds;
		}
	}

	void AddRankChoice()
	{
		AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Rank" ), "ranks-field-title" ) );
		_rankChoice = AddChild( new SuperuserDropdown() );
		_rankChoice.SearchById = true;
		foreach ( var rank in _context.Ranks )
		{
			if ( rank.Id == SuperuserRanksRules.Player || SuperuserRanksRules.AssignRefusal( _context.Data, rank ) != "" ) continue;
			var title = SuperuserRanksRules.Title( rank );
			_rankChoice.AddWithHint( rank.Id, title, title.ToLowerInvariant() == rank.Id ? "" : rank.Id );
		}
		_rankChoice.Add( SuperuserRanksRules.Player, SuperuserLocale.Text( "No rank" ) );
		_rankChoice.Set( SuperuserRanksRules.Player, false );
		System.Action<string> changed = value => { UpdateForm(); };
		_rankChoice.Changed = changed;
	}

	void AddLength()
	{
		_duration = AddChild<Sandbox.UI.Panel>( "ranks-duration" );
		_duration.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Length" ), "ranks-field-title" ) );
		_lengths = _duration.AddChild( new SuperuserSegmented() );
		SuperuserRanksUi.AddLengths( _lengths );
		_custom = _duration.AddChild( new SuperuserTextField() );
		_custom.AddClass( "superuser-field ranks-custom-length" );
		_custom.Placeholder = SuperuserLocale.Text( "Or type a length: 12h, 3d, 2w" );
		_custom.MaxLength = 16;
		System.Action<string> selected = value => { _custom.Text = ""; _typed = ""; UpdateForm(); };
		_lengths.Changed = selected;
	}

	public override void Tick()
	{
		base.Tick();
		if ( _context is null || _modal.Layer.IsClosing ) return;
		if ( _picker is not null && _picker.Text != "" && _target is not null )
		{
			_target = null;
			_original = null;
			_who.AddClass( "hidden" );
			_seen = -1;
		}
		Refresh();
	}

	void Refresh()
	{
		var data = _context.Data;
		if ( _seen == data.Version() && _typed == _custom.Text && _access == data.LogAccessVersion ) return;
		if ( _access != data.LogAccessVersion || !data.Has( SuperuserPermissions.RanksManage ) || (_rank != "" && SuperuserRanksRules.AssignRefusal( data, _context.Find( _rank ) ) != "") )
		{
			_modal.Close();
			return;
		}
		if ( _seen != data.Version() )
		{
			_seen = data.Version();
			if ( _asked != "" && _picker.IsOpen ) Find();
			if ( _target is not null )
			{
				var stamp = _target.Stamp;
				var member = _target.Read( data );
				_whoRank.Loading( member is null && _target.Problem == "" );
				if ( member is not null && stamp != _target.Stamp )
				{
					if ( _original is null ) _original = member;
					_name.Text = SuperuserRanksRules.Name( member );
					_whoRank.Text = member.Rank == SuperuserRanksRules.Player ? SuperuserLocale.Text( "No rank" ) : _context.Title( member.Rank ) + " / " + SuperuserRanksRules.Until( member.ExpiresTicks );
				}
			}
		}
		if ( _typed != _custom.Text )
		{
			_typed = _custom.Text;
			_lengths.Set( (_typed ?? "").Trim() == "" ? "" : "custom", false );
		}
		UpdateForm();
	}

	string Rank() => _rankChoice is null ? _rank : _rankChoice.Value;

	bool Timed( string rank ) => rank != SuperuserRanksRules.Player && rank != SuperuserRanksRules.Owner
		&& (_original is null || _original.Rank != SuperuserRanksRules.Owner);

	SuperuserDuration Duration( string rank )
	{
		if ( !Timed( rank ) ) return SuperuserDuration.Permanent();
		var text = (_custom.Text ?? "").Trim();
		if ( text == "" ) text = _lengths.Value;
		return text == "" ? SuperuserDuration.Permanent() : SuperuserDuration.Parse( text );
	}

	void UpdateForm()
	{
		var rank = Rank();
		_duration.SetClass( "hidden", !Timed( rank ) );
		var member = _target is null ? null : _target.Current( _context.Data );
		var problem = member is null ? (_target is null ? "" : _target.Problem) : Refusal( member, rank );
		var ready = member is not null && problem == "";
		if ( ready && rank == member.Rank && _picker is null )
		{
			var length = Duration( rank );
			ready = length is null || length.Seconds != _originalSeconds;
		}
		_save.SetEnabled( ready, "" );
		Problem( problem );
		if ( problem == "" && rank == SuperuserRanksRules.Owner )
		{
			_problem.Text = SuperuserLocale.Text( "Owners have all permissions. This grant is permanent." );
			_problem.AddClass( "notice" );
			_problem.RemoveClass( "hidden" );
		}
	}

	string Refusal( SuperuserMenuRankMember member, string rank )
	{
		if ( _original is null || member.Rank != _original.Rank || member.ExpiresTicks != _original.ExpiresTicks ) return SuperuserLocale.Text( "Their rank changed. Open the player again." );
		if ( member.SteamId == _context.Data.SteamId() ) return SuperuserLocale.Text( "You cannot change your own rank." );
		if ( !MayChange( _context, member ) ) return SuperuserLocale.Text( member.Rank == SuperuserRanksRules.Owner ? "Only the confirmed claimant can remove another saved owner." : "You cannot change this player's rank." );
		if ( member.Rank == SuperuserRanksRules.Owner && rank == member.Rank ) return SuperuserLocale.Text( "This player is already an owner." );
		if ( rank == SuperuserRanksRules.Player ) return "";
		return SuperuserRanksRules.AssignRefusal( _context.Data, _context.Find( rank ) );
	}

	void Problem( string message )
	{
		_problem.RemoveClass( "notice" );
		_problem.Text = message;
		_problem.SetClass( "hidden", message == "" );
	}

	void Send()
	{
		if ( _modal.Layer.IsClosing || _target is null || (_picker is not null && _picker.Text != "") ) return;
		Refresh();
		if ( _modal.Layer.IsClosing ) return;
		var member = _target.Current( _context.Data );
		var rank = Rank();
		if ( member is null || Refusal( member, rank ) != "" ) { UpdateForm(); return; }
		var length = Duration( rank );
		if ( length is null ) { Problem( SuperuserLocale.Text( "Enter a valid duration like 45m, 2h, 3d, 2w or perm." ) ); return; }
		if ( rank == member.Rank && _picker is null && length.Seconds == _originalSeconds ) return;
		var line = "rank " + member.SteamId + " " + rank + (length.IsPermanent ? "" : " " + length.Text());
		if ( SuperuserMenuSections.Change( this, line, "", "" ) != 0 ) _modal.Close();
	}
}

/// <summary>One user's host answer. A failed refresh can retain old items; never treat those as a grant.</summary>
public sealed class SuperuserRanksTarget
{
	SuperuserMenuQuery _query;
	SuperuserMenuPage _page;
	int _stamp = -1;
	int _waiting = -1;

	public int Stamp => _stamp;
	public string Problem
	{
		get
		{
			if ( _page is null || _page.State == "pending" ) return "";
			if ( _page.State == "failed" ) return _page.Problem;
			return _page.Items.Count == 0 ? SuperuserLocale.Text( "The server knows nothing about this player." ) : "";
		}
	}

	public SuperuserRanksTarget( string steamId )
	{
		_query = SuperuserRanksRules.Query( "user", steamId, "", 0 );
	}

	public SuperuserMenuRankMember Read( SuperuserMenuData data )
	{
		_page = data.Page( _query );
		_stamp = _page.Stamp;
		if ( !_page.Sent ) _waiting = _stamp;
		return Current( data );
	}

	public SuperuserMenuRankMember Current( SuperuserMenuData data )
	{
		if ( _page is null || _page.State != "ok" || _page.Stale || !_page.Sent || _stamp == _waiting || _stamp != _page.Stamp ) return null;
		if ( data.Pages().IndexOf( _page ) < 0 || _page.Items.Count == 0 ) return null;
		var member = _page.Items[0] as SuperuserMenuRankMember;
		return member is not null && member.SteamId == _query.Key ? member : null;
	}
}
