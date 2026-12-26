/// <summary>
/// The admin menu's root panel (it covers the screen): one centred main window with the SUPERUSER mark top-left, the
/// section rail on its left, the current section beside it and a quiet integrated status strip along the bottom, plus
/// any sections popped out into their own windows. Built in steps on an admin's machine (<see cref="Prepare"/>), never
/// for anyone else. Open, it takes the mouse (the cursor shows) and the game keeps the keyboard; closed, unpinned
/// windows leave the panel tree (nothing costs a frame) and pinned ones stay on screen, ignoring the mouse. Remembers
/// the section, the popped-out windows and the windows' places (<see cref="SuperuserUiMemory"/>, <see cref="SuperuserWindow"/>).
/// </summary>
public sealed class SuperuserMenuRoot : Sandbox.UI.Panel
{
	// Rooted paths can reuse the installed Workshop copy's cached sheet instead of this project's rules.
	const string StyleSheetPath = "Code/UI/Menu/SuperuserMenu.scss";
	const string MainPlace = "superuser/windows/menu.json";
	const string SectionKey = "menu/section";
	const string PoppedKey = "menu/popped";
	const string ReduceMotionKey = "menu/reduce-motion";
	// Include the built-in sections as well as tools registered by the 128 module catalogue.
	const int MostSlots = 256;
	const int MostPending = 16;
	const int MostAdopted = 8;
	const int MostLayers = 16;
	// Panels looked through for a focused text field on a key press (a full menu has some 2000)
	const int MostPanelsSearched = 4096;
	// A turn of the mouse wheel moves lists this share of the engine's own step (the owner found the full step too far)
	const float WheelShare = 0.7f;
	const int MostWheelDepth = 32;
	const int MostWheelChildren = 512;

	List<SuperuserMenuSlot> _slots = new List<SuperuserMenuSlot>();
	List<int> _pending = new List<int>();
	List<SuperuserWindow> _adopted = new List<SuperuserWindow>();
	List<string> _done = new List<string>();
	SuperuserWindow _main;
	bool _closingMain;
	bool _focusRail;
	SuperuserMenuRail _rail;
	Sandbox.UI.Panel _area;
	Sandbox.UI.Panel _away;
	Sandbox.UI.Panel _preparing;
	SuperuserIconButton _popOut;
	string _current = "";
	int _dataVersion = -1;
	int _viewVersion = -1;
	// A do-nothing callback made with the frame: a script reload makes every callback made before it throw, this one too
	System.Action _canary;

	/// <summary>What the menu shows (<see cref="SuperuserMenu.Data"/>, set before the first frame; never null).</summary>
	public SuperuserMenuData Data { get; set; } = new SuperuserMenuData();

	/// <summary>The data of the server this player is on: <see cref="Data"/> itself unless this menu shows another one.</summary>
	public SuperuserMenuData Local { get; set; }

	/// <summary>Shows another linked server's menu by its id, or "" for this server's.</summary>
	public System.Action<string> ShowServer { get; set; }

	/// <summary>When the live server list was last asked for (<see cref="SUNetAsk"/>).</summary>
	public float ListAskedAt { get; set; } = -100f;

	bool IsRemote => Data.Remote is not null;
	SUNetRemoteState _state;

	/// <summary>Whether the frame was built (an admin's machine prepares it in steps; opening finishes it).</summary>
	public bool Built { get; private set; }

	// The next preparation step (0: nothing made yet), the time the steps took in all and each
	int _step;
	double _preparedMs;
	string _stepTimes = "";

	/// <summary>Whether the menu is open (the main window shown, the mouse taken).</summary>
	public bool IsOpen { get; private set; }

	/// <summary>The section in the main window ("" before it is built).</summary>
	public string Current => _current;

	public SuperuserMenuRail Rail => _rail;

	// The shape overlay is a sibling so the whole menu can be hidden without unmounting the owning form.
	public SBShapeEditor Shape { get; set; }

	public override void OnDeleted()
	{
		if ( Shape is not null ) Shape.Stop();
		base.OnDeleted();
	}

	public SuperuserMenuRoot()
	{
		SuperuserUiRoot.Prepare( this );
		StyleSheet.Load( StyleSheetPath );
		AddClass( "superuser-menu" );
		// Escape has one owner: SuperuserMenu reads the game's EscapePressed and calls Back
		_canary = () => { };
	}

	/// <summary>
	/// False once a script reload has made the callbacks of this tree stale (clicks would throw "The script closure is
	/// no longer current"): the owner then makes the menu again. Cheap; ask about once a second.
	/// </summary>
	public bool CallbacksCurrent() => SuperuserUiSystem.CurrentCallback( _canary );

	/// <summary>
	/// While a panel in the menu has the keyboard (a dropdown's list, a context menu, a modal) the game sees no keys, so
	/// the menu key (closes) and Ctrl+K (the palette) come here instead. Text fields and the menu-key field keep theirs.
	/// </summary>
	public override void OnButtonEvent( Sandbox.UI.ButtonEvent e )
	{
		// The button first: every click bubbles here too.
		var button = e.Pressed && IsOpen ? SuperuserMenuKey.Normalize( e.Button ) : "";
		var menuKey = button != "" && button == SuperuserMenuKey.Key();
		var palette = button == "k" && e.HasCtrl;
		if ( button == "/" && !e.HasCtrl && !e.HasAlt && !e.HasShift && SearchShortcut( true ) )
		{
			e.StopPropagation = true;
			return;
		}
		if ( (!menuKey && !palette) || (TextHasKeys() && !(palette && _rail is not null && _rail.Searching)) )
		{
			base.OnButtonEvent( e );
			return;
		}
		if ( menuKey )
		{
			e.StopPropagation = true;
			SetOpen( false );
			return;
		}
		e.StopPropagation = true;
		TogglePalette();
	}

	// The game key and the UI event share this dispatch. Focus next frame, after the slash character.
	public bool SearchShortcut( bool queue )
	{
		if ( Shape is not null && Shape.Editing ) return false;
		if ( LogSearch( queue ) ) return true;
		if ( !IsOpen || _rail is null || _main.IsMinimised || _main.Parent != this || SuperuserMenuKey.Key() == "/" ) return false;
		if ( SuperuserLayer.AnyOpen( this ) || TextHasKeys() ) return false;
		if ( queue ) _focusRail = true;
		return true;
	}

	// Slash belongs to Logs only when it occupies the front window.
	public bool LogSearch( bool queue )
	{
		if ( !IsOpen || SuperuserMenuKey.Key() == "/" || SuperuserLayer.AnyOpen( this ) ) return false;
		var slot = Find( "logs" );
		if ( slot is null || !slot.Showing || !slot.Allowed || slot.Broken || slot.Section is not SuperuserLogsSection logs ) return false;
		var target = slot.PoppedOut ? slot.Window : _main;
		for ( int i = ChildrenCount - 1; i >= 0; i-- )
		{
			var window = GetChild( i, false ) as SuperuserWindow;
			if ( window is null || window.IsMinimised || window.HasClass( "hidden" ) ) continue;
			if ( window != target || TextHasKeys() ) return false;
			if ( queue ) logs.QueueSearch();
			return true;
		}
		return false;
	}

	// Whether a text field (or the menu-key field) under the menu has the keyboard: it keeps its keys
	bool TextHasKeys()
	{
		var seen = 0;
		foreach ( var panel in Descendants )
		{
			if ( ++seen > MostPanelsSearched ) return false;
			if ( panel.HasFocus && (panel is Sandbox.UI.TextEntry || panel is SuperuserMenuKeyField) ) return true;
		}
		return false;
	}

	/// <summary>
	/// Builds the frame one step a frame (an admin's machine calls it every frame until <see cref="Built"/>): each
	/// script type's first use is compiled on the spot, so the whole frame at once costs a long frame (some 300 ms the
	/// first time); in steps, each frame takes a part and the first open only shows what is ready.
	/// </summary>
	public void Prepare()
	{
		if ( Built ) return;
		var started = System.DateTime.UtcNow.Ticks;
		Step();
		var ms = (System.DateTime.UtcNow.Ticks - started) / 10000.0;
		_preparedMs += ms;
		_stepTimes += (_stepTimes == "" ? "" : " ") + StepName( _step - 1 ) + "=" + ms.ToString( "0" );
		if ( Built ) Log.Info( "Superuser menu: prepared in " + _preparedMs.ToString( "0" ) + " ms (steps " + _stepTimes + " ms)" );
	}

	// Opened before it was ready: only the steps up to the main window run now (the rest go on one a frame)
	void BuildWindow()
	{
		for ( int i = 0; i < 4 && _main is null; i++ ) Prepare();
	}

	// The frame in steps: the sections found; the main window; what it holds; the rail; the remembered section; then
	// the remembered popped-out windows (one a step). Every other section is built on its first showing or by Prewarm
	void Step()
	{
		var step = _step++;
		if ( step == 0 )
		{
			SetClass( "reduce-motion", SuperuserUiMemory.GetFlag( ReduceMotionKey, false ) );
			_slots = SuperuserMenuDiscovery.Sections( MostSlots );
			return;
		}
		if ( step == 1 )
		{
			// The window alone: its type's first use is the longest part (some 80 ms cold). Its least size leaves a
			// section room for a list beside its details, even with the 220px rail.
			_main = AddChild( new SuperuserWindow( "Superuser", MainPlace, 820f, 544f, 1120f, 728f, true ) );
			_main.SetMenuOpen( IsOpen );
			return;
		}
		if ( step == 2 )
		{
			BuildMain();
			return;
		}
		if ( step == 3 )
		{
			SyncPages( true );
			RefreshAllowed();
			return;
		}
		if ( step == 4 )
		{
			var wanted = IsRemote ? "home" : SuperuserUiMemory.Get( SectionKey, "home" );
			Show( Allowed( wanted ) ? wanted : FirstInMain() );
			return;
		}
		var popped = IsRemote ? new string[0] : SuperuserUiMemory.Get( PoppedKey, "" ).Split( ',' );
		var index = step - 5;
		if ( index < popped.Length && index < MostSlots )
		{
			if ( popped[index] != "" ) PopOut( popped[index] );
			return;
		}
		Built = true;
	}

	static string StepName( int step )
	{
		if ( step == 0 ) return "sections";
		if ( step == 1 ) return "window";
		if ( step == 2 ) return "frame";
		if ( step == 3 ) return "rail";
		if ( step == 4 ) return "section";
		return "popped";
	}

	/// <summary>
	/// Builds the next section nobody has opened yet (an idle moment with the menu closed), so its first showing is
	/// quick; logs its name and time. False when every section the admin may see is built.
	/// </summary>
	public bool Prewarm()
	{
		for ( int i = 0; i < _slots.Count; i++ )
		{
			var slot = _slots[i];
			if ( !slot.Allowed || slot.Body is not null || slot.Broken || slot.Section is SBPageSection ) continue;
			var started = System.DateTime.UtcNow.Ticks;
			SuperuserMenuDiscovery.Ensure( slot );
			Log.Info( "Superuser menu: prewarmed " + slot.Id + " in " + ((System.DateTime.UtcNow.Ticks - started) / 10000.0).ToString( "0" ) + " ms" );
			return true;
		}
		return false;
	}

	/// <summary>
	/// A throwaway build that only compiles: the frame (sections, window, its contents, the rail) and every section the
	/// data allows, without showing one, popping one out or remembering anything.
	/// </summary>
	public void Warm()
	{
		for ( int i = 0; i < 4 && _step < 4; i++ ) Step();
		for ( int i = 0; i < MostSlots && Prewarm(); i++ )
		{
		}
	}

	// The title bar names the current tool even when it isn't one of the rail's favourites.
	void BuildMain()
	{
		_main.AddClass( "menu-main" );
		_main.Body.AddClass( "flush" );
		System.Action close = () => { SetOpen( false ); };
		_main.AddClose( close );
		// The mark sits before the wordmark (the window's title) on its title bar
		var bar = _main.Tools.Parent;
		var mark = SuperuserIcons.Add( bar, "superuser-mark" );
		mark.AddClass( "brand-mark" );
		bar.SetChildIndex( mark, 1 );
		bar.SetChildIndex( bar.AddChild( new SUNetSwitcher( this ) ), 4 );
		if ( IsRemote )
		{
			_main.AddClass( "remote" );
			_main.Body.AddChild( new SUNetBanner( this ) );
		}
		System.Action popOut = () => { PopOut( _current ); };
		_popOut = _main.Tools.AddChild( new SuperuserIconButton( "pop-out", SuperuserLocale.Text( "Pop out: this section in its own window" ), "", popOut ) );
		_popOut.SetClass( "hidden", IsRemote );
		var row = _main.Body.AddChild<Sandbox.UI.Panel>( "menu-row" );
		_main.Body.AddChild( new SUNetOrdersBar( this ) );
		System.Action<string> pick = id => { Go( id, "" ); };
		_rail = row.AddChild( new SuperuserMenuRail( pick ) );
		_area = row.AddChild<Sandbox.UI.Panel>( "menu-area" );
		// Opened before the section was ready: said quietly until it shows
		_preparing = _area.AddChild<Sandbox.UI.Panel>( "menu-state" );
		_preparing.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Preparing" ) ) ).AddClass( "menu-state-text" );
	}


	/// <summary>Puts this menu away with everything in it while another server's is shown, or brings it back.</summary>
	public void Suspend( bool away )
	{
		if ( away ) SetOpen( false );
		SetClass( "hidden", away );
		for ( int i = 0; i < _slots.Count; i++ )
			if ( _slots[i].PoppedOut ) _slots[i].Window.SetAside( away );
		foreach ( var window in _adopted )
			if ( window.IsValid() ) window.SetAside( away );
	}

	/// <summary>Opens or closes the menu: every window hears it; closing writes what was remembered.</summary>
	public void SetOpen( bool open )
	{
		if ( open && !Built ) BuildWindow();
		if ( IsOpen == open ) return;
		if ( !open && Shape is not null ) Shape.Stop();
		IsOpen = open;
		SetClass( "open", open );
		// A field that has the keyboard lets go before its window leaves the tree: the engine keeps a detached focus, and
		// the game would get no keys (a peek released with the cursor in a field)
		if ( !open )
		{
			_focusRail = false;
			if ( _rail is not null ) _rail.ClearSearch();
			SuperuserMenuSections.ReleaseKeys( this );
		}
		// The menu opening takes the screen: a command bar left open would cover its window
		else SuperuserCommandBar.CloseIn( Game.ActiveScene );
		// Open, the root takes the mouse (the cursor shows, a click beside the windows doesn't reach the game); set here
		// rather than in the stylesheet so the cursor never depends on a stylesheet having loaded
		Style.PointerEvents = open ? Sandbox.UI.PointerEvents.All : Sandbox.UI.PointerEvents.None;
		// Every popup closes with the menu: a layer left behind would hold the mouse over the game
		for ( int i = 0; !open && i < MostLayers && SuperuserLayer.CloseTop( this ); i++ )
		{
		}
		if ( _main is not null )
		{
			// The cached window is detached, never deleted, so it doesn't get a native :outro.
			// Release input now and leave just the picture until its opacity reaches zero.
			_main.SetClass( "menu-resuming", open && _closingMain );
			_closingMain = !open && _main.Parent == this && !_main.IsPinned && !_main.HasClass( "placing" );
			_main.SetClass( "menu-leaving", _closingMain );
			if ( !_closingMain ) _main.SetMenuOpen( open );
		}
		for ( int i = 0; i < _slots.Count; i++ )
			if ( _slots[i].PoppedOut ) _slots[i].Window.SetMenuOpen( open );
		for ( int i = _adopted.Count - 1; i >= 0; i-- )
		{
			if ( _adopted[i].IsValid() ) _adopted[i].SetMenuOpen( open );
			else _adopted.RemoveAt( i );
		}
		if ( !open )
		{
			SuperuserUiMemory.Flush( true );
			Data.Closed();
		}
	}

	/// <summary>
	/// Takes in a window a section opened of its own (a player's profile): it goes on the menu's root and hears the menu
	/// open and close like a popped-out section (pinned it stays, unpinned it leaves the tree while closed). At most 8:
	/// the oldest is let go (deleted) for a ninth. Delete it to close it.
	/// </summary>
	public void Adopt( SuperuserWindow window )
	{
		if ( window is null ) return;
		for ( int i = _adopted.Count - 1; i >= 0; i-- )
			if ( !_adopted[i].IsValid() ) _adopted.RemoveAt( i );
		if ( _adopted.Count >= MostAdopted )
		{
			_adopted[0].Delete( true );
			_adopted.RemoveAt( 0 );
		}
		_adopted.Add( window );
		AddChild( window );
		window.SetMenuOpen( IsOpen );
	}

	/// <summary>Once a frame (the menu's component): sections on screen update, answers to requests show, the rail follows the data.</summary>
	public void Frame()
	{
		if ( !Built ) return;
		if ( _closingMain && _main.Opacity <= 0f )
		{
			_closingMain = false;
			_main.SetMenuOpen( false );
		}
		var version = Data.Version();
		if ( version != _dataVersion )
		{
			_dataVersion = version;
			if ( _viewVersion != Data.ViewVersion ) SyncPages( false );
			RefreshAllowed();
		}
		if ( IsRemote ) FrameRemote();
		for ( int i = 0; i < _slots.Count; i++ ) FrameSlot( _slots[i] );
		if ( _focusRail )
		{
			_focusRail = false;
			if ( SearchShortcut( false ) && !LogSearch( false ) ) _rail.FocusSearch();
		}
		if ( IsOpen && Input.Keyboard.Pressed( "/" ) && !Input.Keyboard.Down( "ctrl" ) && !Input.Keyboard.Down( "rctrl" )
			&& !Input.Keyboard.Down( "alt" ) && !Input.Keyboard.Down( "ralt" ) && !Input.Keyboard.Down( "shift" ) && !Input.Keyboard.Down( "rshift" ) )
			SearchShortcut( true );
		Answers();
		SlowWheel();
		SuperuserUiMemory.Flush( false );
	}

	// What the other server sends follows the open section. Until it answers, one panel says what is going on
	void FrameRemote()
	{
		var remote = Data.Remote;
		if ( IsOpen ) remote.Sections = _current == "" ? "home" : _current == "ranks" || _current == "modules" ? _current + ",settings" : _current;
		var waiting = !Data.IsAdmin();
		if ( waiting && _state is null ) _state = _area.AddChild( new SUNetRemoteState( this ) );
		if ( _state is null ) return;
		var shown = Find( _current );
		if ( shown is not null && shown.Body is not null ) shown.Body.SetClass( "hidden", waiting && shown.Id != "network" );
		_state.SetClass( "hidden", !waiting || _current == "network" );
	}

	// The list under the pointer that the wheel is moving, and how fast it moved a frame ago
	Sandbox.UI.Panel _wheelPanel;
	float _wheelSpeed;

	// The engine's wheel step can't be set, and the lists are plain panels, so the push a turn of the wheel gives the
	// list under the pointer is cut down right after it lands. Only the pointer's own branch of the tree is walked.
	// A push shows as speed that grew or turned round: left alone, a list's speed only ever falls
	void SlowWheel()
	{
		Sandbox.UI.Panel at = this;
		Sandbox.UI.Panel moving = null;
		for ( int depth = 0; depth < MostWheelDepth && at is not null; depth++ )
		{
			Sandbox.UI.Panel next = null;
			var seen = 0;
			foreach ( var child in at.Children )
			{
				if ( ++seen > MostWheelChildren ) break;
				if ( !child.HasHovered ) continue;
				next = child;
				break;
			}

			if ( next is null ) break;
			if ( next.ScrollVelocity.y != 0f || next == _wheelPanel ) moving = next;
			at = next;
		}

		if ( moving is null )
		{
			_wheelPanel = null;
			_wheelSpeed = 0f;
			return;
		}

		var before = moving == _wheelPanel ? _wheelSpeed : 0f;
		var speed = moving.ScrollVelocity.y;
		if ( speed != 0f && (before == 0f || Math.Abs( speed ) > Math.Abs( before ) || speed * before < 0f) )
		{
			speed = before + (speed - before) * WheelShare;
			moving.ScrollVelocity = new Vector2( moving.ScrollVelocity.x, speed );
		}

		_wheelPanel = moving;
		_wheelSpeed = speed;
	}

	// A section is on screen while the menu is open and it is the main window's or popped out, and while it is
	// pinned with the menu closed: it hears Shown/Hidden on each change and Update every frame on screen
	void FrameSlot( SuperuserMenuSlot slot )
	{
		var popped = slot.PoppedOut;
		if ( popped && slot.PlaceWanted ) PlaceBeside( slot );
		var window = popped ? slot.Window : _main;
		var onScreen = slot.Body is not null && (IsOpen ? popped || slot.Id == _current : popped && slot.Window.IsPinned);
		if ( onScreen && !window.IsMinimised )
		{
			// Respond to the actual host window, including docking and maximizing, not the monitor size.
			var size = slot.Body.Box.Rect.Size * slot.Body.ScaleFromScreen;
			if ( size.x > 0f && size.y > 0f )
			{
				// Measure before padding, which itself changes in compact mode. Reserve room for fixed table actions.
				var table = slot.Id == "logs" || slot.Id == "commands" || slot.Id == "bans" || slot.Id == "reports" || slot.Id == "players";
				slot.Body.SetClass( "compact", size.x < (table ? 860f : 740f) );
				if ( slot.Id == "modules" ) slot.Body.SetClass( "wide", size.x >= 1200f );
				slot.Body.SetClass( "short", size.y < 480f );
			}
		}
		if ( onScreen != slot.Showing )
		{
			slot.Showing = onScreen;
			if ( onScreen ) SuperuserMenuDiscovery.Call( slot, "shown" );
			else SuperuserMenuDiscovery.Call( slot, "hidden" );
		}
		if ( onScreen ) SuperuserMenuDiscovery.Call( slot, "update" );
	}

	/// <summary>Shows <paramref name="id"/> and in it <paramref name="key"/> (its window brought to the front when popped out).</summary>
	public void Go( string id, string key )
	{
		var slot = Find( id );
		if ( slot is null || !slot.Allowed ) return;
		_rail.ClearSearch();
		Show( id );
		if ( (key ?? "") != "" ) SuperuserMenuDiscovery.Open( slot, key );
	}

	// The main window shows the section; a popped-out one comes to the front instead
	void Show( string id )
	{
		var slot = Find( id );
		if ( slot is null )
		{
			// Nothing to show (nothing allowed any more): the current section leaves the window
			var shown = Find( _current );
			if ( shown is not null && !shown.PoppedOut && shown.Body is not null ) shown.Body.Parent = null;
			_current = "";
			_main.SetChip( "", false, "" );
			_popOut.SetEnabled( false, "" );
			return;
		}
		if ( _preparing is not null )
		{
			_preparing.Delete( true );
			_preparing = null;
		}
		if ( slot.PoppedOut )
		{
			if ( slot.Window.IsMinimised ) slot.Window.ToggleMinimised();
			Front( slot.Window );
			return;
		}
		var old = Find( _current );
		if ( old is not null && old.Id != id && !old.PoppedOut && old.Body is not null ) old.Body.Parent = null;
		_current = id;
		_main.SetChip( slot.Section.Title(), false, "" );
		if ( _away is not null ) _away.Parent = null;
		if ( !SuperuserMenuDiscovery.Ensure( slot ) ) return;
		if ( slot.Body.Parent is null ) slot.Body.Parent = _area;
		SuperuserMotion.FadeIn( slot.Body );
		_rail.Mark( _current, _slots );
		_popOut.SetEnabled( true, "" );
		if ( !IsRemote ) SuperuserUiMemory.Set( SectionKey, id );
	}

	/// <summary>Moves section <paramref name="id"/> into its own window (its panel moves, nothing is rebuilt); its place, size and pin are remembered.</summary>
	public void PopOut( string id )
	{
		var slot = Find( id );
		if ( IsRemote || slot is null || slot.PoppedOut || !slot.Allowed || !SuperuserMenuDiscovery.Ensure( slot ) ) return;
		var section = slot.Section;
		var place = "superuser/windows/" + id + ".json";
		slot.PlaceWanted = !FileSystem.Data.FileExists( place );
		var window = new SuperuserWindow( slot.Section.Title(), place, 590f, 410f, section.PopWidth(), section.PopHeight(), true );
		window.AddClass( "menu-popped" );
		window.AddClass( "menu-window-" + id );
		window.Body.AddClass( "flush" );
		AddChild( window );
		System.Action close = () => { BringBack( id ); };
		window.AddClose( close );
		window.SetMenuOpen( IsOpen );
		slot.Window = window;
		slot.Body.Parent = window.Body;
		SuperuserMotion.FadeIn( slot.Body );
		if ( id == _current ) ShowAway( slot );
		_rail.Mark( _current, _slots );
		RememberPopped();
	}

	// A window popped out for the first time opens offset from the main window (not hiding it), once it has a place
	void PlaceBeside( SuperuserMenuSlot slot )
	{
		var window = slot.Window;
		if ( window.HasClass( "placing" ) || _main is null || _main.HasClass( "placing" ) ) return;
		slot.PlaceWanted = false;
		var main = _main.Frame;
		window.MoveTo( main.Left + main.Width * 0.5f, main.Top + 48f );
	}

	/// <summary>Closes section <paramref name="id"/>'s own window (it unpins) and shows the section in the main window again.</summary>
	public void BringBack( string id )
	{
		var slot = Find( id );
		if ( slot is null || !slot.PoppedOut ) return;
		var window = slot.Window;
		window.SetPinned( false );
		slot.Body.Parent = null;
		slot.Window = null;
		window.Delete( true );
		RememberPopped();
		if ( IsOpen && slot.Allowed ) Show( id );
		else if ( _current == id ) Show( FirstInMain() );
		_rail.Mark( _current, _slots );
	}

	// The main window's section went into its own window: the main window says so, with a way to bring it back
	void ShowAway( SuperuserMenuSlot slot )
	{
		if ( _away is null )
		{
			_away = new Sandbox.UI.Panel();
			_away.AddClass( "menu-away" );
		}
		_away.DeleteChildren( true );
		_away.AddChild( new Sandbox.UI.Label( SuperuserLocale.Format( "{0} is in its own window.", slot.Section.Title(), null, null ) ) ).AddClass( "menu-away-text" );
		var id = slot.Id;
		var actions = _away.AddChild<Sandbox.UI.Panel>( "menu-away-actions" );
		System.Action front = () => { Go( id, "" ); };
		actions.AddChild( new SuperuserButton( SuperuserLocale.Text( "Show it" ), "secondary", front ) );
		System.Action back = () => { BringBack( id ); };
		actions.AddChild( new SuperuserButton( SuperuserLocale.Text( "Bring it back here" ), "ghost", back ) );
		_away.Parent = _area;
		_popOut.SetEnabled( false, SuperuserLocale.Text( "This section is already in its own window." ) );
	}

	void RememberPopped()
	{
		var text = "";
		for ( int i = 0; i < _slots.Count; i++ )
			if ( _slots[i].PoppedOut ) text += (text == "" ? "" : ",") + _slots[i].Id;
		SuperuserUiMemory.Set( PoppedKey, text );
	}

	/// <summary>
	/// Escape, one level at a time: the top popup, else the front section's own level (a detail, a search), else the
	/// menu closes.
	/// </summary>
	public void Back()
	{
		if ( !IsOpen ) return;
		if ( SuperuserLayer.CloseTop( this ) ) return;
		if ( _rail is not null && _rail.ClearSearch() ) return;
		// The last window draws on top. Its own close action knows how to handle unsaved work.
		for ( int i = ChildrenCount - 1; i >= 0; i-- )
		{
			var window = GetChild( i, false ) as SuperuserWindow;
			if ( window is null || window.IsMinimised || window.HasClass( "hidden" ) ) continue;
			if ( _adopted.Contains( window ) )
			{
				if ( window.RequestClose() ) return;
				continue;
			}
			var slot = window == _main ? Find( _current ) : null;
			if ( window != _main )
			{
				for ( int s = 0; s < _slots.Count; s++ )
					if ( _slots[s].Window == window ) { slot = _slots[s]; break; }
			}
			if ( slot is not null && slot.Showing && (!slot.PoppedOut || slot.Window == window) && SuperuserMenuDiscovery.Back( slot ) ) return;
			break;
		}
		SetOpen( false );
	}

	// A popped-out window is out of the tree while the menu is closed (unless pinned): nothing to bring forward then
	void Front( Sandbox.UI.Panel window )
	{
		if ( window is null || window.Parent is null ) return;
		SetChildIndex( window, ChildrenCount - 1 );
	}

	/// <summary>Opens the command palette (Ctrl+K), or closes it when it is open.</summary>
	public void TogglePalette()
	{
		if ( !IsOpen ) return;
		if ( SuperuserMenuPalette.CloseOpen( this ) ) return;
		SuperuserMenuPalette.Open( this );
	}

	/// <summary>Asks the host to run <paramref name="commandLine"/> (the palette), reporting the outcome in the status strip.</summary>
	public int Run( string commandLine )
	{
		if ( SuperuserMenuCommand.TryRun( commandLine, Data, this ) ) return 0;
		if ( SuperuserLocale.IsEnabled() && SuperuserLocalizationCommand.TryRun( commandLine, Data, this ) ) return 0;
		return Change( commandLine, "", "" );
	}

	/// <summary>
	/// Asks the host to run <paramref name="commandLine"/> and reports the outcome quietly in the menu's integrated
	/// status strip (<paramref name="doneText"/> or the host's answer, or the refusal on failure). Returns the request
	/// id (0 when nothing was sent).
	/// </summary>
	public int Change( string commandLine, string doneText, string undoLines )
	{
		var request = Data.Run( commandLine );
		if ( request == 0 )
		{
			SuperuserToasts.Show( this, SuperuserLocale.Text( "That command is empty or too long." ), "error", "", null );
			return 0;
		}
		if ( _pending.Count >= MostPending )
		{
			_pending.RemoveAt( 0 );
			_done.RemoveAt( 0 );
		}
		_pending.Add( request );
		_done.Add( doneText ?? "" );
		return request;
	}

	void Answers()
	{
		for ( int i = _pending.Count - 1; i >= 0; i-- )
		{
			var result = Data.Result( _pending[i] );
			if ( result is not null && result.State == "pending" ) continue;
			var done = _done[i];
			_pending.RemoveAt( i );
			_done.RemoveAt( i );
			if ( result is null ) continue;
			Answered( result, done );
		}
	}

	void Answered( SuperuserMenuResult result, string done )
	{
		var succeeded = result.OnSuccess;
		result.OnSuccess = null;
		if ( result.State != "ok" )
		{
			SuperuserToasts.Show( this, result.Text != "" ? result.Text : SuperuserLocale.Text( "The server refused it." ), "error", "", null );
			return;
		}
		if ( succeeded is not null ) succeeded();
		if ( IsOpen && done == "" && SuperuserCommandBrowser.Show( this, Data, result ) is not null ) return;
		var text = done != "" ? done : result.Feedback;
		if ( text != "" ) SuperuserToasts.Show( this, text, "ok", "", null );
	}

	/// <summary>Turns reduced motion on or off for the whole menu; kept.</summary>
	public void SetReduceMotion( bool on )
	{
		SetClass( "reduce-motion", on );
		SuperuserUiMemory.SetFlag( ReduceMotionKey, on );
	}

	// Preserve the user's windows and inputs when only another module or a player's grants changed.
	void SyncPages( bool initial )
	{
		_viewVersion = Data.ViewVersion;
		var pending = new Dictionary<string, SBViewWire>();
		foreach ( var view in (IsRemote ? Local : Data).Views )
			if ( view.Page ) pending[view.Id] = view;
		var changed = initial;
		for ( int i = _slots.Count - 1; i >= 0; i-- )
		{
			var slot = _slots[i];
			if ( slot.Section is not SBPageSection section ) continue;
			if ( pending.ContainsKey( slot.Id ) )
			{
				var next = pending[slot.Id];
				pending.Remove( slot.Id );
				var renamed = section.Replace( next );
				if ( slot.Broken && section.Reload )
				{
					slot.Broken = false;
					slot.Showing = false;
					if ( slot.Body is not null ) slot.Body.DeleteChildren( true );
				}
				if ( !renamed ) continue;
				if ( slot.PoppedOut ) slot.Window.Title = section.Title();
				if ( _current == slot.Id ) _main.SetChip( section.Title(), false, "" );
			}
			else
			{
				slot.Allowed = false;
				section.Hidden();
				if ( slot.PoppedOut ) BringBack( slot.Id );
				if ( slot.Body is not null ) slot.Body.Delete( true );
				_slots.RemoveAt( i );
			}
			changed = true;
		}
		foreach ( var id in pending.Keys )
		{
			if ( _slots.Count >= MostSlots ) break;
			var section = new SBPageSection( pending[id] );
			_slots.Add( new SuperuserMenuSlot( section, id, section.Order() ) );
			changed = true;
		}
		if ( !changed ) return;
		_rail.Fill( _slots );
		if ( !initial ) _rail.Mark( _current, _slots );
		if ( _current != "" && Find( _current ) is null ) Show( FirstInMain() );
	}

	// Which sections the admin may see now; the main window leaves one that was taken away
	void RefreshAllowed()
	{
		var changed = false;
		for ( int i = 0; i < _slots.Count; i++ )
		{
			// The network is this server's, whatever server is shown
			var allowed = SuperuserMenuDiscovery.Allowed( _slots[i], _slots[i].Id == "network" && Local is not null ? Local : Data );
			var unavailable = IsRemote && !SUNetRemoteRules.Section( _slots[i].Id ) && SuperuserMenuDiscovery.Allowed( _slots[i], Local ) ? SUNetRemoteRules.NotRemote : "";
			if ( allowed == _slots[i].Allowed && unavailable == _slots[i].Unavailable ) continue;
			_slots[i].Unavailable = unavailable;
			_slots[i].Allowed = allowed;
			changed = true;
			if ( !allowed && _slots[i].PoppedOut ) BringBack( _slots[i].Id );
		}
		if ( !changed ) return;
		_rail.Mark( _current, _slots );
		if ( _current != "" && !Allowed( _current ) ) Show( FirstInMain() );
	}

	public bool Allowed( string id )
	{
		var slot = Find( id );
		return slot is not null && slot.Allowed;
	}

	// The first section the admin may see that isn't in its own window
	string FirstInMain()
	{
		for ( int i = 0; i < _slots.Count; i++ )
			if ( _slots[i].Allowed && !_slots[i].PoppedOut ) return _slots[i].Id;
		return "";
	}

	/// <summary>The sections, in rail order (the menu's own list: read it, never change it).</summary>
	public List<SuperuserMenuSlot> Slots => _slots;

	SuperuserMenuSlot Find( string id )
	{
		for ( int i = 0; i < _slots.Count; i++ )
			if ( _slots[i].Id == id ) return _slots[i];
		return null;
	}
}
