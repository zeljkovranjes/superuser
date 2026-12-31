/// <summary>One local geometry session per menu. The form remains mounted (and subject to authorization refresh)
/// behind the editor. Closing the form, changing map or losing the menu tears down its sibling overlay.</summary>
public sealed class SBShapeEditor : Sandbox.UI.Panel
{
	SuperuserMenuRoot _root;
	Sandbox.UI.Panel _owner, _desk, _hud, _quick, _dot;
	SBShapeTools _tools = new SBShapeTools();
	SBShapeMap _map;
	SBShapeWorld _world;
	SBEditorSession _session;
	Sandbox.UI.Panel _defaultTop, _defaultBottom;
	// The wheel also generates slot actions, independently of the raw delta used by the canvas and height tool.
	static readonly string[] EditorActions = new string[]
	{
		"drop", "reload", "undo", "SlotNext", "SlotPrev", "invprev",
		"Slot0", "Slot1", "Slot2", "Slot3", "Slot4", "Slot5", "Slot6", "Slot7", "Slot8", "Slot9"
	};
	SBShapeInspector _inspector, _micro;
	SuperuserSegmented _modes, _grid;
	SuperuserIconButton _undo, _redo;
	SuperuserButton _saveButton;
	Sandbox.UI.Label _hint, _title, _mode, _action, _secondary, _step, _status;
	System.Action<JsonObject> _save;
	System.Action _cancel;
	JsonObject _row;
	Scene _scene;
	string _mapName;
	bool _playing, _tab, _closed;
	int _seen = -1;
	float _retry;
	public bool Editing => !_closed && _save is not null;
	bool Live => !_closed && _owner.IsValid() && !_owner.IsDeleting && _root.IsValid() && _root.IsOpen
		&& _scene == Game.ActiveScene && _mapName == Networking.MapName
		&& (_owner is not SBRecordCollection collection || collection.Current());

	public static void Open( Sandbox.UI.Panel parent, JsonObject draft, JsonArray rows, bool world, System.Action<JsonObject> save, System.Action cancel )
	{
		var root = SuperuserMenuSections.Root( parent );
		if ( root is null || !root.IsOpen || root.Parent is null ) { cancel(); return; }
		if ( root.Shape is not null )
		{
			if ( root.Shape.Editing ) { cancel(); return; }
			root.Shape.Stop();
		}
		var editor = root.Parent.AddChild( new SBShapeEditor() );
		editor._save = save;
		editor._cancel = cancel;
		try
		{
			editor.Start( root, parent, draft );
			if ( editor._tools.Draft is null ) { editor.Fail( "Invalid shape" ); return; }
			foreach ( var item in rows )
			{
				var other = (JsonObject)item;
				if ( other["id"].GetValue<string>() == draft["id"].GetValue<string>() ) continue;
				var shape = SBShapeDraft.Read( other );
				if ( shape is not null && shape.Closed ) editor._tools.Others.Add( shape );
			}
			editor.LoadMap();
			editor.BuildDesk();
			editor.BuildHud();
			editor.ShowWorld( world );
		}
		catch ( System.Exception e ) { editor.Fail( e.Message ); }
	}

	public static bool Previewing( Sandbox.UI.Panel parent, string id )
	{
		var root = SuperuserMenuSections.Root( parent );
		var editor = root is null ? null : root.Shape;
		return editor is not null && !editor.Editing && editor._owner == parent && editor.Live && editor._row["id"].GetValue<string>() == id;
	}

	public static void Preview( Sandbox.UI.Panel parent, JsonObject row )
	{
		var root = SuperuserMenuSections.Root( parent );
		if ( root is null || !root.IsOpen || root.Parent is null ) return;
		if ( root.Shape is not null )
		{
			if ( root.Shape.Editing ) return;
			var same = Previewing( parent, row["id"].GetValue<string>() );
			root.Shape.Stop();
			if ( same ) return;
		}
		var editor = root.Parent.AddChild( new SBShapeEditor() );
		try
		{
			editor.Start( root, parent, row );
			if ( editor._tools.Draft is null || !editor._tools.Draft.Closed ) { editor.Stop(); return; }
			editor._playing = true;
			editor.Style.PointerEvents = Sandbox.UI.PointerEvents.None;
			editor._world = new SBShapeWorld( editor, editor._tools, editor._scene );
		}
		catch ( System.Exception e ) { editor.Fail( e.Message ); }
	}

	void Start( SuperuserMenuRoot root, Sandbox.UI.Panel parent, JsonObject row )
	{
		_root = root;
		_owner = parent;
		_root.Shape = this;
		_scene = Game.ActiveScene;
		_mapName = Networking.MapName;
		_row = row;
		_tools.Name = row["name"].GetValue<string>();
		_tools.Draft = SBShapeDraft.Read( row );
		SuperuserUiRoot.Prepare( this );
		StyleSheet.Load( "Code/UI/SBreen/SBShapeEditor.scss" );
		AddClass( "sb-shape-editor" );
		if ( Editing ) SuperuserMenuSections.ReleaseKeys( root );
	}

	void LoadMap()
	{
		_tools.View.Load( _scene );
		_retry = RealTime.Now + 1f;
		_tools.Changed();
	}

	void BuildDesk()
	{
		_desk = AddChild<Sandbox.UI.Panel>( "studio-expanded shape-desk" );
		var body = _desk.AddChild<Sandbox.UI.Panel>( "shape-body" );
		var viewport = body.AddChild<Sandbox.UI.Panel>( "shape-viewport" );
		_map = viewport.AddChild( new SBShapeMap( _tools ) );
		System.Action<string> failed = Fail;
		_map.Failed = failed;
		var bar = viewport.AddChild<Sandbox.UI.Panel>( "superuser-hud-card shape-toolbar" );
		var first = bar.AddChild<Sandbox.UI.Panel>( "ui-action-row" );
		var view = first.AddChild( new SuperuserSegmented() );
		view.AddClass( "shape-camera" );
		view.Add( "plan", "2D", "", "Top-down map" );
		view.Add( "orbit", "3D", "", "Drag to orbit" );
		view.Set( "plan", false );
		System.Action<string> orient = value => { _map.Orbit( value == "orbit" ); _tools.Changed(); };
		view.Changed = orient;
		_modes = SBShapeInspector.Modes( first, _tools, false );
		_modes.AddClass( "shape-modes" );
		var second = bar.AddChild<Sandbox.UI.Panel>( "ui-action-row" );
		second.AddChild( new Sandbox.UI.Label( "Grid snap", "shape-caption shape-grid-caption" ) );
		_grid = SBShapeInspector.Snaps( second, _tools );
		_grid.AddClass( "shape-grid" );
		var others = second.AddChild( new SuperuserToggle() );
		System.Action<bool> show = on => { _tools.ShowOthers = on; _tools.Changed(); };
		others.Changed = show;
		second.AddChild( new Sandbox.UI.Label( "Show others", "shape-caption" ) );
		_inspector = body.AddChild( new SBShapeInspector( _tools, false ) );
		var nav = viewport.AddChild<Sandbox.UI.Panel>( "superuser-hud-card ui-action-row shape-navigation" );
		System.Action frame = () => { _map.Fit( false ); };
		System.Action focus = () => { _map.Fit( true ); };
		System.Action undo = _tools.Undo;
		nav.AddChild( new SuperuserButton( "Fit map", "secondary", frame ) );
		nav.AddChild( new SuperuserButton( "Focus", "secondary", focus ) );
		_undo = nav.AddChild( new SuperuserIconButton( "undo", SuperuserLocale.Text( "Undo" ), "Ctrl+Z", undo ) );
		System.Action redo = _tools.Redo;
		_redo = nav.AddChild( new SuperuserIconButton( "redo", SuperuserLocale.Text( "Redo" ), "Ctrl+R", redo ) );
		var footer = _desk.AddChild<Sandbox.UI.Panel>( "ui-footer shape-footer" );
		System.Action play = () => { if ( _inspector.Commit() ) ShowWorld( true ); };
		System.Action cancel = Cancel;
		System.Action save = Save;
		var left = footer.AddChild<Sandbox.UI.Panel>( "ui-action-row shape-actions" );
		left.AddChild( new SuperuserButton( "Switch to In-World Editor", "secondary", play ) );
		_hint = footer.AddChild( new Sandbox.UI.Label( "", "shape-help" ) );
		var right = footer.AddChild<Sandbox.UI.Panel>( "ui-action-row shape-actions shape-submit" );
		right.AddChild( new SuperuserButton( SuperuserLocale.Text( "Cancel" ), "secondary", cancel ) );
		_saveButton = right.AddChild( new SuperuserButton( SuperuserLocale.Text( "Save" ), "primary", save ) );
	}

	static Sandbox.UI.Label Key( Sandbox.UI.Panel bar, string key, string action )
	{
		var pair = bar.AddChild<Sandbox.UI.Panel>( "editor-item" );
		pair.AddChild( new Sandbox.UI.Label( key, "superuser-kbd" ) );
		return pair.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( action ), "editor-label" ) );
	}

	void BuildHud()
	{
		_hud = AddChild<Sandbox.UI.Panel>( "shape-hud" );
		_world = new SBShapeWorld( _hud, _tools, _scene );
		var pill = _hud.AddChild<Sandbox.UI.Panel>( "superuser-hud-card editor-strip top" );
		_defaultTop = pill;
		_dot = pill.AddChild<Sandbox.UI.Panel>( "shape-dot" );
		_title = SuperuserText.Clip( pill.AddChild( new Sandbox.UI.Label( "", "shape-title" ) ) );
		_mode = pill.AddChild( new Sandbox.UI.Label( "", "shape-mode" ) );
		_status = _hud.AddChild( new Sandbox.UI.Label( "", "superuser-hud-card shape-status" ) );
		var sight = _hud.AddChild<Sandbox.UI.Panel>( "shape-reticle" );
		sight.AddChild<Sandbox.UI.Panel>( "tick north" );
		sight.AddChild<Sandbox.UI.Panel>( "tick south" );
		sight.AddChild<Sandbox.UI.Panel>( "tick west" );
		sight.AddChild<Sandbox.UI.Panel>( "tick east" );
		var bar = _hud.AddChild<Sandbox.UI.Panel>( "superuser-hud-card editor-strip bottom" );
		_defaultBottom = bar;
		_action = Key( bar, "LMB", "Place" );
		_secondary = Key( bar, "RMB", "Undo" );
		Key( bar, "Scroll", "Height" );
		_step = Key( bar, "G", "Grid" );
		Key( bar, "Ctrl+Z", "Undo" );
		Key( bar, "Ctrl+R", "Redo" );
		Key( bar, "V", "Noclip" );
		Key( bar, "M", "Map" );
		Key( bar, "Tab", "Details" );
		Key( bar, "Enter", "Save" );
		Key( bar, "Esc", "Cancel" );
		if ( _owner is SBRecordCollection records && records.Schema.EditorSource != "" )
			_session = new SBEditorSession( _hud, _tools, _world, records.Schema.EditorSource );
		_quick = _hud.AddChild<Sandbox.UI.Panel>( "superuser-hud-card shape-quick" );
		_micro = _quick.AddChild( new SBShapeInspector( _tools, true ) );
		System.Action map = ToMap;
		System.Action resume = ToggleDetails;
		var actions = _quick.AddChild<Sandbox.UI.Panel>( "ui-footer shape-resume" );
		var switcher = actions.AddChild( new SuperuserButton( SuperuserLocale.Text( "Map" ), "secondary", map ) );
		switcher.LeadingIcon( "map" );
		switcher.Tooltip = SuperuserLocale.Text( "Switch to Map Editor" ) + " (M)";
		actions.AddChild( new SuperuserButton( SuperuserLocale.Text( "Resume" ), "primary", resume ) );
	}

	bool Noclip()
	{
		var host = SuperuserHost.Find( _scene );
		var adapter = host is null ? null : host.Adapter;
		return adapter is not null && adapter.LocalNoclip();
	}

	void ShowWorld( bool world )
	{
		SuperuserMenuSections.ReleaseKeys( this );
		_tools.Release();
		_playing = world;
		if ( !world ) _world.RestoreWeapons();
		if ( _session is not null ) _session.View( world, Noclip() );
		_tab = false;
		_desk.SetClass( "hidden", world );
		_hud.SetClass( "hidden", !world );
		_quick.SetClass( "hidden", true );
		SetClass( "mapping", !world );
		Style.PointerEvents = world ? Sandbox.UI.PointerEvents.None : Sandbox.UI.PointerEvents.All;
		// SetOpen(false) would unmount the page (losing the form and callbacks) and leave pinned windows on screen.
		if ( world ) _root.Style.Display = Sandbox.UI.DisplayMode.None;
		else _root.Style.Display = null;
		if ( !world ) { _inspector.Refresh(); _map.Fit( _tools.Draft.Count > 0 ); }
		_seen = -1;
	}

	void ToMap()
	{
		if ( !_tab || _micro.Commit() ) ShowWorld( false );
	}

	void ToggleDetails()
	{
		if ( _tab && !_micro.Commit() ) return;
		SuperuserMenuSections.ReleaseKeys( this );
		_tools.Release();
		_tab = !_tab;
		_quick.SetClass( "hidden", !_tab );
		if ( _tab ) _micro.Refresh();
	}

	void Refresh()
	{
		_seen = _tools.Revision;
		var d = _tools.Draft;
		if ( _playing )
		{
			var scripted = _session is not null && _session.Custom;
			_defaultTop.SetClass( "hidden", scripted );
			_defaultBottom.SetClass( "hidden", scripted );
			if ( !scripted )
			{
				_dot.Style.BackgroundColor = d.Tint;
				_title.Text = _tools.Name;
				_step.Text = _tools.Grid == 0 ? "Grid off" : "Grid " + _tools.Grid;
			}
			_status.Text = _tools.Notice;
			_status.SetClass( "hidden", _tools.Notice == "" );
			return;
		}
		_grid.Set( _tools.Grid.ToString(), false );
		_modes.Set( d.Tool, false );
		_undo.SetEnabled( _tools.CanUndo, "Nothing to undo" );
		_redo.SetEnabled( _tools.CanRedo, "Nothing to redo" );
		_saveButton.SetEnabled( _tools.CanSave, "Name and close the footprint before saving" );
		var hint = _tools.View.Orbiting ? "Drag to orbit · Drag Z labels to adjust height" : d.Closed ? "Drag pins, edges or the footprint to adjust" : d.Kind == "box" ? "Click two opposite corners" : "Click the first point or double-click to close";
		_hint.Text = _tools.Notice != "" ? _tools.Notice : hint + "   ·   RMB pan   ·   Scroll zoom";
		_hint.SetClass( "warning", _tools.Notice != "" );
	}

	void HistoryShortcuts()
	{
		if ( !Input.Keyboard.Down( "ctrl" ) && !Input.Keyboard.Down( "lctrl" ) && !Input.Keyboard.Down( "rctrl" ) ) return;
		// A held Ctrl survives Input.Clear between simulation steps. Release the gameplay action, not the physical key.
		if ( _playing ) Input.ReleaseAction( "duck" );
		var z = Input.Keyboard.Pressed( "z" );
		if ( !z && !Input.Keyboard.Pressed( "r" ) && !Input.Keyboard.Pressed( "y" ) ) return;
		if ( _tools.Dragging || SuperuserLayer.AnyOpen( this ) ) return;
		var inspector = _playing ? _micro : _inspector;
		if ( inspector.HasFocus )
			foreach ( var child in inspector.Descendants )
				if ( child is Sandbox.UI.TextEntry && child.HasFocus ) return;
		var shift = Input.Keyboard.Down( "shift" ) || Input.Keyboard.Down( "lshift" ) || Input.Keyboard.Down( "rshift" );
		if ( z && !shift ) _tools.Undo();
		else _tools.Redo();
	}

	// Called before the game's controller. Return true only while the player has free look.
	public bool Capture()
	{
		if ( !Editing ) return false;
		try
		{
			if ( !Live ) { Cancel(); return false; }
			if ( Input.EscapePressed || Input.Keyboard.Pressed( "escape" ) )
			{
				Input.EscapePressed = false;
				Escape();
				return false;
			}
			foreach ( var action in EditorActions ) Input.ReleaseAction( action );
			HistoryShortcuts();
			if ( !_playing )
			{
				Input.Clear( "attack1" );
				Input.Clear( "attack2" );
				return false;
			}
			Input.Clear( "Score" );
			_world.Capture( _tab );
			if ( !SuperuserLayer.AnyOpen( this ) ) WorldShortcuts();
			return !_closed && _playing && !_tab;
		}
		catch ( System.Exception e ) { Fail( e.Message ); return false; }
	}

	void WorldShortcuts()
	{
		if ( _tab && _micro.HasFocus )
			foreach ( var child in _micro.Descendants ) if ( child is Sandbox.UI.TextEntry && child.HasFocus ) return;
		if ( Input.Keyboard.Pressed( "enter" ) || Input.Keyboard.Pressed( "pad_enter" ) )
		{
			if ( !_tab && _tools.Draft.CanClose ) _tools.Close();
			else Save();
			return;
		}
		var grid = _tools.Grid;
		var key = _session is not null && _session.Enabled ? _session.Shortcut( _tab )
			: Input.Keyboard.Pressed( "tab" ) ? "details" : Input.Keyboard.Pressed( "m" ) ? "map" : !_tab && Input.Keyboard.Pressed( "g" ) ? "snap" : "";
		if ( key == "details" ) ToggleDetails();
		else if ( key == "map" ) ToMap();
		else if ( key == "snap" && grid == _tools.Grid ) _tools.SetGrid( grid == 0 ? 16 : grid == 64 ? 0 : grid * 2 );
		else if ( key == "undo" ) _tools.Undo();
		else if ( key == "redo" ) _tools.Redo();
	}

	void Escape()
	{
		SuperuserEscape.Take();
		if ( !SuperuserLayer.CloseTop( this ) ) Cancel();
	}

	protected override void OnEscape( Sandbox.UI.PanelEvent e )
	{
		e.StopPropagation();
		if ( Editing ) Escape();
	}

	public void RenderWorld()
	{
		if ( !_playing || !Live ) return;
		try
		{
			_world.Draw( !Editing, _tab );
			if ( !Editing ) return;
			if ( _session is not null && _session.Enabled )
			{
				_session.Draw( _tab, Noclip() );
				if ( _session.Custom ) return;
			}
			if ( _mode.Text != _world.Mode ) _mode.Text = _world.Mode;
			var action = SuperuserLocale.Text( _world.Action );
			var secondary = SuperuserLocale.Text( _world.Secondary );
			if ( _action.Text != action ) _action.Text = action;
			if ( _secondary.Text != secondary ) _secondary.Text = secondary;
		}
		catch ( System.Exception e ) { Fail( e.Message ); }
	}

	public override void Tick()
	{
		base.Tick();
		if ( _closed ) return;
		if ( !Live ) { Cancel(); return; }
		if ( !Editing ) return;
		try
		{
			if ( !_tools.View.Ready && RealTime.Now >= _retry ) LoadMap();
			if ( _seen != _tools.Revision ) Refresh();
		}
		catch ( System.Exception e ) { Fail( e.Message ); }
	}

	void Save()
	{
		if ( !Editing || !Live ) return;
		if ( !_playing && !_inspector.Commit() ) return;
		if ( _tab && !_micro.Commit() ) return;
		_tools.Release();
		var name = _tools.Name.Trim();
		if ( name == "" ) { _tools.Warn( "Enter a name before saving." ); return; }
		if ( !SBRecordSchema.ShortText( name ) ) { _tools.Warn( "Use a single-line name of up to 64 characters." ); return; }
		var shape = _tools.Draft.Encode();
		if ( shape == "" ) { _tools.Warn( "Complete a valid footprint before saving." ); return; }
		var result = (JsonObject)_row.DeepClone();
		result["shape"] = JsonValue.Create( shape );
		result["color"] = JsonValue.Create( SuperuserColours.Hex( _tools.Draft.Tint ).ToLowerInvariant() );
		result["name"] = JsonValue.Create( name );
		var save = _save;
		Stop();
		save( result );
	}

	void Fail( string message )
	{
		Log.Warning( "Shape editor: " + message );
		Cancel();
	}

	void Cancel()
	{
		var notify = Editing && _owner.IsValid() && !_owner.IsDeleting && _root.IsValid() && _root.CallbacksCurrent();
		var cancel = _cancel;
		Stop();
		if ( notify ) cancel();
	}

	void Detach()
	{
		_closed = true;
		_tools.Notify = null;
		_session = null;
		if ( _world is not null ) _world.RestoreWeapons();
		if ( _root is null || _root.Shape != this ) return;
		_root.Shape = null;
		if ( _playing && _save is not null && _root.IsValid() && !_root.IsDeleting ) _root.Style.Display = null;
	}

	public void Stop()
	{
		if ( _closed ) return;
		Detach();
		if ( !IsValid || IsDeleting ) return;
		Style.Display = Sandbox.UI.DisplayMode.None;
		SuperuserMenuSections.ReleaseKeys( this );
		Delete( false );
	}

	public override void OnDeleted()
	{
		Detach();
		base.OnDeleted();
	}
}
