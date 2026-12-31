/// <summary>One permission-scoped view of a collection. Only the list polls; an editor keeps the revision it opened.</summary>
public sealed class SBRecordCollection : Sandbox.UI.Panel
{
	public const string Sheet = "/Code/UI/SBreen/SBRecordCollection.scss";
	const int PageSize = 16;
	SBViewWire _source;
	SuperuserMenuRoot _root;
	Sandbox.UI.Panel _list;
	Sandbox.UI.Panel _rows;
	SuperuserTextField _search;
	SuperuserPager _pager;
	SuperuserIconButton _new;
	SuperuserStatusMark _empty;
	SuperuserStatusMark _notice;
	SuperuserModal _dialog;
	SBRecordInspector _inspector;
	List<SBRecordRow> _visible = new List<SBRecordRow>();
	string _binding = "";
	string _query = "";
	int _revision;
	int _serial;
	int _version = -1;
	float _next;
	bool _preview;
	bool _allowed;
	bool _pending;
	bool _shaping;
	bool _polling;
	bool _failed;

	public SBRecordSchema Schema { get; private set; }
	public JsonArray Rows { get; private set; }
	public List<SuperuserSuggestion> Tools { get; private set; } = new List<SuperuserSuggestion>();
	public bool CanTravel { get; private set; }

	public SBRecordCollection( SBViewWire source, SBViewWire node, bool preview )
	{
		_source = source;
		_preview = preview;
		Schema = SBRecordSchema.Read( node );
		StyleSheet.Load( Sheet );
		AddClass( "sb-stack sb-records" );
		_notice = AddChild( new SuperuserStatusMark( "" ) );
		_notice.AddClass( "record-notice hidden" );
		SBRegistryRow.SetPlain( _notice.GetChild( 0, false ) as Sandbox.UI.Label, "" );
		_list = AddChild<Sandbox.UI.Panel>( "sb-stack" );
		var bar = _list.AddChild<Sandbox.UI.Panel>( "record-toolbar" );
		_search = SuperuserSearchInput.Plain( bar, SuperuserLocale.Text( "Search by name" ), "", 64 );
		_search.AddClass( "ui-page-search" );
		System.Action refresh = () => { Notice( "", false ); Reload(); };
		var reload = bar.AddChild( new SuperuserIconButton( "reset", SuperuserLocale.Text( "Refresh" ), "", refresh ) );
		System.Action create = Create;
		_new = SuperuserIconButton.Plus( bar, create );
		_new.RemoveClass( "hidden" );
		_new.SetEnabled( false, "" );
		_rows = _list.AddChild<Sandbox.UI.Panel>( "record-rows ui-scroll-column hidden" );
		_empty = SuperuserEmptyState.Add( _list, preview ? SuperuserLocale.Text( "Nothing here yet" ) : "" );
		_empty.Loading( !preview );
		_pager = _list.AddChild( new SuperuserPager() );
		System.Action<int> turn = page => { ShowPage( page ); _rows.ScrollOffset = Vector2.Zero; };
		_pager.Changed = turn;
		if ( !preview ) return;
		AddClass( "sb-passive" );
		reload.SetEnabled( false, "" );
		_search.ReadOnly = true;
		_search.AcceptsFocus = false;
	}

	public static string Shape( JsonObject row )
	{
		var shape = row["shape"].GetValue<string>();
		return SuperuserLocale.Text( shape.StartsWith( "box:" ) ? "Box" : shape.StartsWith( "sphere:" ) ? "Sphere" : "Polygon" );
	}

	public void Reveal( Sandbox.UI.Panel panel )
	{
		var parent = panel.Parent;
		while ( parent is not null && !parent.HasClass( "superuser-scroll" ) ) parent = parent.Parent;
		if ( parent is not null && panel.Box.Rect.Height > 0f ) parent.ScrollIntoView( panel.Box.Rect );
	}

	public void Notice( string text, bool error )
	{
		_notice.Loading( false );
		_notice.Text = text;
		_notice.SetClass( "hidden", text == "" );
		_notice.SetClass( "error", error );
	}

	// World editing hides the menu visually. Validate its live source and permission, not its layout.
	public bool Current()
	{
		if ( _preview || IsDeleting || Parent is null || !IsValid ) return false;
		_root ??= SuperuserMenuSections.Root( this );
		if ( _root is null || !_root.IsOpen ) return false;
		var data = _root.Data;
		if ( _version != data.Version() )
		{
			_version = data.Version();
			_allowed = data.Has( Schema.Perm ) && SBPageActions.Current( data, _source );
		}
		return _allowed;
	}

	void StopPoll()
	{
		_serial++;
		_polling = false;
	}

	void Reload()
	{
		if ( !Current() || _polling || _pending || _shaping || _inspector is not null ) return;
		_failed = false;
		_polling = true;
		Send( "list", new JsonObject() );
	}

	void Send( string op, JsonObject value, bool inspectCreated = false )
	{
		if ( op != "list" )
		{
			_pending = true;
			_polling = false;
			AddClass( "record-busy" );
			SuperuserMenuSections.ReleaseKeys( this );
			_notice.RemoveClass( "hidden" );
			_notice.Loading( true );
		}
		var serial = ++_serial;
		System.Action<JsonObject> done = reply =>
		{
			if ( serial != _serial || IsDeleting || !IsValid ) return;
			_pending = false;
			_polling = false;
			RemoveClass( "record-busy" );
			if ( !Current() ) { Clear(); return; }
			_next = RealTime.Now + 3f;
			var error = SuperuserMenuHostRows.Text( reply, "error" );
			if ( error != "" )
			{
				_failed = op == "list";
				if ( _failed )
				{
					ClearRows();
					_empty.Loading( false );
					_empty.Text = SuperuserLocale.Text( "Refresh to try again." );
				}
				if ( _inspector is not null && SuperuserMenuHostRows.Bool( reply, "stale" ) ) _inspector.Stale();
				Notice( error, true );
				return;
			}
			var revision = reply["revision"].GetValue<int>();
			var travel = SuperuserMenuHostRows.Bool( reply, "canTravel" );
			var binding = reply["binding"].GetValue<string>();
			var changed = Rows is null || revision != _revision || binding != _binding || CanTravel != travel;
			if ( op == "list" && Schema.RegisteredTools )
			{
				if ( reply["registeredTools"] is JsonArray tools ) SuperuserMenuHostState.ReadTools( Tools, tools );
				else Tools.Clear();
			}
			_binding = binding;
			if ( changed ) StopPreview();
			Rows = reply["rows"] as JsonArray;
			_revision = revision;
			CanTravel = travel;
			if ( op == "save" ) CloseInspector();
			if ( changed ) ShowPage( _pager.Page );
			else foreach ( var row in _visible ) row.Refresh( Rows );
			if ( op != "list" ) Notice( "", false );
			if ( inspectCreated )
			{
				var id = reply["id"].GetValue<string>();
				for ( int i = 0; i < Rows.Count; i++ )
					if ( Rows[i]["id"].GetValue<string>() == id ) { Inspect( Rows[i] as JsonObject ); break; }
			}
		};
		var hub = SBHub.Find();
		if ( hub is null )
		{
			var failure = new JsonObject();
			failure["error"] = JsonValue.Create( SuperuserLocale.Text( "Waiting for the host." ) );
			done( failure );
			return;
		}
		hub.Records.Request( _source.Module, op, _revision, value, done, _binding );
	}

	void StopPreview()
	{
		if ( !Schema.Spatial || Rows is null ) return;
		for ( int i = 0; i < Rows.Count; i++ )
			if ( SBShapeEditor.Previewing( this, Rows[i]["id"].GetValue<string>() ) ) SBShapeEditor.Preview( this, Rows[i] as JsonObject );
	}

	void ClearRows()
	{
		StopPreview();
		Rows = null;
		_revision = 0;
		_binding = "";
		Tools.Clear();
		_visible.Clear();
		_rows.AddClass( "hidden" );
		_rows.DeleteChildren( true );
		_new.SetEnabled( false, "" );
		_empty.RemoveClass( "hidden" );
		_pager.Set( 0, 1 );
	}

	void Clear()
	{
		StopPoll();
		_pending = false;
		_shaping = false;
		RemoveClass( "record-busy" );
		if ( _dialog is not null ) _dialog.Close();
		CloseInspector();
		ClearRows();
		_next = 0f;
		_failed = false;
		_empty.Loading( true );
		Notice( "", false );
	}

	void ShowPage( int page )
	{
		_rows.DeleteChildren( true );
		_visible.Clear();
		var query = _query.Trim().ToLowerInvariant();
		var matches = 0;
		for ( int i = 0; i < Rows.Count; i++ )
		{
			var row = Rows[i] as JsonObject;
			if ( query != "" && !row["name"].GetValue<string>().ToLowerInvariant().Contains( query ) ) continue;
			if ( matches++ / PageSize == page ) _visible.Add( _rows.AddChild( new SBRecordRow( this, row, i ) ) );
		}
		_pager.Set( page, (matches + PageSize - 1) / PageSize );
		if ( page != _pager.Page ) { ShowPage( _pager.Page ); return; }
		_new.SetEnabled( Rows.Count < SBRecordBook.MaxRows, SuperuserLocale.Text( "Collection is full." ) );
		_empty.Loading( false );
		_rows.SetClass( "hidden", matches == 0 );
		_empty.SetClass( "hidden", matches != 0 );
		if ( matches == 0 ) _empty.Text = SuperuserLocale.Text( query == "" ? "Nothing here yet" : "No matching entries" );
	}

	public void Dialog( SuperuserModal modal )
	{
		StopPoll();
		_dialog = modal;
		System.Action closed = () => { if ( _dialog == modal ) _dialog = null; };
		modal.Layer.Closed = closed;
	}

	void Create()
	{
		if ( !Current() || _pending || Rows is null ) return;
		var draft = new JsonObject();
		draft["id"] = JsonValue.Create( "" );
		var title = SuperuserLocale.Text( "New" ) + " " + Schema.Singular;
		draft["name"] = JsonValue.Create( title.Length <= 64 ? title : Schema.Singular );
		draft["priority"] = JsonValue.Create( 0 );
		draft["color"] = JsonValue.Create( SuperuserColours.Hex( SuperuserUiSystem.Current().Aurora.Accent ) );
		draft["shape"] = JsonValue.Create( "" );
		draft["parts"] = new JsonArray();
		if ( !Schema.Spatial ) { Edit( draft, false ); return; }
		var modal = SuperuserModal.Open( this, "sm", title, "" );
		Dialog( modal );
		System.Action draw = () => { modal.Close(); Bounds( draft, false ); };
		System.Action place = () => { modal.Close(); Bounds( draft, true ); };
		var map = modal.Body.AddChild( new SuperuserButton( SuperuserLocale.Text( "Draw on Map" ), "secondary", draw ) );
		map.LeadingIcon( "frame" );
		var world = modal.Body.AddChild( new SuperuserButton( SuperuserLocale.Text( "Place In-World" ), "secondary", place ) );
		world.LeadingIcon( "globe" );
	}

	public void Bounds( JsonObject draft, bool world )
	{
		if ( !Current() || _pending || _shaping ) return;
		StopPoll();
		_shaping = true;
		var serial = _serial;
		System.Action<JsonObject> save = value =>
		{
			if ( !_shaping || serial != _serial ) return;
			_shaping = false;
			if ( !Current() ) return;
			var direct = _inspector is null;
			value.Remove( "count" );
			Edit( value, !direct );
			if ( direct ) Send( "save", value, value["id"].GetValue<string>() == "" );
		};
		System.Action cancel = () => { if ( serial == _serial ) _shaping = false; };
		SBShapeEditor.Open( this, draft, Rows, world, save, cancel );
	}

	public void Inspect( JsonObject row )
	{
		var draft = (JsonObject)row.DeepClone();
		draft.Remove( "count" );
		Edit( draft, false );
	}

	public void Edit( JsonObject draft, bool settings )
	{
		if ( !Current() || _pending ) return;
		StopPoll();
		Notice( "", false );
		CloseInspector();
		_list.AddClass( "hidden" );
		_inspector = AddChild( new SBRecordInspector( this, draft, settings ) );
	}

	void CloseInspector()
	{
		if ( _inspector is null ) return;
		_inspector.Delete( true );
		_inspector = null;
		_list.RemoveClass( "hidden" );
	}

	public void Cancel()
	{
		if ( _pending ) return;
		CloseInspector();
		Notice( "", false );
		_next = 0f;
	}

	public void Save( JsonObject draft )
	{
		if ( Current() && !_pending ) Send( "save", draft );
	}

	public void Act( JsonObject row, string op )
	{
		if ( !Current() || _pending ) return;
		if ( op == "preview" ) { SBShapeEditor.Preview( this, row ); return; }
		if ( op == "edit" ) { Bounds( row, false ); return; }
		var key = new JsonObject();
		key["id"] = JsonValue.Create( row["id"].GetValue<string>() );
		if ( op == "travel" ) { Send( op, key ); return; }
		System.Action remove = () => { if ( Current() && !_pending ) Send( "delete", key ); };
		Dialog( SuperuserModal.Confirm( this, SuperuserLocale.Text( "Delete" ) + " " + row["name"].GetValue<string>() + "?",
			SuperuserLocale.Text( "This cannot be undone." ), SuperuserLocale.Text( "Delete" ), remove ) );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _preview ) return;
		if ( !Current() )
		{
			if ( Rows is not null || _polling ) Clear();
			if ( !_allowed && _root is not null && _root.IsOpen && !_list.HasClass( "hidden" ) )
			{
				_list.AddClass( "hidden" );
				Notice( SuperuserLocale.Text( "Collection access denied." ), true );
			}
			return;
		}
		if ( _shaping || _pending || _inspector is not null || _dialog is not null || !IsVisible ) return;
		if ( _list.HasClass( "hidden" ) ) { _list.RemoveClass( "hidden" ); Notice( "", false ); }
		if ( Rows is not null && _query != _search.Text ) { _query = _search.Text ?? ""; ShowPage( 0 ); }
		if ( !_polling && !_failed && RealTime.Now >= _next ) Reload();
	}

	public override void OnDeleted()
	{
		StopPoll();
		if ( _dialog is not null ) _dialog.Close();
		base.OnDeleted();
	}
}
