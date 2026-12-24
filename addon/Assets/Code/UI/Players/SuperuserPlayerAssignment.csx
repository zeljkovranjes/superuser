/// <summary>
/// A fixed player, chosen by the profile rather than a name search. Load choices only while the dialog is open;
/// the ordinary /rank and /prefix commands check the caller, target and choice again and report the outcome.
/// </summary>
public sealed class SuperuserPlayerAssignment : Sandbox.UI.Panel
{
	SuperuserModal _modal;
	SuperuserMenuData _data;
	SuperuserMenuProfile _player;
	SuperuserMenuQuery _profile;
	SuperuserMenuQuery _choices;
	bool _rank;
	int _access;
	int _immunity;
	int _version = -1;
	int _prefixStamp = -1;
	bool _loaded;
	string _own = "";
	string _typed = "";
	long _originalSeconds;
	SuperuserButton _clear;
	SuperuserStatusMark _note;
	SuperuserDropdown _choice;
	SuperuserTextField _length;
	Sandbox.UI.Label _problem;
	SuperuserButton _save;

	public static bool Allowed( SuperuserMenuData data, SuperuserMenuProfile player, bool rank )
	{
		if ( data is null || player is null || player.SteamId == data.SteamId() ) return false;
		if ( rank ) return player.AllowRank && data.Has( SuperuserPermissions.RanksManage )
			&& (player.Rank != SuperuserRanksRules.Owner || (player.ReleaseOwner && data.IsOwner()));
		if ( !player.AllowPrefix || !data.Has( "prefixes.assign" ) ) return false;
		foreach ( var module in data.Modules() )
			if ( module.Id == "prefixes" ) return module.Running;
		return false;
	}

	public static void Open( Sandbox.UI.Panel from, SuperuserMenuData data, SuperuserMenuProfile player, bool rank )
	{
		if ( !Allowed( data, player, rank ) ) return;
		var who = player.Name == "" ? player.SteamId : player.Name + " / " + player.SteamId;
		var modal = SuperuserModal.Open( from, rank ? "md" : "sm", SuperuserLocale.Text( rank ? "Change rank" : "Change prefix" ), who );
		modal.StyleSheet.Load( "/Code/UI/Players/SuperuserPlayers.scss" );
		var form = modal.Body.AddChild( new SuperuserPlayerAssignment() );
		form.Build( modal, data, player, rank );
	}

	void Build( SuperuserModal modal, SuperuserMenuData data, SuperuserMenuProfile player, bool rank )
	{
		_modal = modal;
		_data = data;
		_player = player;
		_profile = SuperuserRanksRules.Query( "profile", player.SteamId, "", 0 );
		_choices = SuperuserRanksRules.Query( rank ? "ranks" : "prefixes.player", rank ? "" : player.SteamId, "", 0 );
		_rank = rank;
		_access = data.LogAccessVersion;
		_immunity = data.Immunity();
		AddClass( "player-modal-form" );
		var current = AddChild<Sandbox.UI.Panel>( "player-note-row" );
		_note = SuperuserStatusMark.Waiting( current, "player-modal-note" );
		_note.Clip();
		_choice = AddChild( new SuperuserDropdown() );
		_choice.SearchById = rank;
		_choice.AddClass( "hidden" );
		System.Action<string> changed = value => Picked( value );
		_choice.Changed = changed;
		if ( rank )
		{
			_length = AddChild( new SuperuserTextField() );
			_length.AddClass( "superuser-field hidden" );
			_length.Placeholder = SuperuserLocale.Text( "Length: 12h, 3d, 2w or leave blank for permanent" );
			_length.MaxLength = 16;
		}
		else
		{
			System.Action clear = () => _choice.Set( "", true );
			_clear = current.AddChild( new SuperuserButton( SuperuserLocale.Text( "Clear" ), "ghost", clear ) );
			_clear.Tooltip = SuperuserLocale.Text( "Clear the personal prefix and use the rank's prefix." );
			_clear.AddClass( "hidden" );
		}
		_problem = AddChild( new Sandbox.UI.Label( "" ) );
		_problem.AddClass( "player-modal-error hidden" );
		System.Action cancel = () => modal.Close();
		System.Action send = () => Send();
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		_save = modal.AddAction( SuperuserLocale.Text( "Save" ), "primary", send );
		_save.SetEnabled( false, _note.Text );
		SUNetGate.Over( _save, data, rank ? "rank" : "prefix" );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _data is null || _modal.Layer.IsClosing ) return;
		Refresh();
		if ( _rank && _loaded && _typed != _length.Text ) Picked( _choice.Value );
	}

	// The profile page replaces its row in place. Never retain a grant or change a different rank underneath a draft.
	void Refresh()
	{
		if ( _version == _data.Version() ) return;
		_version = _data.Version();
		var page = _access == _data.LogAccessVersion && _immunity == _data.Immunity() ? _data.Page( _profile ) : null;
		var current = page is not null && page.State == "ok" && page.Items.Count > 0 ? page.Items[0] as SuperuserMenuProfile : null;
		if ( !Allowed( _data, current, _rank ) || current.Rank != _player.Rank || current.RankEndsTicks != _player.RankEndsTicks )
		{
			_loaded = false;
			_choice.Close();
			_modal.Close();
			return;
		}
		if ( !_rank && _loaded && _own == "" && current.Prefix != _player.Prefix ) CurrentPrefix( current.Prefix );
		_player = current;
		if ( !_rank ) LoadPrefixes();
		else if ( !_loaded ) LoadRanks();
	}

	bool Ready( SuperuserMenuPage page )
	{
		var ready = page.State == "ok" && page.Sent;
		_note.Loading( !ready && page.State != "failed" );
		if ( page.State == "failed" ) _note.Text = page.Problem;
		return ready;
	}

	// The owner plus up to 64 groups can span four pages. Don't offer a partial set while the rest load.
	void LoadRanks()
	{
		while ( _choices.Page * SuperuserMenuPage.PageSize <= SuperuserRanks.MaximumGroups )
		{
			var page = _data.Page( _choices );
			if ( !Ready( page ) ) return;
			foreach ( var item in page.Items )
			{
				var rank = item as SuperuserMenuRank;
				if ( rank is null || rank.Id == SuperuserRanksRules.Player ) continue;
				if ( !_data.IsOwner() && rank.EffectiveImmunity >= _data.Immunity() ) continue;
				var why = SuperuserRanksRules.AssignRefusal( _data, rank );
				if ( why != "" )
				{
					if ( rank.Id == _player.Rank ) { _note.Text = why; _loaded = true; return; }
					continue;
				}
				var title = SuperuserRanksRules.Title( rank );
				_choice.AddWithHint( rank.Id, title, title.ToLowerInvariant() == rank.Id ? "" : rank.Id );
			}
			_choices.Page++;
			if ( _choices.Page >= page.Pages ) break;
		}
		_choice.Add( SuperuserRanksRules.Player, SuperuserLocale.Text( "No rank" ) );
		_note.Text = SuperuserLocale.Text( "Current rank" ) + ": " + SuperuserPlayersText.Rank( "", _player.RankTitle, _player.RankEndsTicks, System.DateTime.UtcNow.Ticks );
		_length.Text = SuperuserRanksRules.Remaining( _player.RankEndsTicks );
		if ( _length.Text != "" ) _originalSeconds = SuperuserDuration.Parse( _length.Text ).Seconds;
		ShowChoice( _player.Rank );
	}

	void LoadPrefixes()
	{
		var page = _data.Page( _choices );
		if ( page.Stamp == _prefixStamp ) return;
		_prefixStamp = page.Stamp;
		_loaded = false;
		_choice.ClearChoices();
		_choice.AddClass( "hidden" );
		_clear.AddClass( "hidden" );
		_problem.AddClass( "hidden" );
		_save.SetEnabled( false, "" );
		if ( !Ready( page ) ) return;
		var item = page.Items.Count > 0 ? page.Items[0] as JsonObject : null;
		var problem = SuperuserMenuHostRows.Text( item, "problem" );
		if ( problem != "" ) { _note.Text = problem; return; }
		if ( item is null || item["choices"] is not JsonArray choices ) { _note.Text = SuperuserLocale.Text( "Prefixes are unavailable." ); return; }
		_own = SuperuserMenuHostRows.Text( item, "own" );
		CurrentPrefix( _own == "" ? _player.Prefix : SuperuserMenuHostRows.Text( item, "shown" ) );
		_choice.Add( "", SuperuserLocale.Text( "Use rank's prefix" ) );
		for ( int i = 0; i < choices.Count && i < SuperuserPrefixCatalog.MaximumPrefixes; i++ )
		{
			var choice = choices[i] as JsonObject;
			var id = SuperuserMenuHostRows.Text( choice, "id" );
			_choice.AddWithHint( id, SuperuserMenuHostRows.Text( choice, "label" ), id );
		}
		if ( choices.Count == 0 && _own == "" ) Problem( SuperuserLocale.Text( "No prefixes are available to assign." ) );
		ShowChoice( _own );
	}

	void CurrentPrefix( string shown )
	{
		_note.Text = SuperuserLocale.Text( "Current prefix" ) + ": " + (shown == "" ? SuperuserLocale.Text( "No prefix" ) : shown);
	}

	void ShowChoice( string current )
	{
		_loaded = true;
		_choice.RemoveClass( "hidden" );
		_choice.Set( current, true );
	}

	void Problem( string message )
	{
		_problem.Text = message;
		_problem.SetClass( "hidden", message == "" );
	}

	void Picked( string value )
	{
		if ( !_rank )
		{
			_clear.SetClass( "hidden", _own == "" || value == "" );
			_save.Text = SuperuserLocale.Text( _own != "" && value == "" ? "Clear personal prefix" : "Save" );
			_save.SetEnabled( value != _own, SuperuserLocale.Text( "Choose a different prefix." ) );
			return;
		}
		_typed = _length.Text;
		_length.SetClass( "hidden", _player.ReleaseOwner || value == SuperuserRanksRules.Player || value == SuperuserRanksRules.Owner );
		Problem( value == SuperuserRanksRules.Owner ? SuperuserLocale.Text( "Owners have all permissions. This grant is permanent." ) : "" );
		// A repeated assignment replaces any other groups and restarts a temporary rank's clock.
		_save.SetEnabled( RankChanged( value, Duration() ), SuperuserLocale.Text( "Choose a different rank or change its length." ) );
	}

	bool RankChanged( string value, SuperuserDuration duration ) =>
		value != _player.Rank || (!_length.HasClass( "hidden" ) && (duration is null || duration.Seconds != _originalSeconds));

	SuperuserDuration Duration()
	{
		var text = (_length.Text ?? "").Trim();
		return _length.HasClass( "hidden" ) || text == "" ? SuperuserDuration.Permanent() : SuperuserDuration.Parse( text );
	}

	void Send()
	{
		if ( !_loaded || _modal.Layer.IsClosing ) return;
		Refresh();
		if ( !_loaded || !Allowed( _data, _player, _rank ) ) return;
		var id = _player.SteamId;
		var value = _choice.Value;
		string line;
		if ( !_rank )
		{
			if ( value == _own ) return;
			line = value == "" ? "prefix clear " + id : "prefix set " + id + " " + value;
		}
		else
		{
			var duration = Duration();
			if ( duration is null ) { Problem( SuperuserLocale.Text( "Enter a valid duration like 45m, 2h, 3d, 2w or perm." ) ); return; }
			if ( !RankChanged( value, duration ) ) return;
			line = "rank " + id + " " + value;
			if ( !duration.IsPermanent ) line += " " + duration.Text();
		}
		if ( SuperuserMenuSections.Change( this, line, "", "" ) == 0 ) return;
		_loaded = false;
		_modal.Close();
	}
}
