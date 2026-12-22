public sealed class SBDesignAssignmentTests
{
	SBDesignBook _book;
	SBDesignSession _session;
	SBDesignPublication _live;
	string _disk, _request;
	int _writes;
	List<string> _failures = new List<string>();

	static SBDesignSchema Schema()
	{
		var schema = new SBDesignSchema { Module = "store", Version = "1.0.0" };
		schema.Add( "@groups:int:0:12=0;@route.*.match:text:64=;@route.*.destination:design=;!enabled|Show prices:bool=true;layer.*.label|Layer name:text:32=" );
		schema.Preset( "Standard", "{\"layer.0.label\":\"standard\"}" );
		schema.Preset( "Blue", "{\"layer.0.label\":\"blue\"}" );
		return schema;
	}

	void Edit( string op, string key = "", string value = "" )
	{
		_session.Begin();
		_session.Edit( op, key, value );
	}

	void Commit( string op, string name = "" )
	{
		_request = null;
		Edit( op, name );
		if ( _request is null ) throw new Exception( op + ": " + _session.Info( "status" ) );
		var edit = new SBDesignEdit( _book.Schema, _request );
		var before = _writes;
		if ( _book.Commit( edit, text => { _disk = text; _writes++; return null; } ) )
		{
			var prior = _live;
			_live = new SBDesignPublication( _book, prior, text => SBDesignTests.Pieces( text ) );
			SBDesignTests.Live( _session, _live.Parts( prior.Ids ) );
		}
		if ( _writes != before + 1 ) _failures.Add( "Expected one atomic write for " + op );
		SBDesignTests.Send( _session, new SBDesignWire( _book, "", edit ).Editor( true ) );
	}

	void Exercise()
	{
		var schema = Schema();
		_book = new SBDesignBook( schema );
		_session = new SBDesignSession( schema );
		_live = new SBDesignPublication( _book, null, text => SBDesignTests.Pieces( text ) );
		SBDesignTests.Live( _session, _live.Parts( null ) );
		SBDesignTests.Send( _session, new SBDesignWire( _book, "", null ).Editor( true ) );
		_session.Send = request => _request = request;
		Edit( "set", "layer.0.label", new string( 'X', 33 ) );
		if ( _session.Info( "status" ) != "Layer name can have up to 32 characters." ) _failures.Add( "Length validation did not name the field as shown." );
		if ( _session.PreviewImport( "{\"enabled\":\"false\"}" ) != "Show prices" ) _failures.Add( "Import preview did not use the supplied caption." );
		Edit( "set", "layer.0.label", "special" );
		Edit( "set", "groups", "1" );
		Edit( "set", "route.0.match", "76561198000000001" );
		Edit( "set", "route.0.destination", "VIP" );
		if ( _session.Export().Contains( "route." ) || _session.Export().Contains( "765611" ) || _session.Export().Contains( "groups" ) ) _failures.Add( "Assignments appeared in a portable export." );
		Commit( "save", "VIP" );
		if ( _disk.Contains( "765611" ) || _session.Info( "sharedDirty" ) != "true" || _session.Info( "unsaved" ) != "false" || !_session.Info( "usage" ).Contains( "765611" ) ) _failures.Add( "Private save wrote assignments, lost a pending usage or mixed dirty flags." );
		if ( _session.Info( "liveUsage" ) != "" ) _failures.Add( "Pending assignment already looked live." );
		Commit( "apply" );
		if ( _book.Name != "Standard" || _book.Active.Get( "layer.0.label" ) != "standard" || _book.Current.Get( "groups" ) != "1" || _session.Info( "sharedDirty" ) != "false" || _session.Info( "unpublished" ) != "false" ) _failures.Add( "Applying assignments replaced the default or ignored a saved target." );
		Edit( "load", "Blue" );
		Edit( "load", "VIP" );
		if ( _session.Import( "{\"layer.0.label\":\"new\",\"groups\":\"0\",\"route.0.match\":\"intruder\"}" ) != "" || _session.Draft.Get( "route.0.match" ) != "76561198000000001" || _session.Draft.Get( "groups" ) != "1" ) _failures.Add( "Loading or importing replaced assignments." );
		Edit( "new" );
		if ( _session.Draft.Get( "route.0.destination" ) != "VIP" || _session.Draft.Get( "layer.0.label" ) != "" ) _failures.Add( "New cleared the shared assignments." );
		Edit( "undo" );
		Edit( "reset" );
		Edit( "undo" );
		if ( _session.Draft.Get( "layer.0.label" ) != "new" || _session.Info( "name" ) != "VIP" ) _failures.Add( "New or Reset could not be undone." );
		Commit( "publish" );
		if ( _session.Info( "active" ) != "Standard" || _session.Find( "VIP", false ).Get( "layer.0.label" ) != "new" || _session.Active.Get( "route.0.match" ) != "76561198000000001" ) _failures.Add( "Publishing a role design replaced the default or lost assignments." );
		if ( _book.Saved["VIP"].Get( "layer.0.label" ) != "new" || _session.Info( "unsaved" ) != "false" || _session.Info( "published" ) != "Standard,VIP" ) _failures.Add( "The latest publication did not reach the library or live picker." );
		Edit( "set", "route.0.match", "someone else" );
		Edit( "set", "layer.0.label", "updated" );
		Commit( "update" );
		if ( _book.Name != "Standard" || _book.Shared.Get( "route.0.match" ) != "76561198000000001" || _book.Links["VIP"].Get( "layer.0.label" ) != "updated" || _session.Info( "sharedDirty" ) != "true" || _session.Info( "unsaved" ) != "true" ) _failures.Add( "A live-only update committed assignment edits, or discarded the private draft." );
		Edit( "set", "route.0.match", "76561198000000001" );
		Commit( "rename", "Member" );
		if ( _book.Links.ContainsKey( "VIP" ) || _book.Links["Member"].Get( "layer.0.label" ) != "updated" || _book.Saved["Member"].Get( "layer.0.label" ) != "new" || _session.Draft.Get( "route.0.destination" ) != "Member" ) _failures.Add( "Rename lost a reference or published private changes." );
		_request = null;
		Edit( "delete", "Member" );
		if ( _request is not null || !_session.Info( "status" ).Contains( "76561198000000001" ) ) _failures.Add( "Delete did not name affected users." );
		try { _book.Commit( SBDesignTests.Edit( _book, "delete", "Member", null ), text => null ); _failures.Add( "Host allowed deleting a referenced design." ); }
		catch ( Exception error ) { if ( !error.Message.Contains( "76561198000000001" ) ) _failures.Add( error.Message ); }
		Edit( "set", "route.0.match", "pending" );
		Commit( "default", "Member" );
		if ( !_session.Info( "liveUsage" ).Contains( "Default" ) || _session.Info( "liveUsage" ).Contains( "pending" ) || !_session.Info( "usage" ).Contains( "pending" ) || _session.Info( "sharedDirty" ) != "true" ) _failures.Add( "Changing the default published unconfirmed assignments." );
		Commit( "rename", "Paid" );
		var restored = new SBDesignBook( schema );
		restored.Load( _disk );
		if ( restored.Name != "Paid" || restored.Shared.Get( "route.0.destination" ) != "Paid" || restored.Active.Values.ContainsKey( "groups" ) || restored.Links["Paid"].Get( "layer.0.label" ) != "updated" || restored.Saved["Paid"].Values.ContainsKey( "route.0.match" ) ) _failures.Add( "Default rename did not persist independently of the private copy." );
		Edit( "load", "Blue" );
		Edit( "live", "Paid" );
		if ( _session.Draft.Get( "layer.0.label" ) != "updated" || _session.Draft.Get( "route.0.match" ) != "pending" || _session.Find( "@active", true ).Get( "route.0.match" ) != "76561198000000001" ) _failures.Add( "Reopening a live copy lost pending assignments or loaded a stale private version." );
		Edit( "set", "layer.0.label", "final" );
		Commit( "release" );
		if ( _session.Info( "published" ) != "Paid" || _session.Info( "unpublished" ) != "false" || _book.Shared.Get( "route.0.match" ) != "pending" || _book.Links["Paid"].Get( "layer.0.label" ) != "final" || _book.Saved["Paid"].Get( "layer.0.label" ) != "final" ) _failures.Add( "One release did not update default, links and library together." );
		Edit( "set", "layer.0.label", "private" );
		Commit( "save" );
		Edit( "live", "Paid" );
		var prior = _book.Published;
		Commit( "release" );
		Edit( "load", "Paid" );
		if ( _session.Draft.Get( "layer.0.label" ) != "final" || _book.Published != prior ) _failures.Add( "Restoring a private copy changed the live revision or left stale data in the library." );
		Edit( "load", "Blue" );
		Edit( "set", "route.0.destination", "Blue" );
		Commit( "release" );
		if ( _book.Name != "Blue" || _book.Shared.Get( "route.0.destination" ) != "Blue" || _book.Active.Get( "layer.0.label" ) != "blue" ) _failures.Add( "An assigned design could not become the default in one release." );
		var edit = SBDesignTests.Edit( restored, "default", "Before", schema.Initial() );
		try { restored.Commit( edit, text => "disk full" ); _failures.Add( "A failed assignment publication succeeded." ); } catch ( Exception error ) { if ( error.Message != "disk full" ) _failures.Add( error.Message ); }
		if ( restored.Name != "Paid" || restored.Shared.Get( "route.0.destination" ) != "Paid" ) _failures.Add( "Failed publish tore the assignment list." );
	}

	public static List<string> Run()
	{
		var test = new SBDesignAssignmentTests();
		test.Exercise();
		var first = new SBDesignBook( Schema() );
		var vip = first.Schema.Presets["Blue"].Copy();
		vip.Set( "route.0.destination", "VIP" );
		vip.Set( "route.0.match", "owner" );
		first.Commit( SBDesignTests.Edit( first, "save", "VIP", vip ), text => null );
		first.Commit( SBDesignTests.Edit( first, "publish", "VIP", vip ), text => null );
		if ( first.Name != "Standard" || first.Active.Get( "layer.0.label" ) != "standard" || first.Links["VIP"].Get( "layer.0.label" ) != "blue" ) test._failures.Add( "A first role-specific publish became everyone's default." );
		var old = new SBDesignBook( Schema() );
		old.Load( "{\"v\":1,\"revision\":2,\"name\":\"Standard\",\"active\":0,\"links\":[{\"name\":\"VIP\",\"id\":1}],\"saved\":[{\"name\":\"VIP\",\"id\":1}],\"documents\":[{\"groups\":\"1\",\"route.0.match\":\"staff\",\"route.0.destination\":\"VIP\"},{\"layer.0.label\":\"red\",\"route.0.match\":\"ignored\"}]}" );
		if ( old.Shared.Get( "route.0.match" ) != "staff" || old.Active.Values.Count != 0 || old.Links["VIP"].Values.Count != 1 || old.Saved["VIP"].Values.ContainsKey( "route.0.match" ) ) test._failures.Add( "Legacy assignments were not isolated from private rows." );
		return test._failures;
	}
}
