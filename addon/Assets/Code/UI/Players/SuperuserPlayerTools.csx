/// <summary>One set of actions per visible table slot. Recheck the current row, not a captured player, on each click.</summary>
public sealed class SuperuserPlayerTools
{
	SuperuserTableRowView _view;
	SuperuserPlayersSection _section;
	SuperuserMenuPlayer _player;
	Sandbox.UI.Panel _strip;
	Dictionary<string, SuperuserIconButton> _buttons = new Dictionary<string, SuperuserIconButton>();

	public SuperuserPlayerTools( SuperuserTableRowView view, SuperuserPlayersSection section )
	{
		_view = view;
		_section = section;
		_strip = view.AddChild<Sandbox.UI.Panel>( "player-tools" );
	}

	public void Bind( SuperuserMenuPlayer player, bool logs )
	{
		_player = player;
		var allowed = player.Actions;
		Show( "spectate", player.Online && allowed.Contains( "spectate" ) );
		Show( "goto", player.Online && allowed.Contains( "goto" ) );
		Show( "warn", allowed.Contains( "warn" ) );
		Show( "kick", player.Online && allowed.Contains( "kick" ) );
		Show( "logs", logs );
	}

	void Show( string action, bool allowed )
	{
		if ( !_buttons.ContainsKey( action ) )
		{
			if ( !allowed ) return;
			System.Action click = () => { Run( action ); };
			var logs = action == "logs";
			var icon = logs ? "inbox" : SuperuserPlayersText.ActionIcon( action );
			var name = logs ? SuperuserLocale.Text( "Filter logs by this player" ) : SuperuserPlayersText.ActionName( action );
			var button = _strip.AddChild( new SuperuserIconButton( icon, name, "", click ) );
			button.AddClass( "player-action-icon" );
			if ( action == "warn" || action == "kick" ) button.AddClass( action == "warn" ? "warn" : "destructive" );
			_buttons[action] = button;
		}
		_buttons[action].SetClass( "hidden", !allowed );
		var why = SuperuserMenuSections.WhyNot( _view, action );
		_buttons[action].SetEnabled( why == "", SuperuserLocale.Text( why ) );
	}

	void Run( string action )
	{
		var id = _view.Key;
		if ( id == "" || id != _player.SteamId ) return;
		if ( action == "logs" )
		{
			if ( SuperuserMenuSections.Data( _view ).Has( SuperuserPermissions.AuditRead ) && SuperuserMenuSections.Root( _view ).Allowed( "logs" ) )
				SuperuserMenuSections.Go( _view, "logs", "player/" + id + "/" );
			return;
		}
		_section.RunAction( id, action );
	}

	public static void Rank( SuperuserTableRowView view )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "roster-rank" );
		var badge = StatusBadge.Add( cell, "", "" );
		badge.TooltipClass = "superuser-tooltip";
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is null ) return;
			var text = row.CellAt( 1 );
			badge.Set( text, row.ToneAt( 1 ) );
			badge.Tooltip = row.TipAt( 1 ) == "" ? text : text + "\n" + row.TipAt( 1 );
		};
		view.AddCustomCell( cell, bind );
	}

	// Use the bound digits, not the row key: in the enforcement ledger the key is a punishment ID.
	public static SuperuserButton SteamButton()
	{
		SuperuserButton button = null;
		System.Action copy = () =>
		{
			if ( button.Text != "" ) SuperuserPlayerMenu.Copy( button, SuperuserLocale.Text( "Steam ID" ), button.Text );
		};
		button = new SuperuserButton( "", "ghost", copy );
		button.AddClass( "roster-id" );
		SuperuserIcons.Add( button, "copy" );
		return button;
	}

	public static void Copy( SuperuserTableRowView view )
	{
		var button = SteamButton();
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is not null && row.Key != button.Text ) button.Text = row.Key;
		};
		view.AddCustomCell( button, bind );
	}

	public static void States( SuperuserTableRowView view )
	{
		var cell = new SuperuserPlayerStates( true );
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is not null ) cell.Present( row.CellAt( 3 ), row.TipAt( 3 ) );
		};
		view.AddCustomCell( cell, bind );
	}
}

/// <summary>The same active states in a roster cell and in the pinned inspector identity.</summary>
public sealed class SuperuserPlayerStates : Sandbox.UI.Panel
{
	Sandbox.UI.Label _normal;
	SuperuserChip _banned;
	SuperuserChip _gagged;
	SuperuserChip _flagged;
	SuperuserChip _frozen;

	public SuperuserPlayerStates( bool placeholder )
	{
		AddClass( "roster-states" );
		TooltipClass = "superuser-tooltip";
		if ( placeholder ) _normal = AddChild( new Sandbox.UI.Label( "-", "normal-state" ) );
		_banned = StatusBadge.Add( this, SuperuserLocale.Text( "Banned" ), "error" );
		_gagged = StatusBadge.Add( this, SuperuserLocale.Text( "Gagged" ), "warn" );
		_flagged = StatusBadge.Add( this, SuperuserLocale.Text( "Flagged" ), "warn" );
		if ( !placeholder ) _frozen = StatusBadge.Add( this, SuperuserLocale.Text( "Frozen" ), "info" );
		Present( "", "" );
	}

	public void Present( string states, string tip )
	{
		if ( _normal is not null ) _normal.SetClass( "hidden", states != "" );
		else SetClass( "hidden", states == "" );
		_banned.SetClass( "hidden", !states.Contains( "ban" ) );
		_gagged.SetClass( "hidden", !states.Contains( "mic-off" ) );
		_flagged.SetClass( "hidden", !states.Contains( "flag" ) );
		if ( _frozen is not null ) _frozen.SetClass( "hidden", !states.Contains( "frozen" ) );
		Tooltip = tip;
	}
}
