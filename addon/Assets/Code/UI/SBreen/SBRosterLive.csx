/// <summary>Lease the game's board only after the first roster succeeds. Its original inline styles are
/// returned even when a host, adapter or HUD disappears without a Score release.</summary>
public sealed class SBRosterLive : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _native;
	DisplayMode? _display;
	SBRosterGame _game;
	SBScoreboard _board;
	SuperuserHost _host;
	Dictionary<Guid, SBScoreboardRow> _players = new Dictionary<Guid, SBScoreboardRow>();
	string _hidden;
	string _seers;
	string _snapshot;
	HashSet<Guid> _mapped;
	bool _canSee;
	int _connections = -1;
	int _stamp;
	double _refresh;
	int _idleTicks;
	bool _unlocked;
	bool _card;
	Connection _target;
	SuperuserContextMenu _menu;
	bool _staff;
	Sandbox.UI.Label _hint;
	Sandbox.UI.Label _caption;
	public bool CloseRequested => _board.CloseRequested;

	public SBRosterLive( SuperuserHost host, SBRosterGame game, SBScoreboardLayout layout )
	{
		_host = host;
		_game = game;
		SuperuserUiRoot.Prepare( this );
		StyleSheet.Load( "/Code/UI/SBreen/SBScoreboard.scss" );
		AddClass( "sb-score-surface" );
		if ( layout.Theme != "custom" ) SetClass( "sandbox-light", game.LightTheme( host.Scene ) );
		if ( layout.Dim > 0 ) Style.BackgroundColor = Color.Black.WithAlpha( layout.Dim / 100f );
		if ( layout.Particles ) AddChild( new SBRosterParticles( SBTint.Ink( layout.Accent ) ) );
		_board = AddChild( new SBScoreboard( layout, false ) );
		_board.Choose = Choose;
		_unlocked = layout.Cursor == "auto";
		SetClass( "locked", !_unlocked );
		if ( !_unlocked ) _hint = SBScoreboard.Literal( this, "sb-score-hint", SuperuserLocale.Text( "Right-click to unlock cursor" ) );
	}

	public static bool Native( SBScoreboardLayout layout )
	{
		return layout.Theme == "native" && layout.Title == "{server}" && layout.Header == "" && layout.Footer == ""
			&& layout.Mode == "hold" && layout.Cursor == "auto" && layout.Left == "card" && layout.Right == "menu"
			&& layout.Group == "none" && layout.Prefixes == "auto" && !layout.Search && !layout.Friends && !layout.Particles
			&& layout.Sort == "native" && layout.Width == 700 && layout.Height == 690 && layout.RowHeight == 40
			&& layout.Radius == 8 && layout.Padding == 8 && layout.Spacing == 2 && layout.Blur == 6 && layout.Shadow == 0
			&& layout.Border == 0 && layout.Dim == 0 && layout.Font == "Inter" && layout.FontSize == 13 && layout.Weight == 600
			&& layout.Markup is null && string.Join( ",", layout.Columns ) == "avatar,name,kills,deaths,ping,mute";
	}

	public void Mount( Sandbox.UI.Panel native )
	{
		if ( native is not null )
		{
			foreach ( var panel in native.Descendants )
				if ( panel.HasClass( "map" ) ) { _caption = panel as Sandbox.UI.Label; break; }
		}
		Pulse();
		if ( native is null ) return;
		_native = native;
		_display = native.Style.Display;
		native.Style.Display = DisplayMode.None;
	}

	public bool Attached( SuperuserHost host ) => _host.IsValid() && _host.GameObject == host.GameObject
		&& !IsDeleting && (_native is null || _native.IsValid() && _native.Style.Display == DisplayMode.None);

	public bool Leased() => _host.IsValid() && !IsDeleting && _idleTicks <= 2;

	public void Steer()
	{
		if ( !_unlocked )
		{
			var smart = _board.Layout.Cursor == "smart" && (!Input.Down( "Score" ) || Input.MouseWheel.y != 0 || Input.UsingController);
			if ( !smart && !Input.Pressed( "attack2" ) ) return;
			_unlocked = true;
			RemoveClass( "locked" );
			_hint.Style.Display = DisplayMode.None;
		}
		Input.AnalogLook = Angles.Zero;
		Input.MouseWheel = Vector2.Zero;
		Input.ReleaseAction( "attack1" );
		Input.ReleaseAction( "attack2" );
		if ( Input.Keyboard.Pressed( "enter" ) || Input.Keyboard.Pressed( "pad_enter" ) ) Input.ReleaseAction( "chat" );
	}

	public void Pulse()
	{
		var now = RealTime.NowDouble;
		if ( now >= _refresh || _connections != Connection.All.Count || _snapshot != _host.Ranks || _hidden != _host.Vanished || _seers != _host.VanishSeers ) Refresh();
		if ( _target is not null && (!Visible( _target ) || _staff && _menu is not null && _menu.IsValid() && !PlayersAllowed( _host.Scene.Get<SuperuserMenu>() )) ) ClosePlayer();
		_idleTicks = 0;
	}

	public void Visibility( HashSet<Guid> mapped, bool canSee )
	{
		if ( !_host.IsValid() || (_mapped == mapped && _canSee == canSee) ) return;
		_mapped = mapped;
		_canSee = canSee;
		Refresh();
		if ( _target is not null && !Visible( _target ) ) ClosePlayer();
	}

	void Refresh()
	{
		_refresh = RealTime.NowDouble + 1.0;
		_connections = Connection.All.Count;
		_snapshot = _host.Ranks;
		_hidden = _host.Vanished;
		_seers = _host.VanishSeers;
		var tags = _host.PlayerTags;
		tags.Read( _snapshot );
		_stamp++;
		var server = string.IsNullOrEmpty( Networking.ServerName ) ? "Sandbox" : Networking.ServerName;
		var caption = _caption is not null && _caption.IsValid() ? _caption.Text : "";
		_board.SetServer( SBChatText.Clean( server, 128 ), SBChatText.Clean( Networking.MapName, 128 ), caption, Networking.MaxPlayers );
		_game.Collect( _host.Scene );
		var count = 0;
		foreach ( var connection in Connection.All )
		{
			if ( connection.IsDedicatedServer ) continue;
			var vanished = _host.Vanish.IsOnlineVanished( connection );
			if ( vanished && !_host.Vanish.CanSee ) continue;
			if ( ++count > SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			var key = connection.Id;
			if ( !_players.ContainsKey( key ) )
			{
				var playerId = tags.RosterId( connection );
				if ( playerId is null ) continue;
				var added = _board.AddPlayer( playerId, connection == Connection.Local );
				added.PlayerId = key;
				_players[key] = added;
			}
			var line = _players[key];
			line.Stamp = _stamp;
			var id = line.SteamId;
			_game.Read( _host, connection );
			line.RankId = tags.Rank( id );
			var friend = (_board.Layout.Friends || _board.Layout.Group == "friends") && SuperuserSteamIdText.IsId( id ) && _game.FriendOfLocalPlayer( connection );
			line.Show( connection.DisplayName, tags.Title( id ), tags.Level( id ), (int)MathF.Ceiling( connection.Ping ), vanished,
				_game.Kills, _game.Deaths, tags.Playtime( id ), _game.Team, friend,
				Sandbox.Platform.VoiceChat.IsMuted( connection ), _game.Dead, tags.Source( id, true ), tags.Ink( id ), tags.Custom( id ) );
		}
		for ( int i = _board.Lines.Count - 1; i >= 0; i-- )
		{
			var line = _board.Lines[i];
			if ( line.Stamp == _stamp ) continue;
			_players.Remove( line.PlayerId );
			_board.Lines.RemoveAt( i );
			line.Delete( true );
		}
		_board.Arrange();
	}

	bool Visible( Connection connection ) => Leased() && connection is not null && _players.ContainsKey( connection.Id )
		&& connection.IsActive && (_host.Vanish.CanSee || !_host.Vanish.IsOnlineVanished( connection ));


	void ClosePlayer()
	{
		if ( _menu is not null && _menu.IsValid() ) _menu.Close();
		_menu = null;
		if ( _card ) Game.Overlay.ClosePlayerCard();
		_card = false;
		_staff = false;
		_target = null;
	}

	void Choose( SBScoreboardRow line, string action )
	{
		if ( !_unlocked || !line.IsValid() || line.HasClass( "hidden" ) ) return;
		Connection target = null;
		foreach ( var connection in Connection.All ) if ( connection.Id == line.PlayerId ) { target = connection; break; }
		if ( !Visible( target ) ) return;
		ClosePlayer();
		_target = target;
		var id = line.SteamId;
		var individual = SuperuserSteamIdText.IsId( id );
		if ( action == "card" && individual )
		{
			Game.Overlay.ShowPlayerCard( target.SteamId );
			_card = true;
			return;
		}
		if ( action == "profile" && individual ) { Game.Overlay.OpenUrl( "https://steamcommunity.com/profiles/" + id ); return; }
		_menu = SuperuserContextMenu.OpenAt( this, Mouse.Position );
		var heading = _menu.AddChild<Sandbox.UI.Panel>( "context-player" );
		heading.AddChild( new SuperuserAvatar() ).Show( id );
		SBScoreboard.Literal( heading, "player-name", line.PlayerName );
		SBScoreboard.Literal( _menu, "context-heading", line.Rank + " / " + line.Team );
		if ( individual )
		{
			System.Action profile = () => { if ( Visible( target ) ) Game.Overlay.OpenUrl( "https://steamcommunity.com/profiles/" + id ); };
			_menu.Add( "pop-out", SuperuserLocale.Text( "Steam profile" ), "", true, "", profile );
			if ( target != Connection.Local )
			{
				// Sandbox deliberately routes personal mute/unmute through its native player card.
				System.Action mute = () => { if ( Visible( target ) ) Choose( line, "card" ); };
				_menu.Add( "mic-off", SuperuserLocale.Text( line.Muted ? "Unmute" : "Mute" ) + "…", "", true, "", mute );
			}
		}
		if ( id != "" )
		{
			System.Action copy = () => { if ( Visible( target ) ) SuperuserPlayerMenu.Copy( this, SuperuserLocale.Text( "Steam ID" ), id ); };
			_menu.Add( "copy", SuperuserLocale.Text( "Copy Steam ID" ), "", true, "", copy );
		}
		System.Action copyName = () => { if ( Visible( target ) ) SuperuserPlayerMenu.Copy( this, SuperuserLocale.Text( "Name" ), line.PlayerName ); };
		_menu.Add( "copy", SuperuserLocale.Text( "Copy name" ), "", true, "", copyName );
		var menu = _host.Scene.Get<SuperuserMenu>();
		var player = Online( menu, id );
		if ( player is null ) return;
		_staff = true;
		_menu.AddSeparator();
		foreach ( var actionId in new[] { "", "spectate", "bring", "goto", "warn", "gag", "ungag", "kick", "ban" } )
		{
			if ( actionId != "" && !player.Actions.Contains( actionId ) ) continue;
			var key = actionId;
			var icon = key == "" ? "person" : SuperuserPlayersText.ActionIcon( key );
			System.Action run = () =>
			{
				if ( !Visible( target ) ) return;
				Run( menu, id, key );
				_board.CloseRequested = true;
			};
			_menu.Add( icon, ActionLabel( key, id ), "", true, "", run );
		}
	}

	// A bare staff name without Players access is not a profile.
	public static bool PlayersAllowed( SuperuserMenu menu )
	{
		if ( menu is null || !menu.IsValid() || !menu.Data.IsAdmin() || menu.Root is null || !menu.Root.Built ) return false;
		foreach ( var slot in menu.Root.Slots ) if ( slot.Id == "players" ) return slot.Allowed && !slot.Broken;
		return false;
	}

	public static SuperuserMenuPlayer Online( SuperuserMenu menu, string id )
	{
		if ( string.IsNullOrEmpty( id ) || !PlayersAllowed( menu ) ) return null;
		foreach ( var player in menu.Data.Players() )
			if ( player.SteamId == id && player.Online ) return player;
		return null;
	}

	public static string ActionLabel( string action, string id )
	{
		var label = action == "" ? SuperuserLocale.Text( "Open profile" ) : SuperuserPlayersText.ActionName( action );
		if ( action == "spectate" && SuperuserSpectateHud.Watching( id ) ) label = SuperuserLocale.Text( "Stop spectating" );
		else if ( action != "" && action != "spectate" && action != "ungag" && !SuperuserPlayersText.IsTeleport( action ) ) label += "…";
		return label;
	}

	public static void Run( SuperuserMenu menu, string id, string action )
	{
		var current = Online( menu, id );
		if ( current is null || (action != "" && !current.Actions.Contains( action )) ) return;
		if ( action == "" )
		{
			if ( menu.OpenNow() ) menu.Root.Go( "players", id );
			return;
		}
		if ( action != "spectate" && !menu.OpenNow() ) return;
		System.Func<SuperuserMenuPlayer> lookup = () => Online( menu, id );
		SuperuserPlayerMenu.Run( menu.Root, action, lookup );
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		if ( e.Button.ToLowerInvariant() == "tab" ) { _board.CloseRequested = true; e.StopPropagation = true; return; }
		base.OnButtonTyped( e );
	}

	public override void Tick()
	{
		base.Tick();
		_idleTicks++;
		if ( !Leased() && !IsDeleting ) Dismiss();
	}

	void Restore()
	{
		ClosePlayer();
		if ( _native is not null && _native.IsValid() && _native.Style.Display == DisplayMode.None ) _native.Style.Display = _display;
		_native = null;
	}

	public void Dismiss()
	{
		Restore();
		foreach ( var panel in Descendants ) if ( panel.HasFocus ) panel.Blur();
		AddClass( "locked" );
		Delete( false );
	}

	public override void OnDeleted()
	{
		Restore();
		base.OnDeleted();
	}
}
