/// <summary>Connect a declarative stat workspace to the private, permission-checked host channel.</summary>
public sealed class SBCatalogBinding
{
	SBStatWorkspace _view;
	SBViewWire _page;
	SBViewWire _node;
	SBStatSnapshot _loaded;
	SBStatSnapshot _pending;
	SuperuserMenuRoot _root;
	bool _started;
	bool _allowed;
	int _version = -1;
	int _cursor;
	float _retry;
	int _pages;
	float _nextPage;

	public SBCatalogBinding( Sandbox.UI.Panel parent, SBViewWire page, SBViewWire node, bool preview )
	{
		_page = page;
		_node = node;
		var config = SBStatConfig.Read( node );
		_view = parent.AddChild( new SBStatWorkspace() );
		if ( preview )
		{
			_view.Bind( config, null );
			_view.Refresh( new SBStatSnapshot { Profiles = config.Profiles, Active = config.Profiles[0] } );
			_started = true;
			return;
		}
		_view.Thumbnail = id => SBWeaponHost.Thumbnail( id );
		_view.Bind( config, ( action, id, value ) => Submit( action, id, value ) );
	}

	bool Current()
	{
		if ( !_view.IsValid || _view.IsDeleting || _view.Parent is null ) return false;
		_root ??= SuperuserMenuSections.Root( _view );
		if ( _root is null || !_root.IsOpen ) return false;
		var data = _root.Data;
		if ( _version != data.Version() )
		{
			_version = data.Version();
			_allowed = data.Has( _node.Arg( "perm", -1, "" ) ) && SBPageActions.Current( data, _page );
		}
		return _allowed;
	}

	public void Tick()
	{
		if ( !Current() )
		{
			if ( !_started ) return;
			_started = false;
			_cursor = 0;
			_retry = 0f;
			_pending = null;
			_loaded = null;
			if ( _view.IsValid && !_view.IsDeleting ) _view.Refresh( null );
			return;
		}
		if ( !_view.IsVisible ) return;
		if ( !_started ) _view.Submit( "list", "", "" );
		else if ( _retry > 0f && RealTime.Now >= _retry ) Send( "list", new JsonObject(), 0, "" );
		else if ( _cursor != 0 && RealTime.Now >= _nextPage ) Send( "list", new JsonObject(), _cursor, _pending.Revision );
	}

	void Submit( string action, string id, string value )
	{
		if ( !Current() || _pending is not null || action != "list" && _loaded is null ) { _view.Error( "Refresh the catalog before continuing." ); return; }
		_started = true;
		var row = new JsonObject();
		if ( action != "list" )
		{
			if ( value.Length > SBStatWire.MaxImport ) { _view.Error( "The edit exceeds the transfer limit." ); return; }
			row["id"] = JsonValue.Create( id );
			try { row["payload"] = value == "" ? new JsonObject() : SuperuserJson.Parse( value ); }
			catch ( Exception ) { _view.Error( "Paste the JSON exported by a stat editor." ); return; }
		}
		_pending = new SBStatSnapshot();
		_pages = 0;
		_nextPage = 0f;
		if ( action != "list" ) _pending.Items = _loaded.Items;
		Send( action, row, 0, action == "list" ? "" : _loaded.Revision );
	}

	void Send( string action, JsonObject row, int cursor, string revision )
	{
		_cursor = 0;
		_retry = 0f;
		var hub = SBHub.Find();
		if ( hub is null ) { _pending = null; _view.Error( "Catalog service disconnected." ); return; }
		var pending = _pending;
		System.Action<JsonObject> receive = reply =>
		{
			if ( _pending != pending ) return;
			if ( !Current() ) { _pending = null; _loaded = null; _started = false; if ( _view.IsValid && !_view.IsDeleting ) _view.Refresh( null ); return; }
			var error = SuperuserMenuHostRows.Text( reply, "error" );
			if ( error == "" )
			{
				// Stay in the existing busy state. Never merge an in-progress snapshot or retry a mutation.
				if ( action == "list" && cursor == 0 && reply["loading"] is not null && reply["loading"].GetValue<bool>() )
				{
					_retry = RealTime.Now + 1.1f;
					return;
				}
				try
				{
					_cursor = SBStatWire.Append( _pending, reply );
					if ( action == "list" && SuperuserHost.IsHostMachine() && reply["local"] is not null && reply["local"].GetValue<bool>() )
						_pending.Items = SBWeaponHost.Catalog();
					// Leave room in the shared command bucket; it refills at one request per second.
					if ( _cursor != 0 && ++_pages >= 4 ) _nextPage = RealTime.Now + 1.1f;
				}
				catch ( Exception e ) { error = e.Message; }
			}
			if ( error != "" ) { _pending = null; _view.Error( error ); return; }
			if ( _cursor != 0 ) return;
			_loaded = _pending;
			_pending = null;
			_view.Refresh( _loaded );
		};
		hub.Records.Request( _node.Module, action, cursor, row, receive, revision, true );
	}
}
