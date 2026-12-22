/// <summary>Only our own rows and tabs are removed. Sandbox builds its menu bar once; refresh installed modules in-place.</summary>
public sealed class SBMenuSandbox
{
	SBMenuService _service;
	int _revision = -1;
	List<Sandbox.UI.Menu> _headings = new List<Sandbox.UI.Menu>();
	List<Sandbox.UI.Menu> _options = new List<Sandbox.UI.Menu>();
	List<Sandbox.UI.Menu> _context = new List<Sandbox.UI.Menu>();
	Sandbox.UI.Menu _popup;
	Sandbox.UI.TabPanel _tabs;
	List<Sandbox.UI.Tab> _pages = new List<Sandbox.UI.Tab>();
	List<SBMenuChoice> _entries = new List<SBMenuChoice>();
	bool _suspended;
	bool _barBuilt;
	double _platesAt;

	public HudElement Hidden()
	{
		if ( _service is null || !_service.Hub.IsValid() || _service.Hub.Gui.Suspended ) return HudElement.None;
		var gui = _service.Hub.Gui;
		var mask = HudElement.None;
		if ( gui.Replaces( "vitals" ) ) mask |= HudElement.Vitals;
		if ( gui.Replaces( "ammo" ) ) mask |= HudElement.Ammo;
		if ( gui.Replaces( "inventory" ) ) mask |= HudElement.Inventory;
		if ( gui.Replaces( "killfeed" ) ) mask |= HudElement.KillFeed;
		if ( gui.Replaces( "scoreboard" ) ) mask |= HudElement.Scoreboard;
		if ( gui.Replaces( "toolinfo" ) ) mask |= HudElement.ToolInfo;
		if ( gui.Replaces( "nameplates" ) ) mask |= HudElement.Nameplates;
		if ( gui.Replaces( "ownerlabel" ) ) mask |= HudElement.OwnerLabel;
		if ( gui.Replaces( "notices" ) ) mask |= HudElement.Notices;
		if ( gui.Replaces( "pickups" ) ) mask |= HudElement.Pickups;
		if ( gui.Replaces( "hints" ) ) mask |= HudElement.InteractionHints;
		return mask;
	}

	public void Draw( Scene scene )
	{
		if ( _service is null || !_service.Hub.IsValid() ) return;
		var missing = SBHudVisibility.Apply( scene, Hidden() );
		if ( missing == HudElement.None ) return;
		if ( (missing & HudElement.Ammo) != HudElement.None ) _service.Panels.Missing( "ammo" );
		if ( (missing & HudElement.Vitals) != HudElement.None ) _service.Panels.Missing( "vitals" );
		if ( (missing & HudElement.Inventory) != HudElement.None ) _service.Panels.Missing( "inventory" );
		if ( (missing & HudElement.InteractionHints) != HudElement.None ) _service.Panels.Missing( "hints" );
	}

	public static GameObject Prop( GameObject target )
	{
		if ( !target.IsValid() || target.IsDestroyed || !target.Active || !target.IsRoot || !target.Network.Active || target.Tags.Has( "world" )
			|| target.Tags.Has( "superuser_jail" ) || target.Components.Get<Ownable>()?.Owner is null || target.Components.Get<Prop>() is null ) return null;
		return target;
	}

	public static bool Context( Connection actor, GameObject target, string kind )
	{
		var player = Player.FindForConnection( actor );
		if ( !player.IsValid() || player.Network.Owner != actor || player.Health < 1f || !player.Active || !target.Network.Active ) return false;
		if ( kind == "player" ? target.Components.Get<Player>() is null : Prop( target ) is null || target.Components.Get<Ownable>().Owner != actor ) return false;
		var eye = player.EyeTransform;
		var point = target.GetBounds().Center;
		if ( !eye.Position.IsFinite || !eye.Rotation.IsFinite || !point.IsFinite || !target.WorldPosition.IsFinite ) return false;
		var distance = target.WorldPosition.Distance( eye.Position );
		var center = point.Distance( eye.Position );
		var forward = Vector3.Dot( point - eye.Position, eye.Rotation.Forward );
		if ( !SBMenuGuard.InReach( distance, center, forward, false ) ) return false;
		var hit = player.Scene.Trace.Ray( eye.Position, point ).IgnoreGameObjectHierarchy( player.GameObject ).WithoutTags( "trigger" ).UseHitboxes().Run();
		return !hit.StartedSolid && hit.Hit && hit.GameObject.IsValid() && (hit.GameObject == target || hit.GameObject.Root == target);
	}

	public void Frame( SBMenuService menus )
	{
		_service = menus;
		if ( _revision != menus.Revision || _suspended != menus.Hub.Gui.Suspended )
		{
			Remove();
			_revision = menus.Revision;
			_suspended = menus.Hub.Gui.Suspended;
		}
		// World-panel roots need not carry the component's element name. Use the same reversible lease.
		if ( !menus.Hub.Gui.Replaces( "nameplates" ) ) _platesAt = 0;
		else if ( RealTime.NowDouble >= _platesAt )
		{
			_platesAt = RealTime.NowDouble + 0.25;
			var scanned = 0;
			foreach ( var plate in menus.Hub.Scene.GetAllComponents<Sandbox.UI.Nameplate>() )
			{
				if ( ++scanned > SuperuserArgumentParser.MaximumOnlinePlayers ) break;
				menus.Panels.LeaseNameplate( plate.Panel );
			}
		}
		if ( _suspended || menus.Choices.Count == 0 ) return;
		var mode = Sandbox.SpawnMenuHost.IsOpen ? Sandbox.SpawnMenuHost.GetActiveMode() : null;
		if ( mode is Sandbox.ContextMenuHost inspect )
		{
			if ( !_barBuilt )
			{
				foreach ( var child in inspect.Descendants ) if ( child is Sandbox.UI.MenuBar bar ) { Bar( null, bar ); break; }
			}
			Inspect( inspect );
		}
		if ( mode is Sandbox.SpawnMenu spawn && (_tabs is null || !_tabs.IsValid()) )
		{
			foreach ( var child in spawn.Descendants )
				if ( child is Sandbox.UI.TabPanel tabs && child.HasClass( "spawnmenuleft" ) && tabs.Body.ChildrenCount > 0 ) { Tabs( tabs ); break; }
		}
		for ( int i = 0; i < _entries.Count; i++ )
			_entries[i].Display( mode is Sandbox.SpawnMenu && _tabs.IsValid() && _tabs.TabBar.SelectedTab == _pages[i] );
	}

	// ContextMenuBuilder is a ref struct (Breen 1.0.16 rejects that parameter). Inspector.OpenContextMenu
	// first selects the clicked root and then opens its Menu with the Inspector as PopupSource. Do not use Hovered.
	void Inspect( Sandbox.ContextMenuHost inspect )
	{
		if ( _popup is not null && _popup.IsValid() && _popup.IsOpen ) return;
		_context.Clear();
		_popup = null;
		var layer = inspect.FindPopupPanel();
		if ( layer is null ) return;
		foreach ( var child in layer.Children )
		{
			if ( child is not Sandbox.UI.Popup popup || popup.IsDeleting || popup.PopupSource is not Sandbox.Inspector source ) continue;
			if ( source.Selected.Count != 1 ) return;
			var first = popup.Children.FirstOrDefault() as Sandbox.UI.Menu;
			if ( first is null || first.ParentMenu is null ) continue;
			_popup = first.ParentMenu;
			var target = source.Selected.FirstOrDefault();
			if ( !target.IsValid() || target.IsDestroyed ) return;
			var kind = target.Components.Get<Player>() is not null ? "player" : "prop";
			if ( kind == "prop" && (Prop( target ) is null || target.Components.Get<Ownable>().Owner != Connection.Local) ) return;
			foreach ( var choice in _service.Choices )
			{
				if ( choice.Kind != "menu.context" || choice.Group != kind ) continue;
				choice.Target = target;
				_context.Add( _popup.AddOption( choice.Label, choice.Icon, choice.Click ) );
			}
			return;
		}
	}

	public void Populate( IMenuBarEvent.Event e )
	{
		if ( _service is null || _suspended || _service.Choices.Count == 0 ) return;
		ClearBar();
		Bar( e, null );
	}

	Sandbox.UI.Menu Heading( IMenuBarEvent.Event e, Sandbox.UI.MenuBar bar, string label )
	{
		if ( e is not null )
		{
			foreach ( var item in e.Menus ) if ( item.Text == label ) return item;
			var heading = e.GetOrAddMenu( label, 400 );
			_headings.Add( heading );
			return heading;
		}
		foreach ( var menu in bar.Menus ) if ( menu.Text == label ) return menu;
		var added = bar.AddMenu( label );
		_headings.Add( added );
		return added;
	}

	void Bar( IMenuBarEvent.Event e, Sandbox.UI.MenuBar bar )
	{
		_barBuilt = true;
		foreach ( var choice in _service.Choices )
		{
			if ( choice.Kind != "menu.bar" ) continue;
			var heading = Heading( e, bar, choice.Group );
			_options.Add( heading.AddOption( choice.Label, "", choice.Click ) );
		}
		var binds = _service.Binds;
		if ( binds.Keys.Count == 0 ) return;
		var keys = Heading( e, bar, "Module keys" );
		if ( binds.Message != "" )
		{
			var hint = keys.AddMenu( binds.Message, "info" );
			hint.Enabled = false;
			_options.Add( hint );
		}
		foreach ( var choice in binds.Keys )
		{
			var status = choice.Conflict ? "Conflict" : choice.Key == "" ? "Off" : SuperuserMenuKey.Label( choice.Key );
			var item = keys.AddMenu( choice.Module + " · " + choice.Label + "  [" + status + "]", "keyboard" );
			_options.Add( item );
			item.AddOption( "Press a new key…", "keyboard", choice.ChangeKey );
			item.AddOption( "Disable", "block", choice.Disable );
			item.AddOption( "Use " + SuperuserMenuKey.Label( choice.Group ), "restore", choice.DefaultKey );
		}
	}

	// Add through the same TabPanel as PopulateTabs<ISpawnMenuTab>. Static marker types cannot represent
	// a changing set of per-player titles, and would leave empty tabs after unloading the last module.
	void Tabs( Sandbox.UI.TabPanel tabs )
	{
		_tabs = tabs;
		_pages.Clear();
		_entries.Clear();
		foreach ( var choice in _service.Choices )
		{
			if ( choice.Kind != "menu.tab" ) continue;
			choice.Page = new Sandbox.UI.Panel();
			choice.Page.Style.Overflow = OverflowMode.Hidden;
			var page = tabs.AddTab( choice.Label, choice.Page, "widgets" );
			page.UserData = choice.Page;
			_pages.Add( page );
			_entries.Add( choice );
		}
	}

	static void Unlink( List<Sandbox.UI.Menu> rows )
	{
		foreach ( var row in rows )
		{
			if ( !row.IsValid() ) continue;
			if ( row.ParentMenu.IsValid() ) row.ParentMenu.Remove( row );
			row.Delete( true );
		}
		rows.Clear();
	}

	void ClearBar()
	{
		Unlink( _options );
		foreach ( var item in _headings ) if ( item.IsValid() && !item.HasOptions ) item.Delete( true );
		_headings.Clear();
		_barBuilt = false;
	}

	void Remove()
	{
		ClearBar();
		Unlink( _context );
		_popup = null;
		foreach ( var choice in _entries ) { choice.Display( false ); choice.Page = null; }
		if ( _tabs.IsValid() ) foreach ( var page in _pages ) if ( page.IsValid() ) _tabs.TabBar.RemoveTab( page );
		_pages.Clear();
		_entries.Clear();
		_tabs = null;
	}

	public void Clear() { Remove(); _revision = -1; _service = null; }
}
