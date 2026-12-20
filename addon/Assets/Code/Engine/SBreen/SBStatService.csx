/// <summary>One provider lease per catalog. Script effects are staged until the checked command returns.</summary>
public sealed class SBStatService
{
	SBInstance _owner;
	SBStatConfig Config => _owner.Program.Stats;
	string _file;
	string _revision;
	SBStatBook _book;
	SBStatProfile _live;
	List<SBStatItem> _items;
	Dictionary<string, SBStatItem> _catalog = new Dictionary<string, SBStatItem>();
	SuperuserRateLimiter _edits = new SuperuserRateLimiter( 6, 1 );
	float _next;
	bool _leased;
	bool _loading;
	Connection _uploader;
	JsonObject _upload;
	string _request;
	string _subject;
	string _basis;

	public SBStatService( SBInstance owner )
	{
		_owner = owner;
		_file = (owner.Registry ? "" : "local-") + "sbreen-stats-" + Config.Catalog + "-v1";
		_book = SBStatBook.Load( Config.Profiles, owner.State.ReadModuleData( owner.Program.Id, _file ) );
	}

	public void Stop()
	{
		if ( !_leased && !_loading ) return;
		_leased = false;
		_loading = false;
		_items = null;
		_live = null;
		SBWeaponHost.Clear();
	}

	public void Tick( float now )
	{
		if ( _owner.State.IsMigrated || !SuperuserHost.IsHostMachine() ) { Stop(); return; }
		if ( now < _next ) return;
		_next = now + 1f;
		// An empty profile needs only the live scene. Don't index unrelated installed games on idle.
		if ( !_leased && _book.Current.Changes.Count != 0 )
		{
			_loading = true;
			if ( !SBWeaponHost.Discover( _book.Current.Changes, false ) ) return;
		}
		if ( !SBWeaponHost.Loading() ) Refresh();
	}

	void Refresh()
	{
		var items = SBWeaponHost.Catalog();
		if ( _items == items ) return;
		var catalog = new Dictionary<string, SBStatItem>();
		foreach ( var item in items ) catalog.Add( item.Id, item );
		var first = !_leased;
		_book.Rebase( catalog );
		var live = _book.Live( catalog );
		foreach ( var id in live.Changes.Keys.ToList() )
		{
			var issue = SBWeaponHost.Validate( id, live.Changes[id] );
			if ( issue == "" ) continue;
			live.Changes.Remove( id );
			_owner.State.Modules.Scripts.Print( _owner.Program.Id, "Skipped incompatible overrides for " + id + ": " + issue );
		}
		var problem = SBWeaponHost.Apply( live.Changes );
		if ( problem != "" ) throw new Exception( problem );
		_leased = true;
		_loading = false;
		_items = items;
		_catalog = catalog;
		_live = live;
		Changed( first ? "load" : "rebase", "" );
	}

	void Changed( string operation, string id )
	{
		_revision = Guid.NewGuid().ToString( "N" );
		if ( _owner.Listens( "stats.changed" ) )
			_owner.Event( "stats.changed", new List<SBValue> { SBDataValue.Text( operation ), SBDataValue.Text( id ), SBDataValue.Text( _book.Active ) } );
	}

	public static SBStatService Allowed( SuperuserHostState state, Connection caller, string module )
	{
		var actor = SuperuserHostState.PlayerId( caller );
		if ( actor is null || !SuperuserHost.IsHostMachine() || !state.IsReady || state.IsMigrated || state.Resolver is null || state.FindPlayer( actor ) != caller || !state.IsStaff( actor ) ) return null;
		foreach ( var instance in state.Modules.Scripts.Active )
		{
			if ( instance.Failed || instance.Program.Id != module || instance.Stats is null ) continue;
			var config = instance.Program.Stats;
			if ( state.Has( actor, config.Perm ) && state.Dispatcher.OwnerOf( config.Command ) == module && state.Dispatcher.Find( config.Command )?.Disabled == false ) return instance.Stats;
		}
		return null;
	}

	public static SBValue Read( SBInstance module, string name, List<SBValue> args )
	{
		if ( args[0].Text != "weapons" || !module.IsCommand || module.Caller is null || !SuperuserHost.IsHostMachine() ) throw new Exception( "No stat catalog in this context." );
		SBStatService owner = null;
		foreach ( var active in module.State.Modules.Scripts.Active ) if ( !active.Failed && active.Stats is not null ) owner = active.Stats;
		// A synchronous command must not mistake a partial scan for the whole list. Already known
		// weapons remain readable without forcing a complete scan for each individual stat lookup.
		if ( name == "stats.count" || name == "stats.id" || owner is null || !owner._catalog.ContainsKey( args[1].Text ) )
		{
			if ( !SBWeaponHost.Discover( null, false ) )
			{
				Superuser.Refuse( "cancelled", "The weapon catalog is loading. Try again shortly." );
				return name == "stats.count" || name == "stats.fieldCount" ? SBDataValue.Int( 0 ) : SBDataValue.Text( "" );
			}
			if ( owner is not null ) owner.Refresh();
		}
		var items = owner?._items ?? SBWeaponHost.Catalog();
		if ( name == "stats.count" ) return SBDataValue.Int( items.Count );
		if ( name == "stats.id" )
		{
			var index = SuperuserArgumentParser.ReadInteger( args[1].Text );
			return SBDataValue.Text( index >= 0 && index < items.Count ? items[(int)index].Id : "" );
		}
		var id = args[1].Text;
		SBStatItem item = null;
		if ( owner is not null && owner._items is not null )
		{
			if ( owner._catalog.ContainsKey( id ) ) item = owner._catalog[id];
		}
		else foreach ( var entry in items ) if ( entry.Id == id ) { item = entry; break; }
		if ( name == "stats.fieldCount" ) return SBDataValue.Int( item is null ? 0 : item.Fields.Count );
		if ( item is null ) return SBDataValue.Text( "" );
		if ( name == "stats.name" ) return SBDataValue.Text( item.Name );
		if ( name == "stats.category" ) return SBDataValue.Text( item.Category );
		if ( name == "stats.field" )
		{
			var index = SuperuserArgumentParser.ReadInteger( args[2].Text );
			return SBDataValue.Text( index >= 0 && index < item.Fields.Count ? item.Fields[(int)index].Id : "" );
		}
		var field = item.Field( args[2].Text );
		if ( field is null ) return SBDataValue.Text( "" );
		if ( name == "stats.kind" ) return SBDataValue.Text( field.Kind );
		if ( name == "stats.key" ) return SBDataValue.Text( field.Key );
		if ( name == "stats.min" || name == "stats.max" ) return SBDataValue.Text( SuperuserArgumentParser.Format( name == "stats.min" ? field.Min : field.Max ) );
		return SBDataValue.Text( name == "stats.value" && owner?._live is not null ? owner._live.Value( id, field ) : field.Default );
	}

	SBStatItem Require( string id )
	{
		if ( !_catalog.ContainsKey( id ) ) throw new Exception( "Unknown catalog ID. Refresh and select a registered item." );
		return _catalog[id];
	}

	void CheckRevision( string basis )
	{
		if ( basis != _revision ) throw new Exception( "The catalog or active profile changed. Refresh before continuing." );
	}

	void Upload( Connection caller, string operation, string id )
	{
		if ( caller != _uploader || _request != operation || id != _subject || _upload is null ) throw new Exception( "Submit this operation through the editor." );
	}

	public void Execute( Connection caller, SBHandler handler, string name, List<SBValue> args )
	{
		var state = _owner.State;
		if ( !handler.WritesStats || handler.Perm != Config.Perm || state.Invocation is null || state.Invocation.Caller != caller || state.Invocation.Refusal != ""
			|| Allowed( state, caller, _owner.Program.Id ) != this ) throw new Exception( "Stat access denied." );
		if ( !state.Journal.HasWrittenIntent ) throw new Exception( "Could not record this edit in the audit log. No changes were applied." );
		if ( !_edits.Allow( SuperuserHostState.PlayerId( caller ), RealTime.Now, 1 ) ) throw new Exception( "Too many changes. Try again shortly." );
		var op = name.Substring( 6 );
		var id = args[0].Text;
		var complete = op == "scale" || op == "import" || op == "select" || !_catalog.ContainsKey( id ) && (op == "set" || op == "give" || op == "reset");
		if ( SBWeaponHost.Loading() || complete && !SBWeaponHost.Discover( null, false ) )
			throw new Exception( "The weapon catalog is loading. Try again shortly." );
		Refresh();
		if ( _owner.Failed ) throw new Exception( "Catalog unavailable." );
		if ( _uploader is not null )
		{
			CheckRevision( _basis );
			if ( caller != _uploader || handler.QualifiedName != Config.Command || id != _subject || (op == "give") != (_request == "give") )
				throw new Exception( "The editor request no longer matches this action." );
		}
		if ( op == "give" )
		{
			var problem = SBWeaponHost.Give( caller, Require( id ).Id );
			if ( problem != "" ) throw new Exception( problem );
			return;
		}
		var draft = _book.Draft( op, id );
		if ( op == "save" )
		{
			Upload( caller, op, id );
			SuperuserJson.Fields( _upload, "fields", "stats" );
			draft.Current.Patch( Require( id ), SBStatWire.ReadFields( _upload ) );
		}
		else if ( op == "set" )
		{
			var values = new Dictionary<string, string>();
			values.Add( args[1].Text, args[2].Text );
			draft.Current.Patch( Require( id ), values );
		}
		else if ( op == "reset" ) draft.Current.Changes.Remove( Require( id ).Id );
		else if ( op == "import" )
		{
			Upload( caller, op, id );
			SuperuserJson.Fields( _upload, "version,changes", "stats" );
			if ( SuperuserJson.Long( _upload, "version", "stats" ) != 1 ) throw new Exception( "Unsupported export version." );
			var changes = SBStatWire.ReadChanges( _upload );
			foreach ( var target in changes.Keys ) draft.Current.Patch( Require( target ), changes[target] );
		}
		else if ( op == "scale" )
		{
			var keys = args[1].Text;
			var percent = SuperuserArgumentParser.ReadNumber( args[2].Text );
			if ( !Config.Bulk.Values.Contains( keys ) || percent == 0 || percent < Config.MinPercent || percent > Config.MaxPercent ) throw new Exception( "Invalid stat group or percentage." );
			draft.Current.Scale( _live, _items, id, keys, percent );
		}
		else if ( op != "select" && op != "copy" && op != "delete" ) throw new Exception( "Unknown stat action." );
		var live = draft.Live( _catalog );
		// Changing another row or switching profiles must not resurrect an incompatible stored pair.
		foreach ( var target in live.Changes.Keys.ToList() )
		{
			if ( op == "import" || (op == "save" || op == "set") && target == id ) continue;
			if ( op == "scale" && (!_book.Current.Changes.ContainsKey( target ) || draft.Current.Changes[target] != _book.Current.Changes[target]) ) continue;
			if ( SBWeaponHost.Validate( target, live.Changes[target] ) != "" ) live.Changes.Remove( target );
		}
		var text = draft.Save();
		var error = SBWeaponHost.Apply( live.Changes );
		if ( error != "" ) throw new Exception( error );
		var written = false;
		try
		{
			var problem = state.WriteModuleData( _owner.Program.Id, _file, text );
			if ( problem is not null ) throw new Exception( problem );
			written = true;
		}
		finally
		{
			if ( !written && SBWeaponHost.Apply( _live.Changes ) != "" ) _owner.Fail( "Could not restore the previous catalog values." );
		}
		_book = draft;
		_live = live;
		Changed( op, id );
	}

	// The uploaded document is never a command token. Only this caller, action, item and revision can consume it.
	public JsonObject Handle( SuperuserHost host, Connection caller, JsonObject request )
	{
		if ( host.State != _owner.State || Allowed( host.State, caller, _owner.Program.Id ) != this ) throw new Exception( "Catalog access denied." );
		SuperuserJson.Fields( request, "version,op,revision,binding,row", "stats" );
		if ( SuperuserJson.Long( request, "version", "stats" ) != 1 ) throw new Exception( "Unsupported editor protocol." );
		var operation = SuperuserJson.Text( request, "op", 16, "stats" );
		var cursor = SuperuserJson.Long( request, "revision", "stats" );
		var basis = SuperuserJson.Text( request, "binding", 32, "stats" );
		var row = SuperuserJson.Object( request, "row", "stats" );
		if ( operation == "list" && cursor == 0 && row.Count == 0 )
		{
			if ( !SBWeaponHost.Discover( null, true ) )
			{
				_loading = true;
				var waiting = new JsonObject();
				waiting["version"] = JsonValue.Create( 1 );
				waiting["error"] = JsonValue.Create( "" );
				waiting["binding"] = JsonValue.Create( "" );
				waiting["rows"] = new JsonArray();
				waiting["loading"] = JsonValue.Create( true );
				return waiting;
			}
		}
		else if ( SBWeaponHost.Loading() ) throw new Exception( "The weapon catalog is loading. Refresh before continuing." );
		Refresh();
		if ( _owner.Failed ) throw new Exception( "Catalog unavailable." );
		if ( operation != "list" || cursor != 0 ) CheckRevision( basis );
		if ( cursor < 0 || cursor > _items.Count || cursor >= SBStatWire.MaximumItems ) throw new Exception( "Invalid catalog cursor." );
		if ( operation == "list" )
		{
			if ( row.Count != 0 ) throw new Exception( "List requests take no input." );
		}
		else
		{
			if ( cursor != 0 || _uploader is not null ) throw new Exception( "Invalid edit request." );
			SuperuserJson.Fields( row, "id,payload", "stats" );
			var id = SuperuserJson.Text( row, "id", 512, "stats" );
			var payload = SuperuserJson.Object( row, "payload", "stats" );
			var key = "";
			var amount = "0";
			if ( operation == "bulk" )
			{
				SuperuserJson.Fields( payload, "fields", "stats" );
				var fields = SBStatWire.ReadFields( payload );
				if ( fields.Count != 2 || !fields.ContainsKey( "key" ) || !fields.ContainsKey( "percent" ) ) throw new Exception( "Choose a stat group and percentage." );
				key = fields["key"];
				amount = fields["percent"];
			}
			else if ( operation != "import" && operation != "save" && payload.Count != 0 ) throw new Exception( "Unexpected edit payload." );
			var tokens = new List<string> { Config.Command, operation, id, key, amount };
			if ( SuperuserTokenizer.Validate( tokens ) is not null ) throw new Exception( "Invalid edit arguments." );
			_uploader = caller;
			_upload = payload;
			_request = operation;
			_subject = id;
			_basis = basis;
			try
			{
				var result = SuperuserCommandRunner.Run( _owner.State, host, caller, SuperuserTokenizer.Join( tokens, 0 ) );
				if ( result.Outcome != "success" ) throw new Exception( result.Message );
			}
			finally { _uploader = null; _upload = null; _request = null; _subject = null; _basis = null; }
			if ( Allowed( _owner.State, caller, _owner.Program.Id ) != this ) throw new Exception( "Stat access changed." );
		}
		// The authorized listen host already owns this exact snapshot. Don't serialize thousands of fields
		// only to immediately parse them back into the same scene through the local transport.
		var local = operation == "list" && cursor == 0 && caller == Connection.Local;
		var reply = Snapshot( (int)cursor, operation == "list" && !local );
		if ( local ) reply["local"] = JsonValue.Create( true );
		return reply;
	}

	JsonObject Snapshot( int cursor, bool includeCatalog )
	{
		var reply = new JsonObject();
		reply["version"] = JsonValue.Create( 1 );
		reply["error"] = JsonValue.Create( "" );
		reply["binding"] = JsonValue.Create( _revision );
		if ( cursor == 0 )
		{
			reply["active"] = JsonValue.Create( _book.Active );
			reply["profiles"] = SuperuserJson.TextArray( _book.Names );
			reply["changes"] = SBStatWire.Changes( _live.Changes );
		}
		// An accepted mutation carried the exact catalog revision. Only send its new deltas.
		var remaining = includeCatalog ? SBHub.MaxParts * SBHub.Chunk - 1024 - reply.ToJsonString().Length : 0;
		var rows = new JsonArray();
		while ( includeCatalog && cursor < _items.Count && rows.Count < 24 )
		{
			var row = SBStatWire.Item( _items[cursor] );
			remaining -= row.ToJsonString().Length + 1;
			if ( remaining < 0 )
			{
				if ( rows.Count == 0 ) throw new Exception( "Catalog item exceeds the transfer limit." );
				break;
			}
			rows.Add( row );
			cursor++;
		}
		reply["rows"] = rows;
		reply["next"] = JsonValue.Create( cursor == _items.Count ? 0 : cursor );
		return reply;
	}
}
