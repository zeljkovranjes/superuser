/// <summary>
/// The admin menu on this machine (a client-only object with a <c>ScreenPanel</c>, made by <see cref="Ensure"/>):
/// watches the menu key (Insert unless changed: a tap toggles the menu, holding it peeks and closes on release),
/// Escape (one level back) and Ctrl+K (the palette) while the game has the keyboard, and steers the game while the
/// menu is open: the cursor shows, mouse look stops, WASD still moves (or nothing moves, with "Freeze movement while
/// open"). The frame is built in steps once this player is an admin (<see cref="SuperuserMenuData.IsAdmin"/>); for
/// anyone else nothing is built and the key does nothing.
/// </summary>
public sealed class SuperuserMenu : PanelComponent
{
	const string ObjectName = "Superuser Menu";
	const string FreezeKey = "menu/freeze";
	const string PeekKey = "menu/peek";
	// Held this long, the key peeks: the menu closes when it comes up
	const float PeekSeconds = 0.3f;
	// How often the key and the settings are read again (they change only in the menu's own settings)
	const float RereadSeconds = 0.5f;
	// How often the menu's callbacks are checked for a script reload
	const float ReloadCheckSeconds = 1f;
	// Sections not opened yet are built while the menu is closed: from this long into play, one every PrewarmSeconds
	const float PrewarmAfterSeconds = 15f;
	const float PrewarmSeconds = 0.25f;

	SuperuserMenuRoot _root;
	SuperuserMenuFeed _feed = SuperuserMenuDiscovery.Feed();
	string _key = SuperuserMenuKey.Default;
	bool _freeze;
	bool _peek = true;
	float _readAt = -100f;
	float _checkedAt;
	float _startedAt = -1f;
	float _prewarmedAt;
	bool _prewarmDone;
	bool _held;
	// An Escape the game saw (when), backed out on the next frame unless a control kept it meanwhile
	bool _escapeWaiting;
	float _escapeSeenAt;
	bool _openedByPress;
	float _downAt;
	int _localeVersion = -1;
	/// <summary>Makes this machine's menu object when it has none and returns it (null in the editor's scene). Searches the scene: keep what it returns.</summary>
	public static GameObject Ensure( Scene scene )
	{
		if ( SuperuserHost.IsEditing( scene ) ) return null;
		foreach ( var menu in scene.GetAllComponents<SuperuserMenu>() )
			if ( menu.IsValid() ) return menu.GameObject;
		var holder = scene.CreateObject( true );
		holder.Name = ObjectName;
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		holder.NetworkMode = NetworkMode.Never;
		var screen = holder.Components.Create<ScreenPanel>();
		screen.ZIndex = 200;
		holder.Components.Create<SuperuserMenu>();
		return holder;
	}

	/// <summary>Opens the admin menu on <paramref name="scene"/> when this player has admin access; false otherwise.</summary>
	public static bool OpenIn( Scene scene )
	{
		if ( scene is null ) return false;
		foreach ( var menu in scene.GetAllComponents<SuperuserMenu>() )
			if ( menu.IsValid() ) return menu.OpenNow();
		return false;
	}

	/// <summary>Re-reads the saved menu key on <paramref name="scene"/> immediately after <c>/menu key</c> changes it.</summary>
	public static void RefreshKeyIn( Scene scene )
	{
		if ( scene is null ) return;
		foreach ( var menu in scene.GetAllComponents<SuperuserMenu>() )
			if ( menu.IsValid() ) menu.RefreshKey();
	}

	public bool OpenNow()
	{
		if ( !Data.IsAdmin() ) return false;
		if ( _root is null || !_root.IsValid() )
		{
			if ( Panel is null ) return false;
			MakeRoot();
		}
		if ( !_root.IsOpen && SuperuserUiMemory.GetFlag( SuperuserAuroraPalette.ShuffleKey, false ) )
			SuperuserUiSystem.Current().Aurora.Shuffle();
		_root.SetOpen( true );
		return true;
	}

	public void RefreshKey()
	{
		_key = SuperuserMenuKey.Key();
		_readAt = RealTime.Now;
	}

	/// <summary>The menu's root panel; null on machines without admin access.</summary>
	public SuperuserMenuRoot Root => _root;

	/// <summary>What the menu shows and asks, filled by the host feed each frame, even before the frame is built.</summary>
	public SuperuserMenuData Data { get; private set; } = new SuperuserMenuData();

	// Another linked server: a menu of its own beside this one, with its own data. The local menu waits untouched behind it
	SuperuserMenuRoot _localRoot;
	SuperuserMenuFeed _remoteFeed;
	SuperuserMenuData _remoteData;

	/// <summary>The other server the menu shows (null: the one this player is on).</summary>
	public SUNetContext Remote => _remoteData?.Remote;

	/// <summary>
	/// Shows the whole menu of another linked server, or with "" of this one again. Every switch makes the other server's menu
	/// new, so nothing of an earlier one (rows, drafts, dialogs, searches, answers on their way) can be left in it.
	/// </summary>
	public void Switch( string server )
	{
		var open = IsOpen;
		if ( Remote is not null && Remote.Server == server ) return;
		LeaveRemote();
		var target = Data.Network.Server( server ?? "" );
		if ( target is null || target.Id == Data.Network.Here || target.WhyNotView() != "" || _root is null || !_root.IsValid() )
		{
			if ( open && _root is not null && _root.IsValid() ) _root.SetOpen( true );
			return;
		}
		_root.Suspend( true );
		_localRoot = _root;
		_remoteData = new SuperuserMenuData();
		_remoteData.Network = Data.Network;
		_remoteData.Remote = new SUNetContext( Data.Network, target );
		var feed = new SuperuserMenuHostFeed();
		feed.Remote = _remoteData.Remote;
		_remoteFeed = feed;
		_root = NewRoot( _remoteData );
		_root.SetOpen( true );
	}

	void LeaveRemote()
	{
		if ( _remoteData is null ) return;
		if ( _remoteFeed is SuperuserMenuHostFeed feed ) feed.Leave();
		if ( _root is not null && _root.IsValid() )
		{
			SuperuserMenuSections.ReleaseKeys( _root );
			_root.Delete( true );
		}
		_remoteData.Forget();
		_remoteData = null;
		_remoteFeed = null;
		_root = _localRoot;
		_localRoot = null;
		if ( _root is not null && _root.IsValid() ) _root.Suspend( false );
	}

	SuperuserMenuRoot NewRoot( SuperuserMenuData data )
	{
		var root = Panel.AddChild( new SuperuserMenuRoot() );
		SuperuserTooltip.Suppress( Panel );
		root.Data = data;
		root.Local = Data;
		System.Action<string> change = Switch;
		root.ShowServer = change;
		return root;
	}

	// The panel of another server ends when this player may no longer look, the link is gone or the server left the network
	void CheckRemote()
	{
		if ( _remoteData is null ) return;
		var network = Data.Network;
		if ( Data.IsAdmin() && network.IsLinked && network.MayView && network.Server( Remote.Server ) is not null ) return;
		var open = IsOpen;
		var name = Remote.Name;
		LeaveRemote();
		if ( !open || _root is null || !_root.IsValid() ) return;
		_root.SetOpen( true );
		SuperuserToasts.Show( _root, SuperuserLocale.Format( "{0} can't be shown any more. This is your own server again.", name, null, null ), "error", "", null );
	}

	/// <summary>Whether the menu is open.</summary>
	public bool IsOpen => _root is not null && _root.IsValid() && _root.IsOpen;

	// Before any text is built. Only the loaders are bound (0.2 ms); the chosen language alone is filled, on its first text
	protected override void OnStart()
	{
		base.OnStart();
		SuperuserLocalizationPacks.BindLoaders();
		SuperuserLocaleMemory.Load();
	}

	protected override void OnPreRender()
	{
		if ( IsOpen && _root.Shape is not null ) _root.Shape.RenderWorld();
	}

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		Panel.AddClass( "superuser-menu-screen" );
	}

	void MakeRoot()
	{
		_localeVersion = SuperuserLocale.Version();
		_root = NewRoot( Data );
	}
	// After a script reload every callback in the old tree is stale: the menu is made again (what it remembers is kept
	// on disk, the data here), open again if it was
	void CheckReload( SuperuserMenuRoot root )
	{
		if ( RealTime.Now - _checkedAt < ReloadCheckSeconds ) return;
		_checkedAt = RealTime.Now;
		if ( root.CallbacksCurrent() ) return;
		SBCatalog.Invalidate();
		var open = root.IsOpen;
		LeaveRemote();
		root = _root;
		root.Delete( true );
		if ( SuperuserLocale.IsEnabled() ) SuperuserLocalizationPacks.BindLoaders();
		MakeRoot();
		_prewarmDone = false;
		Log.Info( "Superuser menu: made again after a script reload" );
		if ( open && Data.IsAdmin() ) _root.SetOpen( true );
	}

	void CheckLocale( SuperuserMenuRoot root )
	{
		if ( SuperuserLocale.Version() == _localeVersion ) return;
		var open = root.IsOpen;
		LeaveRemote();
		root = _root;
		var current = root.Current;
		// The language list just had the keyboard
		SuperuserMenuSections.ReleaseKeys( root );
		root.Delete( true );
		MakeRoot();
		_prewarmDone = false;
		if ( open && Data.IsAdmin() )
		{
			_root.SetOpen( true );
			if ( current != "" ) _root.Go( current, "" );
		}
	}

	protected override void OnUpdate()
	{
		Feed();
		CheckRemote();
		Data.Network.OpenPages();
		if ( _startedAt < 0f ) _startedAt = RealTime.Now;
		var root = _root;
		// Only an admin's machine makes the menu at all; losing access takes it down (pinned windows too)
		if ( !Data.IsAdmin() )
		{
			root = _root;
			if ( root is not null ) Drop( root );
			return;
		}
		if ( root is null || !root.IsValid() )
		{
			if ( Panel is null ) return;
			MakeRoot();
			root = _root;
		}
		CheckReload( root );
		root = _root;
		CheckLocale( root );
		root = _root;
		Reread();
		Keys( root );
		if ( !root.Built )
		{
			// A part each frame, so no frame takes the whole build (an open shows what is ready)
			root.Prepare();
			return;
		}
		root.Frame();
		Prewarm( root );
	}

	void Drop( SuperuserMenuRoot root )
	{
		if ( root.IsValid() )
		{
			root.SetOpen( false );
			root.Delete( true );
		}
		_root = null;
		_prewarmDone = false;
		Log.Info( "Superuser menu: no admin access here (any more); the menu is gone" );
	}

	// Sections not opened yet, one at a time while the menu is closed and play has settled
	void Prewarm( SuperuserMenuRoot root )
	{
		if ( _prewarmDone || root.IsOpen || RealTime.Now - _startedAt < PrewarmAfterSeconds ) return;
		if ( RealTime.Now - _prewarmedAt < PrewarmSeconds ) return;
		_prewarmedAt = RealTime.Now;
		_prewarmDone = !root.Prewarm();
	}

	// The native host feed is constructed once per menu.
	void Feed()
	{
		var feed = _feed;
		if ( feed is null ) return;
		try
		{
			feed.Update( Data );
			if ( _remoteFeed is SuperuserMenuHostFeed remote && feed is SuperuserMenuHostFeed local )
			{
				foreach ( var message in local.Incoming ) remote.Incoming.Add( message );
				remote.Update( _remoteData );
			}
			if ( feed is SuperuserMenuHostFeed read )
			{
				if ( Data.Network.Look is SUNetLook look )
					foreach ( var message in read.Incoming )
						if ( SuperuserRemoteReply.Parse( message ) is JsonObject about ) look.Take( about );
				read.Incoming.Clear();
			}
		}
		catch ( System.Exception e )
		{
			_feed = null;
			Data.Forget();
			Log.Error( "Superuser menu: the data feed failed and was stopped: " + e.Message );
		}
	}

	void Reread()
	{
		if ( RealTime.Now - _readAt < RereadSeconds ) return;
		_readAt = RealTime.Now;
		_key = SuperuserMenuKey.Key();
		_freeze = SuperuserUiMemory.GetFlag( FreezeKey, false );
		_peek = SuperuserUiMemory.GetFlag( PeekKey, true );
	}

	// The menu key, Escape and Ctrl+K, as the game sees them (a focused text field keeps its keys)
	void Keys( SuperuserMenuRoot root )
	{
		if ( root.Shape is not null && root.Shape.Editing )
		{
			_held = false;
			_escapeWaiting = false;
			return;
		}
		if ( Input.Keyboard.Pressed( _key ) ) KeyDown( root );
		if ( _held && !Input.Keyboard.Down( _key ) ) KeyUp( root );
		// The press seen last frame backs out one level now, unless a control kept it for itself (SuperuserEscape): the
		// focused control's escape event runs after the game tick, so only the next frame knows
		if ( _escapeWaiting )
		{
			_escapeWaiting = false;
			if ( SuperuserEscape.TakenAt() < _escapeSeenAt ) root.Back();
		}
		if ( !root.IsOpen ) return;
		// Escape while the game has the keyboard: taken from the game at once (no pause menu); the one place it is handled
		if ( Input.EscapePressed )
		{
			Input.EscapePressed = false;
			_escapeSeenAt = RealTime.Now;
			_escapeWaiting = true;
		}
		if ( Input.Keyboard.Pressed( "k" ) && (Input.Keyboard.Down( "ctrl" ) || Input.Keyboard.Down( "lctrl" ) || Input.Keyboard.Down( "rctrl" )) )
			root.TogglePalette();
	}

	void KeyDown( SuperuserMenuRoot root )
	{
		_held = true;
		_downAt = RealTime.Now;
		if ( root.IsOpen )
		{
			_openedByPress = false;
			root.SetOpen( false );
			return;
		}
		_openedByPress = OpenNow();
	}

	// A held key peeked: the menu closes as the key comes up; a tap leaves it open
	void KeyUp( SuperuserMenuRoot root )
	{
		_held = false;
		var peeked = _openedByPress && RealTime.Now - _downAt >= PeekSeconds;
		_openedByPress = false;
		if ( peeked && _peek && root.IsOpen ) root.SetOpen( false );
	}

	/// <summary>
	/// While open: no mouse look (the cursor is the menu's), and no movement when the admin froze it. Called at the start
	/// of each scene tick (<see cref="SuperuserMenuBoot"/>), before the player's controller reads the input.
	/// </summary>
	public void Steer()
	{
		if ( !IsOpen ) return;
		// Release the chat bind before Enter can submit a form and remove its focus this frame.
		if ( Input.Keyboard.Pressed( "enter" ) || Input.Keyboard.Pressed( "pad_enter" ) ) Input.ReleaseAction( "chat" );
		if ( SBPreview.Capture( _root ) ) return;
		if ( _root.Shape is not null && _root.Shape.Capture() ) return;
		Input.AnalogLook = Angles.Zero;
		if ( !_freeze ) return;
		Input.AnalogMove = Vector3.Zero;
		Input.Clear( "jump" );
		Input.Clear( "duck" );
		Input.Clear( "run" );
	}
}
