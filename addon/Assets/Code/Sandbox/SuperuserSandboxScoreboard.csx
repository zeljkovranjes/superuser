/// <summary>
/// Vanished players in Sandbox's scoreboard, on one machine: their rows are hidden where the player may not see them,
/// and carry the vanished icon for staff. Sandbox rebuilds its rows every second and may give
/// a row another player, so every row is checked each frame while anyone is vanished; rows hidden here are shown again
/// when that no longer holds.
/// </summary>
public sealed class SuperuserSandboxScoreboard : SBRosterGame
{
	public const string MarkClass = "superuser-vanished-mark";
	const int MostRows = 256;
	const int MostDepth = 8;

	Sandbox.UI.Panel _rows;
	List<ScoreboardRow> _hidden = new List<ScoreboardRow>();
	Sandbox.UI.Menu _quick;
	ScoreboardRow _source;
	Guid _connection;
	SBBoardRows _lease;
	Dictionary<Guid, PlayerData> _data = new Dictionary<Guid, PlayerData>();
	Dictionary<Guid, Player> _pawns = new Dictionary<Guid, Player>();
	ScoreboardRow _relationship;
	bool _decorated;
	string _rankSheet;
	double _nextTags;

	// ScoreboardRow consumes right-click before listeners run. Extend its own popup instead: keep Steam profile,
	// copy and the left-click player card, but send moderation through Superuser (including reasons and immunity).
	public void QuickActions( SuperuserHost host )
	{
		var down = Input.Down( "Score" );
		if ( _lease is not null && (!down || !Adapting || !_lease.Attached()) )
		{
			if ( _lease.IsValid() ) _lease.Delete( true );
			_lease = null;
		}
		if ( down && Adapting ) Adapt( host );
		else if ( down ) NativeTags( host );
		else _nextTags = 0;
		if ( _quick is not null )
		{
			if ( _quick.IsValid() && _quick.IsOpen )
			{
				var current = host.Scene.Get<SuperuserMenu>();
				if ( down && Surface is null && _source.IsValid() && Id( _source ) == _connection && Visible( host, _source )
					&& (!_quickStaff || SBRosterLive.PlayersAllowed( current )) ) return;
				_quick.Close();
			}
			_quick = null;
			_source = null;
		}
		if ( !down || Surface is not null ) return;
		var rows = Rows( host.Scene );
		if ( rows is null ) return;
		var root = rows.FindPopupPanel();
		if ( root is null ) return;
		foreach ( var child in root.Children )
		{
			var popup = child as Sandbox.UI.Popup;
			if ( popup is null || popup.IsDeleting ) continue;
			var row = popup.PopupSource as ScoreboardRow;
			if ( row is null || !Visible( host, row ) ) continue;
			var first = popup.Children.FirstOrDefault() as Sandbox.UI.Menu;
			if ( first is null || first.ParentMenu is null ) continue;
			var menu = host.Scene.Get<SuperuserMenu>();
			var player = SBRosterLive.Online( menu, SuperuserHostState.PlayerId( row.Connection ) );
			if ( player is null && !Adapting ) return;
			_quick = first.ParentMenu;
			_source = row;
			_connection = Id( row );
			_quickStaff = player is not null;
			Fill( _quick, menu, player, row.Connection );
			return;
		}
	}

	bool _quickStaff;

	// Breen cannot inspect Steam's Friend record directly. Ask the game's own row to resolve its
	// public friend class. A single detached row is sufficient, even while the native list is hidden.
	public override bool FriendOfLocalPlayer( Connection connection )
	{
		_relationship ??= new ScoreboardRow();
		_relationship.Connection = connection;
		_relationship.Tick();
		return _relationship.HasClass( "friend" );
	}

	public override bool Busy( Scene scene )
	{
		if ( !Hud.IsVisible( HudElement.Scoreboard ) ) return true;
		var spawn = scene.Get<SpawnMenuHost>();
		return spawn is not null && spawn.Panel is not null && spawn.Panel.HasClass( "open" );
	}

	public override bool LightTheme( Scene scene )
	{
		var spawn = scene.Get<SpawnMenuHost>();
		if ( spawn is null || spawn.Panel is null ) return true;
		var root = spawn.Panel.FindRootPanel();
		return root is null || root.HasClass( "sandbox-light" );
	}

	public override Sandbox.UI.Panel NativeBoard( Scene scene )
	{
		var native = Rows( scene );
		while ( native is not null && !native.HasClass( "board" ) ) native = native.Parent;
		return native;
	}

	// One pass per refresh, not two scene queries per connection.
	public override void Collect( Scene scene )
	{
		_data.Clear();
		_pawns.Clear();
		foreach ( var data in scene.GetAllComponents<PlayerData>() )
			if ( data.Network.Owner is not null ) _data[data.Network.Owner.Id] = data;
		foreach ( var pawn in scene.GetAllComponents<Player>() )
			if ( pawn.Network.Owner is not null && !pawn.GameObject.IsDestroyed ) _pawns[pawn.Network.Owner.Id] = pawn;
	}

	SuperuserPropProtectionNet _sharing;

	static readonly string[] PublicFields = new string[] { "health", "maxHealth", "armor", "ammo", "reserve", "weapon", "speed", "team", "kills", "deaths", "buddy" };
	public override string[] PublicKeys() => PublicFields;

	public override string BuddyVersion( Scene scene )
	{
		if ( !_sharing.IsValid() ) _sharing = SuperuserPropProtectionNet.Find( scene );
		return !_sharing.IsValid() || !_sharing.IsRunning || _sharing.State.BuddiesProblem is not null ? null : _sharing.Buddies;
	}

	public override SuperuserPropProtectionBuddies Buddies() => _sharing.State.Buddies;

	public override void PublicRead( SuperuserHost host, Connection connection, GameObject body, SBPublicRow row, SBPublicKeys keys )
	{
		var hot = keys.Hot;
		if ( (hot & 192) != 0 && _data.ContainsKey( connection.Id ) )
		{
			var data = _data[connection.Id];
			if ( keys.Number( SBPublicRow.Kills ) ) row.Number( SBPublicRow.Kills, data.Kills );
			if ( keys.Number( SBPublicRow.Deaths ) ) row.Number( SBPublicRow.Deaths, data.Deaths );
		}
		if ( body is null ) return;
		var player = body.GetComponent<Player>();
		if ( !player.IsValid() || !player.Active ) return;
		if ( keys.Team )
		{
			var team = SBRosterGame.PublicTeam( body );
			if ( team != "" ) row.Set( "team", team );
		}
		if ( keys.MaxHealth && player.MaxHealth > 0 ) row.Set( "maxHealth", SuperuserArgumentParser.Format( Math.Round( player.MaxHealth ) ) );
		var speed = -1f;
		if ( (hot & 16) != 0 )
		{
			var physics = player.Controller?.Body;
			if ( physics.IsValid() ) speed = physics.Velocity.Length;
		}
		var ammo = -1;
		var reserve = -1;
		if ( keys.Weapon || (hot & 12) != 0 )
		{
			var gun = player.GetComponent<PlayerInventory>()?.ActiveWeapon;
			if ( gun.IsValid() )
			{
				if ( keys.Weapon ) row.Set( "weapon", SBWorldSignalSandbox.Label( gun.GameObject.Name ) );
				if ( (hot & 12) != 0 && gun.UsesAmmo )
				{
					if ( (hot & 8) != 0 ) reserve = gun.Ammo1;
					if ( (hot & 4) != 0 ) ammo = gun.UsesClips ? gun.Clip1 : gun.Ammo1;
				}
			}
		}
		if ( (hot & 31) != 0 ) row.Vitals( (hot & 1) != 0 ? player.Health : -1, (hot & 2) != 0 ? player.Armour : -1, ammo, reserve, speed );
	}

	public override void Read( SuperuserHost host, Connection connection )
	{
		var key = connection.Id;
		var data = _data.ContainsKey( key ) ? _data[key] : null;
		Kills = data is null ? 0 : data.Kills;
		Deaths = data is null ? 0 : data.Deaths;
		Dead = !_pawns.ContainsKey( key );
		Team = Dead ? SuperuserLocale.Text( "Spectators" ) : SBRosterGame.TeamName( _pawns[key].GameObject );
	}

	void Adapt( SuperuserHost host )
	{
		try
		{
			if ( _lease is null )
			{
				var rows = Rows( host.Scene );
				if ( rows is null || rows.Parent is null || rows.Style.Display == DisplayMode.None ) return;
				_lease = rows.Parent.AddChild( new SBBoardRows( rows ) );
			}
			_lease.Pulse( host );
		}
		catch ( Exception e )
		{
			if ( _lease is not null && _lease.IsValid() ) _lease.Delete( true );
			_lease = null;
			Adapting = false;
			Log.Warning( "Superuser: restored Sandbox rows: " + e.Message );
		}
	}

	void NativeTags( SuperuserHost host )
	{
		if ( _rankSheet == host.Ranks && RealTime.NowDouble < _nextTags ) return;
		_rankSheet = host.Ranks;
		_nextTags = RealTime.NowDouble + 0.2;
		var tags = host.PlayerTags;
		tags.Read( host.Ranks );
		if ( !tags.Any && !_decorated ) return;
		var rows = Rows( host.Scene );
		if ( rows is null ) return;
		var seen = 0;
		foreach ( var child in rows.Children )
		{
			if ( ++seen > MostRows ) break;
			if ( child is ScoreboardRow row && row.ChildrenCount > 0 ) SBBoardRows.Decorate( row, tags, false );
		}
		_decorated = tags.Any;
	}

	static bool Visible( SuperuserHost host, ScoreboardRow row )
	{
		return row.Connection is not null && row.Style.Display != DisplayMode.None
			&& (host.Vanish.CanSee || !host.Vanish.IsOnlineVanished( row.Connection ));
	}

	static void Fill( Sandbox.UI.Menu popup, SuperuserMenu menu, SuperuserMenuPlayer player, Connection target )
	{
		var kick = popup.FindOption( "#ui.scoreboard.kick" );
		var ban = popup.FindOption( "#ui.scoreboard.ban" );
		if ( kick is not null ) popup.Remove( kick );
		if ( ban is not null ) popup.Remove( ban );
		if ( target != Connection.Local && SuperuserSteamIdText.IsId( SuperuserHostState.PlayerId( target ) ) )
		{
			System.Action card = () => Game.Overlay.ShowPlayerCard( target.SteamId );
			popup.AddOption( SuperuserLocale.Text( Sandbox.Platform.VoiceChat.IsMuted( target ) ? "Unmute" : "Mute" ) + "…", "volume_off", card );
		}
		if ( player is null ) return;
		if ( kick is null && ban is null ) popup.AddSeparator();
		Option( popup, menu, player, "", "manage_accounts" );
		Option( popup, menu, player, "spectate", "visibility" );
		Option( popup, menu, player, "bring", "download" );
		Option( popup, menu, player, "goto", "upload" );
		Option( popup, menu, player, "warn", "warning" );
		Option( popup, menu, player, "gag", "mic_off" );
		Option( popup, menu, player, "ungag", "mic" );
		Option( popup, menu, player, "kick", "person_remove" );
		Option( popup, menu, player, "ban", "gavel" );
	}

	static void Option( Sandbox.UI.Menu popup, SuperuserMenu menu, SuperuserMenuPlayer player, string action, string icon )
	{
		if ( action != "" && !player.Actions.Contains( action ) ) return;
		var id = player.SteamId;
		System.Action choose = () => SBRosterLive.Run( menu, id, action );
		popup.AddOption( SBRosterLive.ActionLabel( action, id ), icon, choose );
	}

	public void Show( Scene scene, HashSet<Guid> vanished, bool canSee )
	{
		for ( var i = _hidden.Count - 1; i >= 0; i-- )
		{
			var row = _hidden[i];
			if ( row is not null && row.IsValid() && !canSee && vanished.Contains( Id( row ) ) ) continue;
			_hidden.RemoveAt( i );
			if ( row is not null && row.IsValid() ) row.Style.Display = null;
		}

		if ( Surface is not null && Surface.IsValid() ) Surface.Visibility( vanished, canSee );
		if ( _lease is not null && _lease.IsValid() ) _lease.Visibility( vanished, canSee );
		var rows = Rows( scene );
		if ( rows is null ) return;
		var seen = 0;
		foreach ( var child in rows.Children )
		{
			if ( ++seen > MostRows ) break;
			var row = child as ScoreboardRow;
			if ( row is null ) continue;
			var isVanished = vanished.Contains( Id( row ) );
			if ( !canSee && isVanished && row.Style.Display != DisplayMode.None )
			{
				row.Style.Display = DisplayMode.None;
				if ( _hidden.Count < MostRows ) _hidden.Add( row );
			}

			Mark( row, canSee && isVanished );
		}
	}

	static Guid Id( ScoreboardRow row ) => row.Connection is null ? Guid.Empty : row.Connection.Id;

	// The vanished icon after the player's name, for staff only
	public static void Mark( ScoreboardRow row, bool wanted )
	{
		Sandbox.UI.Panel mark = null;
		foreach ( var child in row.Children )
		{
			if ( !child.HasClass( MarkClass ) ) continue;
			mark = child;
			break;
		}

		if ( !wanted )
		{
			if ( mark is not null ) mark.Delete( true );
			return;
		}

		if ( mark is not null || row.ChildrenCount == 0 ) return;
		var icon = row.AddChild( new Sandbox.UI.Label( SuperuserIcons.Glyph( "eye-off" ), MarkClass ) );
		icon.Style.FontFamily = "Superuser Icons";
		icon.Style.FontSize = Length.Pixels( 14f );
		icon.Style.Width = Length.Pixels( 14f );
		icon.Style.Height = Length.Pixels( 14f );
		icon.Style.FontColor = new Color( 0.88f, 0.66f, 0.29f );
		icon.Style.MarginLeft = Length.Pixels( 6f );
		icon.Style.MarginRight = Length.Pixels( 6f );
		icon.Style.AlignSelf = Align.Center;
		icon.Style.FlexShrink = 0f;
		SBBoardRows.Place( row, icon, true );
	}

	// The scoreboard's rows panel (found again when Sandbox rebuilt it)
	Sandbox.UI.Panel Rows( Scene scene )
	{
		if ( _rows is not null && _rows.IsValid() ) return _rows;
		_rows = null;
		if ( scene is null ) return null;
		foreach ( var board in scene.GetAllComponents<Scoreboard>() )
		{
			_rows = Find( board.Panel, "rows" );
			if ( _rows is not null ) break;
		}

		return _rows;
	}

	// The first panel with this class under root (breadth first, a few levels deep)
	static Sandbox.UI.Panel Find( Sandbox.UI.Panel root, string name )
	{
		if ( root is null ) return null;
		var level = new List<Sandbox.UI.Panel> { root };
		for ( var depth = 0; depth < MostDepth && level.Count > 0; depth++ )
		{
			var next = new List<Sandbox.UI.Panel>();
			foreach ( var panel in level )
			{
				if ( panel.HasClass( name ) && panel is not SBBoardRows ) return panel;
				foreach ( var child in panel.Children )
					if ( next.Count < MostRows ) next.Add( child );
			}

			level = next;
		}

		return null;
	}
}
