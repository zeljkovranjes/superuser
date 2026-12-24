/// <summary>
/// Open profile is navigation. All other choices act directly on the selected player.
/// </summary>
public static class SuperuserPlayerMenu
{
	const int MostActions = 16;

	public static void Fill( SuperuserContextMenu menu, Sandbox.UI.Panel anyPanel, SuperuserMenuPlayer player, System.Action<string> run,
		System.Action<string> open )
	{
		var steamId = player.SteamId;
		var name = player.Name;
		var actions = player.Actions;
		menu.Parent.AddClass( "player-context" );
		menu.AddPlayerHeading( steamId, name );
		System.Action profile = () => { open( steamId ); };
		menu.Add( "person", SuperuserLocale.Text( "Open profile" ), "", true, "", profile );
		System.Action copyId = () => { Copy( anyPanel, SuperuserLocale.Text( "Steam ID" ), steamId ); };
		menu.Add( "copy", SuperuserLocale.Text( "Copy Steam ID" ), "", true, "", copyId );
		System.Action copyName = () => { Copy( anyPanel, SuperuserLocale.Text( "Name" ), name ); };
		menu.Add( "copy", SuperuserLocale.Text( "Copy name" ), "", name != "", SuperuserLocale.Text( "No name known" ), copyName );
		var list = actions ?? new List<string>();
		menu.AddSeparator();
		for ( int i = 0; i < list.Count && i < MostActions; i++ ) Action( menu, steamId, list[i], SuperuserMenuSections.WhyNot( anyPanel, list[i] ), run );
		// Go to can still be allowed for a protected target: it moves the caller only.
		if ( list.Count == 0 || (list.Count == 1 && list[0] == "goto") )
		{
			var status = menu.AddChild<Sandbox.UI.Panel>( "context-locked" );
			SuperuserIcons.Add( status, "lock" );
			SuperuserText.Clip( status.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "No moderation actions available" ) ) ) ).AddClass( "item-label" );
		}
		SBPageActions.Context( menu, anyPanel, "players", steamId );
	}

	static void Action( SuperuserContextMenu menu, string steamId, string action, string why, System.Action<string> run )
	{
		var stop = action == "spectate" && SuperuserSpectateHud.Watching( steamId );
		var label = stop ? SuperuserLocale.Text( "Stop spectating" ) : SuperuserPlayersText.ActionName( action );
		var icon = stop ? "eye-off" : SuperuserPlayersText.ActionIcon( action );
		if ( NeedsForm( action ) ) label += "…";
		System.Action choose = () => { run( action ); };
		menu.Add( icon, label, "", why == "", SuperuserLocale.Text( why ), choose );
	}

	static bool NeedsForm( string action ) => action == "warn" || action == "kick" || action == "note" || SuperuserPlayersText.TakesLength( action );

	// Re-read the host's allowed actions on choice and again before submitting a draft.
	public static void Run( Sandbox.UI.Panel parent, string action, System.Func<SuperuserMenuPlayer> current )
	{
		var root = SuperuserMenuSections.Root( parent );
		if ( root is null || !root.Allowed( "players" ) ) return;
		var player = current();
		if ( player is null || !player.Actions.Contains( action ) || root.Data.WhyNot( action ) != "" ) return;
		var id = player.SteamId;
		if ( action == "acclip" ) SuperuserLogActions.Clip( parent, id );
		else if ( action == "spectate" ) Spectate( parent, id );
		else if ( action == "screenshot" || action == "screenshots" ) Shot( parent, action, id, "" );
		else if ( SuperuserPlayersText.IsTeleport( action ) ) Teleport( parent, action, id, player.Name != "" ? player.Name : id );
		else if ( action == "ungag" || action == "unban" ) Lift( parent, action, player );
		else if ( action == "note" && root.Data.Has( SuperuserPermissions.History ) )
			SuperuserPlayerNotesModal.Open( parent, id, player.Name, true );
		else if ( NeedsForm( action ) )
		{
			var access = root.Data.LogAccessVersion;
			System.Func<bool> allowed = () =>
			{
				if ( !root.Allowed( "players" ) || !root.Data.IsAdmin() || root.Data.LogAccessVersion != access ) return false;
				var latest = current() ?? SuperuserLogActions.Online( root.Data, id );
				if ( latest is not null ) return latest.SteamId == id && latest.Actions.Contains( action );
				if ( action == "kick" ) return false;
				var profile = Profile( root, id );
				return profile is not null && profile.Actions.Contains( action );
			};
			SuperuserPlayerActions.OpenForm( parent, id, player.Name, action, allowed, null );
		}
	}

	// Read current target grants by Steam ID without opening (or depending on) a profile drawer.
	public static SuperuserMenuProfile Profile( SuperuserMenuRoot root, string id )
	{
		if ( !root.Allowed( "players" ) || !root.Data.IsAdmin() ) return null;
		var page = root.Data.Page( SuperuserRanksRules.Query( "profile", id, "", 0 ) );
		if ( page.State != "ok" || page.Items.Count == 0 ) return null;
		var player = page.Items[0] as SuperuserMenuProfile;
		return player is not null && player.SteamId == id ? player : null;
	}

	// The host starts the camera and dismisses the menu only on success.
	public static void Spectate( Sandbox.UI.Panel anyPanel, string steamId )
	{
		var line = SuperuserSpectateHud.Watching( steamId ) ? "unspectate" : "spectate " + steamId;
		SuperuserMenuSections.Change( anyPanel, line, "", "" );
	}

	/// <summary>Bring, Go to or Return now, with Undo (Return puts back whoever moved).</summary>
	public static void Teleport( Sandbox.UI.Panel anyPanel, string action, string steamId, string who )
	{
		var done = (action == "bring" ? "Brought " : action == "goto" ? "Went to " : "Returned ") + who;
		SuperuserMenuSections.Change( anyPanel, action + " " + steamId, done, SuperuserPlayersText.TeleportUndo( action, steamId ) );
	}

	// Ungag and unban from the menu: run now; Undo puts it back for what was left of it, with its reason
	static void Lift( Sandbox.UI.Panel anyPanel, string action, SuperuserMenuPlayer player )
	{
		var ban = action == "unban";
		var who = player.Name != "" ? player.Name : player.SteamId;
		var done = (ban ? "Unbanned " : "Ungagged ") + who;
		var left = SuperuserPlayerActions.Remaining( ban ? player.BanEndsTicks : player.GagEndsTicks );
		var undo = SuperuserPlayersText.Command( ban ? "ban" : "gag", player.SteamId, left, ban ? player.BanReason : player.GagReason );
		SuperuserMenuSections.Change( anyPanel, action + " " + player.SteamId, done, undo );
	}

	/// <summary>Opens the screenshot viewer: <c>screenshot</c> asks their machine for one now (with an optional reason), <c>screenshots</c> shows their newest kept one.</summary>
	public static void Shot( Sandbox.UI.Panel anyPanel, string action, string steamId, string reason )
	{
		if ( action == "screenshot" ) SuperuserScreenshotViewer.Take( anyPanel, steamId, reason );
		else SuperuserScreenshotViewer.Open( anyPanel, steamId, "" );
	}

	/// <summary>
	/// Scripts can't reach the clipboard: the text shows selected in a field by the cursor, for Ctrl+C. A press outside or
	/// Escape closes it.
	/// </summary>
	public static void Copy( Sandbox.UI.Panel anyPanel, string what, string text )
	{
		CopyField( SuperuserPopover.At( anyPanel, Mouse.Position ), what, text );
	}

	/// <summary>An anchored copy chip must go away with the module or window that opened it.</summary>
	public static void CopyBeside( Sandbox.UI.Panel anchor, string what, string text )
	{
		CopyField( SuperuserPopover.Below( anchor ), what, text );
	}

	static void CopyField( SuperuserPopover popover, string what, string text )
	{
		popover.StyleSheet.Load( "/Code/UI/Players/SuperuserPlayers.scss" );
		popover.AddClass( "players-copy" );
		popover.AddChild( new Sandbox.UI.Label( what ) ).AddClass( "players-copy-title" );
		var field = popover.AddChild( new SuperuserCopyField() );
		field.AddClass( "superuser-field" );
		field.AddClass( "players-copy-field" );
		field.Text = text ?? "";
		field.Hint = popover.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Press Ctrl+C to copy" ) ) );
		field.Hint.AddClass( "players-copy-hint" );
	}
}

/// <summary>Only the native copy event can request a clipboard write in Breen. Never show success on selection alone.</summary>
public sealed class SuperuserCopyField : SuperuserEntry
{
	public Sandbox.UI.Label Hint { get; set; }
	bool _placed;
	float _copiedUntil;

	public SuperuserCopyField()
	{
		ReadOnly = true;
	}

	public override void Tick()
	{
		base.Tick();
		// Focus before the popup is placed is lost to the window that launched it.
		if ( !_placed && Parent.HasClass( "placed" ) )
		{
			_placed = true;
			Focus();
			var label = Children.OfType<Sandbox.UI.Label>().FirstOrDefault();
			if ( label is not null ) label.SetSelection( 0, Text.Length );
		}
		if ( _copiedUntil > 0f && RealTime.Now >= _copiedUntil )
		{
			_copiedUntil = 0f;
			Hint.Text = SuperuserLocale.Text( "Press Ctrl+C to copy" );
		}
	}

	public override string GetClipboardValue( bool cut )
	{
		var value = base.GetClipboardValue( false );
		if ( !string.IsNullOrEmpty( value ) )
		{
			Hint.Text = SuperuserLocale.Text( "Copied" );
			_copiedUntil = RealTime.Now + 1.2f;
		}
		return value;
	}
}
