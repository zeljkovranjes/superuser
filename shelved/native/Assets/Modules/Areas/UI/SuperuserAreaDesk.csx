/// <summary>
/// A full-map workspace above the menu. Plan and orbit share one local sketch, selection and
/// undo stack. Navigating the map never starts a builder or changes an area on the server.
/// </summary>
public sealed class SuperuserAreaDesk : Sandbox.UI.Panel
{
	const int HistoryLimit = 128;
	SuperuserLayer _layer;
	SuperuserMenuRoot _menu;
	SuperuserMenuQuery _choices = new SuperuserMenuQuery();
	SuperuserMenuQuery _area = new SuperuserMenuQuery();
	SuperuserDropdown _picker;
	SuperuserTextField _name;
	Sandbox.UI.Label _scope;
	Sandbox.UI.Label _hint;
	SuperuserStatusMark _status;
	SuperuserSegmented _mode;
	SuperuserIconButton _undo;
	SuperuserIconButton _redo;
	SuperuserButton _frame;
	SuperuserButton _save;
	SuperuserButton _world;
	SuperuserButton _cancel;
	SuperuserAreaAtlas _atlas;
	SuperuserAreaInspector _inspector;
	SuperuserAreasNet _net;
	SuperuserAreaTransfer _transfer;
	SuperuserAreaVolume _source;
	List<SuperuserAreaSketch> _steps = new List<SuperuserAreaSketch>();
	List<string> _names = new List<string>();
	int _index;
	int _version = -1;
	int _namesStamp = -1;
	bool _loading;
	bool _insert;
	bool _local;
	bool _busy;
	bool _orbit;
	bool _box;
	float _loadUntil;
	string _selected = "";
	string _progress = "";
	public SuperuserAreaSketch Current => _steps.Count == 0 ? null : _steps[_index];
	public bool CanEdit() => !_layer.IsClosing && _transfer is null && Current is not null;

	public static void Open( Sandbox.UI.Panel panel, string name )
	{
		var menu = SuperuserMenuSections.Root( panel );
		if ( menu is null || !menu.IsOpen ) return;
		var layer = SuperuserLayer.Open( panel, true );
		layer.ScrimCloses = false;
		layer.StyleSheet.Load( SuperuserAreasSection.StyleSheetPath );
		var desk = layer.AddChild( new SuperuserAreaDesk() );
		desk.Build( menu, layer, name );
	}

	void Build( SuperuserMenuRoot menu, SuperuserLayer layer, string name )
	{
		_menu = menu;
		_layer = layer;
		_choices.List = SuperuserAreasPages.ChoiceList;
		_choices.Key = "areas";
		_area.List = SuperuserAreas.AreaList;
		AddClass( "superuser-modal area-desk" );
		System.Func<bool> escape = Escape;
		layer.KeepOpenOnEscape = escape;
		var head = AddChild<Sandbox.UI.Panel>( "desk-head" );
		SuperuserIcons.Add( head, "frame" );
		head.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Area editor" ) ) ).AddClass( "desk-title" );
		_picker = head.AddChild( new SuperuserDropdown() );
		_picker.AddClass( "desk-picker" );
		System.Action<string> change = ChangeArea;
		_picker.Changed = change;
		_name = head.AddChild( new SuperuserTextField() );
		_name.AddClass( "superuser-field desk-name" );
		_name.MaxLength = SuperuserAreaVolume.MaxName;
		_name.Placeholder = SuperuserLocale.Text( "New area name" );
		_scope = SuperuserText.Clip( head.AddChild( new Sandbox.UI.Label( "" ) ) );
		_scope.AddClass( "desk-scope" );
		System.Action close = Cancel;
		head.AddChild( new SuperuserIconButton( "close", SuperuserLocale.Text( "Close" ), "Esc", close ) );
		var body = AddChild<Sandbox.UI.Panel>( "desk-body" );
		BuildMap( body.AddChild<Sandbox.UI.Panel>( "desk-map" ) );
		_inspector = body.AddChild( new SuperuserAreaInspector( this ) );
		AddChild<Sandbox.UI.Panel>( "desk-lock" );
		var foot = AddChild<Sandbox.UI.Panel>( "desk-footer" );
		System.Action world = () => { Submit( true ); };
		_world = foot.AddChild( new SuperuserButton( SuperuserLocale.Text( "Edit in world" ), "secondary", world ) );
		_status = foot.AddChild( new SuperuserStatusMark( "" ) );
		_status.AddClass( "desk-status" );
		_cancel = foot.AddChild( new SuperuserButton( SuperuserLocale.Text( "Cancel" ), "ghost", close ) );
		System.Action save = () => { Submit( false ); };
		_save = foot.AddChild( new SuperuserButton( "", "primary", save ) );
		Choose( name );
	}

	void BuildMap( Sandbox.UI.Panel map )
	{
		var bar = map.AddChild<Sandbox.UI.Panel>( "desk-bar" );
		_mode = bar.AddChild( new SuperuserSegmented() );
		_mode.Add( "plan", SuperuserLocale.Text( "Plan" ), "", SuperuserLocale.Text( "Draw from above" ) );
		_mode.Add( "orbit", SuperuserLocale.Text( "3D" ), "", SuperuserLocale.Text( "Orbit preview" ) );
		System.Action<string> mode = Mode;
		_mode.Changed = mode;
		_mode.Set( "plan", false );
		System.Action fit = () => { _atlas.Fit(); };
		bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Fit map" ), "secondary", fit ) );
		System.Action focus = () => { _atlas.FocusArea(); };
		_frame = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Frame area" ), "ghost", focus ) );
		bar.AddChild<Sandbox.UI.Panel>( "desk-space" );
		System.Action undo = () => { History( -1 ); };
		System.Action redo = () => { History( 1 ); };
		_undo = bar.AddChild( new SuperuserIconButton( "undo", SuperuserLocale.Text( "Undo" ), "", undo ) );
		_redo = bar.AddChild( new SuperuserIconButton( "redo", SuperuserLocale.Text( "Redo" ), "", redo ) );
		var canvas = map.AddChild<Sandbox.UI.Panel>( "desk-canvas" );
		_atlas = canvas.AddChild( new SuperuserAreaAtlas() );
		_atlas.Style.Width = Sandbox.UI.Length.Percent( 100f );
		_atlas.Style.Height = Sandbox.UI.Length.Percent( 100f );
		System.Action<Vector3> pick = AddPoint;
		System.Action seal = Seal;
		System.Action<int> select = SelectPoint;
		System.Action<int, Vector3> move = MovePoint;
		System.Action<int> raised = value => { if ( CanEdit() ) Resize( value, Current.Shape.Depth, false ); };
		System.Action<int> lowered = value => { if ( CanEdit() ) Resize( Current.Shape.Height, value, false ); };
		_atlas.Picked = pick;
		_atlas.Closed = seal;
		_atlas.Selected = select;
		_atlas.Moved = move;
		_atlas.Raised = raised;
		_atlas.Lowered = lowered;
		_hint = map.AddChild( new Sandbox.UI.Label( "" ) );
		_hint.AddClass( "desk-hint" );
	}

	void Mode( string mode )
	{
		_orbit = mode == "orbit";
		_atlas.Orbit( _orbit );
		Hint();
	}

	void Hint()
	{
		var text = _orbit ? "Drag to orbit, right-drag to pan. Drag height labels to resize. Scroll to zoom."
			: _insert ? "Click the map to insert a point after the selected one."
			: Current is not null && Current.Closed ? "Drag a point to move it. Drag the map to pan. Scroll to zoom."
			: "Click to place points. Click point 1 to close. Drag to pan. Scroll to zoom.";
		_hint.Text = SuperuserLocale.Text( text );
	}

	bool Dirty() => _index != 0 || (_selected == "" && (_name.Text ?? "").Trim() != "");

	bool Escape()
	{
		if ( _transfer is not null )
		{
			_transfer.Cancel();
			return true;
		}
		if ( !Dirty() ) return false;
		System.Action discard = _layer.Close;
		Confirm( discard );
		return true;
	}

	void Cancel()
	{
		if ( !Escape() ) _layer.Close();
	}

	void Confirm( System.Action discard )
	{
		SuperuserModal.Confirm( this, SuperuserLocale.Text( "Discard this outline?" ), SuperuserLocale.Text( "Your local changes have not been saved." ), SuperuserLocale.Text( "Discard" ), discard );
	}

	void ChangeArea( string name )
	{
		_picker.Set( _selected, false );
		if ( _transfer is not null || name == _selected ) return;
		if ( !Dirty() ) { Choose( name ); return; }
		System.Action discard = () => { Choose( name ); };
		Confirm( discard );
	}

	void Choose( string name )
	{
		_selected = name;
		_picker.Set( name, false );
		_name.Text = "";
		_name.RemoveClass( "invalid" );
		_name.SetClass( "hidden", name != "" );
		_steps.Clear();
		_index = 0;
		_insert = false;
		_busy = false;
		_box = false;
		_local = true;
		_version = -1;
		_loading = name != "";
		_area.Key = name;
		_scope.Text = "";
		_atlas.Show( null );
		_inspector.AddClass( "hidden" );
		if ( _loading )
		{
			_loadUntil = RealTime.Now + 8f;
			Message( SuperuserLocale.Text( "Loading area..." ), false );
			Actions();
			return;
		}
		_mode.Set( "plan", true );
		Start( SuperuserAreaVolume.Draft( "" ) );
		_name.Focus();
	}

	void Start( SuperuserAreaVolume shape )
	{
		_source = shape;
		_steps.Add( new SuperuserAreaSketch( shape, shape.Count > 0 ? 0 : -1, shape.Count >= 3 ) );
		_scope.Text = SuperuserLocale.Text( _local ? "This map" : "All maps" ) + (_local ? "   " + _menu.Data.Server().Map : "");
		_scope.SetClass( "global", !_local );
		_inspector.RemoveClass( "hidden" );
		SuperuserAreasSection.SelectArea( _menu, _selected );
		Refresh();
		if ( _selected == "" ) _atlas.Fit();
		else _atlas.FocusArea();
	}

	void ReadPages()
	{
		var data = _menu.Data;
		if ( data.Version() == _version ) return;
		_version = data.Version();
		var choices = data.Page( _choices );
		if ( choices.Stamp != _namesStamp )
		{
			_namesStamp = choices.Stamp;
			_names.Clear();
			SuperuserAreasWindow.Ids( choices, _names );
			_picker.ClearChoices();
			_picker.Add( "", SuperuserLocale.Text( "New area" ) );
			foreach ( var id in _names ) _picker.Add( id, id );
			_picker.Set( _selected, false );
		}
		if ( !_loading ) return;
		var page = data.Page( _area );
		if ( page.State == "pending" ) return;
		_loading = false;
		if ( page.State == "failed" ) { Warn( page.Problem ); return; }
		var item = page.Items.Count > 0 ? page.Items[0] as JsonObject : null;
		if ( item is null ) { Warn( SuperuserLocale.Text( "This area is gone. Choose another area." ) ); return; }
		_busy = item["editing"] is not null && item["editing"].GetValue<bool>();
		_local = item["local"] is null || item["local"].GetValue<bool>();
		var volume = SuperuserAreaVolume.Read( item );
		_box = volume.IsBox;
		Start( volume.Editable() );
	}

	public void Warn( string text ) => Message( text, true );

	void Message( string text, bool warning )
	{
		_status.SetClass( "problem", warning );
		_status.Loading( !warning && (_loading || _transfer is not null) );
		_status.Text = text;
		_status.Tooltip = text;
	}

	void Actions()
	{
		var ready = CanEdit();
		var why = SuperuserLocale.Text( "Wait for the server." );
		_undo.SetEnabled( ready && _index > 0, SuperuserLocale.Text( "Nothing to undo." ) );
		_redo.SetEnabled( ready && _index + 1 < _steps.Count, SuperuserLocale.Text( "Nothing to redo." ) );
		_frame.SetEnabled( ready && Current.Shape.Count > 0, SuperuserLocale.Text( "Place a point first." ) );
		_world.SetEnabled( ready, why );
		_save.Text = SuperuserLocale.Text( _local ? "Save area" : "Save on all maps" );
		var closed = ready && Current.Closed;
		var issue = closed ? Current.Shape.Problem() : null;
		if ( ready && !closed ) why = SuperuserLocale.Text( "Close the outline before saving." );
		if ( issue is not null ) why = SuperuserLocale.Text( issue );
		_save.SetEnabled( closed && issue is null, why );
		_cancel.Text = SuperuserLocale.Text( _transfer is null ? "Cancel" : "Stop" );
		_cancel.SetEnabled( _transfer is null || !_transfer.Saving, why );
	}

	void Refresh()
	{
		var now = Current;
		_insert = false;
		_atlas.IsClosed = now.Closed;
		_atlas.Show( now.Shape );
		_atlas.SelectPoint( now.Selected );
		_inspector.Show( now, false );
		Hint();
		Actions();
		if ( _busy ) { Warn( SuperuserLocale.Text( "Being edited. You can preview now and retry saving when the other editor finishes." ) ); return; }
		if ( now.Shape.Count < 3 ) { Message( SuperuserLocale.Text( "Place at least three points to draw an outline." ), false ); return; }
		var problem = now.Shape.Problem();
		if ( problem is not null ) { Warn( SuperuserLocale.Text( problem ) ); return; }
		if ( !now.Closed ) { Message( SuperuserLocale.Text( "Click point 1 to close the outline." ), false ); return; }
		Message( SuperuserLocale.Text( _box ? "Saving converts this box to a polygon." : _local ? "Set height and depth, then save the area." : "Changes apply to every map." ), !_local );
	}

	void Record( SuperuserAreaSketch step )
	{
		if ( _index + 1 < _steps.Count ) _steps.RemoveRange( _index + 1, _steps.Count - _index - 1 );
		if ( _steps.Count > HistoryLimit ) _steps.RemoveAt( 1 );
		_steps.Add( step );
		_index = _steps.Count - 1;
		Refresh();
	}

	void History( int delta )
	{
		if ( !CanEdit() || _index + delta < 0 || _index + delta >= _steps.Count ) return;
		_index += delta;
		Refresh();
	}

	public void SelectPoint( int index )
	{
		if ( !CanEdit() || index < 0 || index >= Current.Shape.Count ) return;
		Current.Selected = index;
		_insert = false;
		_atlas.SelectPoint( index );
		_inspector.Show( Current, false );
		Hint();
	}

	public void Insert()
	{
		if ( !CanEdit() ) return;
		_insert = !_insert;
		_mode.Set( "plan", true );
		_inspector.Show( Current, _insert );
		Hint();
	}

	void AddPoint( Vector3 point )
	{
		if ( !CanEdit() || _orbit ) return;
		if ( !_insert && Current.Closed ) { Warn( SuperuserLocale.Text( "Reopen the outline or choose Insert after to add a point." ) ); return; }
		var n = Current.Shape.Count;
		if ( n >= SuperuserAreaVolume.MaxPoints ) { Warn( SuperuserLocale.Text( "At most 64 points per area." ) ); return; }
		Record( Current.PointEdit( _insert ? Current.Selected + 1 : n, point, 1 ) );
	}

	public void MovePoint( int index, Vector3 point )
	{
		if ( !CanEdit() || index < 0 || index >= Current.Shape.Count ) return;
		if ( SuperuserAreaTransfer.Point( Current.Shape, index ) == point ) return;
		Record( Current.PointEdit( index, point, 0 ) );
	}

	public void RemovePoint()
	{
		if ( CanEdit() && Current.Selected >= 0 ) Record( Current.PointEdit( Current.Selected, Vector3.Zero, -1 ) );
	}

	public void Seal()
	{
		if ( !CanEdit() ) return;
		var problem = Current.Shape.Problem();
		if ( !Current.Closed && problem is not null ) { Warn( SuperuserLocale.Text( problem ) ); return; }
		Record( new SuperuserAreaSketch( Current.Shape, Current.Selected, !Current.Closed ) );
		_mode.Set( Current.Closed ? "orbit" : "plan", true );
		if ( Current.Closed ) _atlas.FocusArea();
	}

	public void Resize( int height, int depth, bool merge )
	{
		if ( !CanEdit() ) return;
		if ( height == Current.Shape.Height && depth == Current.Shape.Depth ) return;
		if ( height < 16 || depth < 0 || height > SuperuserAreaVolume.MaxHeight || depth > SuperuserAreaVolume.MaxHeight )
		{
			_inspector.Show( Current, _insert );
			Warn( SuperuserLocale.Text( "Use a height of 16 to 16,384 and a depth of 0 to 16,384." ) );
			return;
		}
		if ( merge )
		{
			// The first slider movement made an independent history step. Update just its
			// bounds during the rest of the drag, not the vertices or their text fields.
			Current.Shape.Options( height + " " + depth );
			_atlas.Show( Current.Shape );
			_inspector.Limits( Current.Shape );
			return;
		}
		Record( Current.Limits( height, depth ) );
	}

	void Submit( bool world )
	{
		if ( !CanEdit() ) return;
		var name = _selected;
		if ( name == "" )
		{
			name = (_name.Text ?? "").Trim().ToLowerInvariant();
			var issue = SuperuserAreaVolume.NameProblem( name );
			if ( _names.Contains( name ) ) issue = "That name is taken. Choose the area from the list to edit it.";
			if ( issue is not null )
			{
				_name.AddClass( "invalid" );
				_name.Focus();
				Warn( SuperuserLocale.Text( name == "" ? "Enter a name for the new area." : issue ) );
				return;
			}
			_name.RemoveClass( "invalid" );
		}
		var shape = Current.Shape;
		if ( !world )
		{
			var problem = shape.Problem();
			if ( problem is not null ) { Warn( SuperuserLocale.Text( problem ) ); return; }
			if ( !Current.Closed ) { Warn( SuperuserLocale.Text( "Click point 1 to close the outline before saving." ) ); return; }
		}
		_net = SuperuserAreasNet.Find( Game.ActiveScene );
		if ( _net is null ) { Warn( SuperuserLocale.Text( "Areas is not running." ) ); return; }
		shape.Name = name;
		var transfer = new SuperuserAreaTransfer( _layer, _source, shape, world );
		var error = _net.Editor.BeginMap( transfer );
		if ( error is not null ) { Warn( error ); return; }
		_transfer = transfer;
		_progress = transfer.Status;
		Message( _progress, false );
		AddClass( "working" );
		Actions();
	}

	public override void Tick()
	{
		base.Tick();
		if ( _layer.IsClosing ) return;
		if ( !_menu.Data.Has( SuperuserAreasModule.Manage ) ) { _layer.Close(); return; }
		if ( _transfer is null )
		{
			ReadPages();
			if ( _loading && RealTime.Now > _loadUntil ) { _loading = false; Warn( SuperuserLocale.Text( "No area data received. Choose another area or reopen the editor." ) ); }
			return;
		}
		if ( _transfer.Finished || !_net.IsValid() )
		{
			var issue = _net.IsValid() ? _transfer.Error : SuperuserLocale.Text( "The area builder stopped." );
			_transfer = null;
			RemoveClass( "working" );
			if ( issue is not null ) { Warn( issue ); Actions(); return; }
			SuperuserAreasSection.SelectArea( _menu, Current.Shape.Name );
			_menu.ShowStatus( SuperuserLocale.Text( "Area saved" ) + ": " + Current.Shape.Name, "ok", "", null );
			_layer.Close();
			return;
		}
		if ( _progress == _transfer.Status ) return;
		_progress = _transfer.Status;
		Message( _progress, false );
		Actions();
	}
}
