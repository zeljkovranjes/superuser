/// <summary>
/// Vanished players in Sandbox's scoreboard, on one machine: their rows are hidden where the player may not see them,
/// and carry the vanished icon (hover: what it means) for staff. Sandbox rebuilds its rows every second and may give
/// a row another player, so every row is checked each frame while anyone is vanished; rows hidden here are shown again
/// when that no longer holds.
/// </summary>
public sealed class SuperuserSandboxScoreboard
{
	public const string MarkClass = "superuser-vanished-mark";
	const int MostRows = 256;
	const int MostDepth = 8;

	Sandbox.UI.Panel _rows;
	List<ScoreboardRow> _hidden = new List<ScoreboardRow>();
	Sandbox.UI.Menu _quick;
	ScoreboardRow _source;
	Guid _connection;
	bool _scoreDown;

	// ScoreboardRow consumes right-click before listeners run. Extend its own popup instead: keep Steam profile,
	// copy and the left-click player card, but send moderation through Superuser (including reasons and immunity).
	public void QuickActions( SuperuserHost host )
	{
		var down = Input.Down( "Score" );
		var scan = down || _scoreDown;
		_scoreDown = down;
		if ( _quick is not null )
		{
			if ( _quick.IsValid() && _quick.IsOpen )
			{
				var current = host.Scene.Get<SuperuserMenu>();
				if ( current is not null && current.Data.IsAdmin() && _source.IsValid() && Id( _source ) == _connection
					&& Visible( host, _source ) ) return;
				_quick.Close();
			}
			_quick = null;
			_source = null;
		}
		if ( !scan ) return;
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
			var player = Online( menu, SuperuserHostState.PlayerId( row.Connection ) );
			if ( player is null ) return;
			_quick = first.ParentMenu;
			_source = row;
			_connection = Id( row );
			Fill( _quick, menu, player );
			return;
		}
	}

	static bool Visible( SuperuserHost host, ScoreboardRow row )
	{
		return row.Connection is not null && row.Style.Display != DisplayMode.None
			&& (host.Vanish.CanSee || !host.Vanish.IsOnlineVanished( row.Connection ));
	}

	// A bare staff name without Players access is not a profile.
	static SuperuserMenuPlayer Online( SuperuserMenu menu, string id )
	{
		if ( id is null || menu is null || !menu.IsValid() || !menu.Data.IsAdmin() || menu.Root is null || !menu.Root.Built ) return null;
		foreach ( var slot in menu.Root.Slots )
		{
			if ( slot.Id != "players" || !slot.Allowed || slot.Broken ) continue;
			foreach ( var player in menu.Data.Players() )
				if ( player.SteamId == id && player.Online ) return player;
		}
		return null;
	}

	static void Fill( Sandbox.UI.Menu popup, SuperuserMenu menu, SuperuserMenuPlayer player )
	{
		var kick = popup.FindOption( "#ui.scoreboard.kick" );
		var ban = popup.FindOption( "#ui.scoreboard.ban" );
		if ( kick is not null ) popup.Remove( kick );
		if ( ban is not null ) popup.Remove( ban );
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
		var label = action == "" ? SuperuserLocale.Text( "Open profile" ) : SuperuserPlayersText.ActionName( action );
		if ( action == "spectate" && SuperuserSpectateHud.Watching( id ) ) label = SuperuserLocale.Text( "Stop spectating" );
		else if ( action != "" && action != "spectate" && action != "ungag" && !SuperuserPlayersText.IsTeleport( action ) ) label += "…";
		System.Action choose = () =>
		{
			var current = Online( menu, id );
			if ( current is null || (action != "" && !current.Actions.Contains( action )) ) return;
			if ( action == "spectate" )
			{
				SuperuserPlayerMenu.Spectate( menu.Root, id );
				return;
			}
			if ( !menu.OpenNow() ) return;
			menu.Root.Go( "players", action == "" ? id : "" );
			if ( action == "" ) return;
			foreach ( var slot in menu.Root.Slots )
				if ( slot.Allowed && slot.Section is SuperuserPlayersSection players ) players.Arm( id, action );
		};
		popup.AddOption( label, icon, choose );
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
	static void Mark( ScoreboardRow row, bool wanted )
	{
		Sandbox.UI.Panel mark = null;
		var name = -1;
		var index = 0;
		foreach ( var child in row.Children )
		{
			if ( child.HasClass( MarkClass ) ) mark = child;
			else if ( child.HasClass( "name" ) ) name = index;
			index++;
		}

		if ( !wanted )
		{
			if ( mark is not null ) mark.Delete( true );
			return;
		}

		if ( mark is not null ) return;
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
		icon.Tooltip = "Vanished: only staff with admin.vanish see this player.";
		if ( name >= 0 ) row.SetChildIndex( icon, name + 1 );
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
				if ( panel.HasClass( name ) ) return panel;
				foreach ( var child in panel.Children )
					if ( next.Count < MostRows ) next.Add( child );
			}

			level = next;
		}

		return null;
	}
}
