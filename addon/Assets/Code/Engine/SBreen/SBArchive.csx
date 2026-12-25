/// <summary>Module-scoped storage. Observer callbacks can commit their own buffers, never read the archive or delegate a viewer.</summary>
public sealed class SBArchive
{
	SBInstance _script;
	SuperuserHostState _state;
	SBArchiveBook _book;
	SBArchiveBook Book => _book ??= new SBArchiveBook( _script.ArchiveStore(), _script.Program.Id, _script.Registry, SuperuserHostState.Now() );
	SuperuserRateLimiter _writes = new SuperuserRateLimiter( 12, 2 );
	SuperuserRateLimiter _views = new SuperuserRateLimiter( 3, 0.5 );
	SuperuserRateLimiter _details = new SuperuserRateLimiter( 6, 2 );
	public int Capacity => Book.Capacity;
	List<SBArchiveTransfer> _outgoing = new List<SBArchiveTransfer>();
	long _sweep;

	public SBArchive( SBInstance script )
	{
		_script = script;
		_state = script.State;
	}

	SuperuserHost Host()
	{
		if ( !_script.Enabled( "" ) || !_state.IsReady || _state.IsMigrated || !SuperuserHost.IsHostMachine() ) return null;
		var host = SuperuserHost.Find( Game.ActiveScene );
		return host is not null && host.State == _state && !host.Scene.IsLoading ? host : null;
	}

	string Actor( Connection viewer, string permission )
	{
		var id = SuperuserHostState.PlayerId( viewer );
		if ( id is null || _state.FindPlayer( id ) != viewer || !viewer.IsActive && !viewer.IsHost || string.IsNullOrEmpty( permission )
			|| !SBDataValue.LocalPermission( _script.Program, permission ) || !_state.IsStaff( id ) || !_state.Has( id, permission )
			|| !_state.Has( id, SuperuserPermissions.AuditRead ) ) return null;
		return id;
	}

	bool Visible( SBArchiveEntry row, long now ) => Book.Current( row, now ) && (row.Target == "" || !_state.Vanish.IsVanished( row.Target ));

	public List<SBArchiveEntry> List( Connection viewer, string permission )
	{
		var result = new List<SBArchiveEntry>();
		if ( Host() is null || Actor( viewer, permission ) is null ) return result;
		var now = SuperuserHostState.Now();
		var rows = Book.Rows;
		for ( int i = rows.Count - 1; i >= 0; i-- ) if ( Visible( rows[i], now ) ) result.Add( rows[i] );
		return result;
	}

	public SBArchiveEntry Linked( Connection viewer, string eventId, string permission )
	{
		if ( string.IsNullOrEmpty( eventId ) || Host() is null || Actor( viewer, permission ) is null ) return null;
		var now = SuperuserHostState.Now();
		var rows = Book.Rows;
		for ( int i = rows.Count - 1; i >= 0; i-- ) if ( rows[i].Event == eventId && Visible( rows[i], now ) ) return rows[i];
		return null;
	}

	SBArchiveEntry Find( string id, long now )
	{
		foreach ( var row in Book.Rows ) if ( row.Id == id && Visible( row, now ) ) return row;
		return null;
	}

	void Changed()
	{
		_state.Menu.Bump( "audit" );
		_state.Menu.Bump( "profile" );
	}

	public void Tick()
	{
		if ( _outgoing.Count == 0 && RealTime.NowDouble < _sweep ) return;
		var host = Host();
		if ( host is null ) { _outgoing.Clear(); return; }
		var now = SuperuserHostState.Now();
		if ( RealTime.NowDouble >= _sweep )
		{
			var count = Book.Rows.Count;
			var clean = Book.Sweep( now );
			_sweep = (long)RealTime.NowDouble + (clean ? 60 : 2);
			if ( count != Book.Rows.Count ) Changed();
		}
		for ( int i = _outgoing.Count - 1; i >= 0; i-- )
		{
			var item = _outgoing[i];
			if ( !_script.Enabled( item.Gate ) || Actor( item.Viewer, item.Permission ) is null || Find( item.Entry.Id, now ) != item.Entry || item.Finished( host ) ) _outgoing.RemoveAt( i );
		}
	}

	public JsonArray Events( Connection viewer, string permission, string subject, string id, string fallback, string cue )
	{
		var actor = Host() is null ? null : Actor( viewer, permission );
		var now = SuperuserHostState.Now();
		var entry = actor is null ? null : Find( id, now );
		if ( entry is null || subject != "" && entry.Target != subject ) throw new Exception( "Record unavailable." );
		if ( !_details.Allow( actor, RealTime.NowDouble, 1 ) ) throw new Exception( "Too many requests. Try again shortly." );
		return SBArchiveSnapshot.Events( entry, Book.Payload( entry, now ), fallback, cue );
	}

	bool Open( SuperuserHost host, SBArchiveEntry entry, long now, double offset, string cue )
	{
		var viewer = _script.Caller;
		if ( _script.Program.PreviewSource == "" || !_views.Allow( "module", RealTime.NowDouble, 1 ) ) return false;
		foreach ( var item in _outgoing ) if ( item.Viewer == viewer ) return false;
		if ( _outgoing.Count >= 3 ) return false;
		var text = SBArchiveWire.Encode( _script.Program.Id, _script.Permission, _script.Program.PreviewSource, entry, Book.Payload( entry, now ), offset, cue, SuperuserReplayMap.Fingerprint( host.Scene ) );
		if ( text is null ) return false;
		if ( Connection.Local is not null && viewer.Id == Connection.Local.Id ) return SBArchiveTransfer.Show( host.Scene, text );
		_outgoing.Add( new SBArchiveTransfer { Viewer = viewer, Permission = _script.Permission, Gate = _script.Gate, Entry = entry, Payload = text } );
		return true;
	}

	public SBValue Call( string name, List<SBValue> args, SBBuffers buffers )
	{
		var host = Host();
		var command = _script.IsCommand;
		var query = _script.EventName == "ui.query" && _script.Query is not null;
		var actor = host is null || !command && !query ? null : Actor( _script.Caller, query ? _script.Query.Permission : _script.Permission );
		var now = SuperuserHostState.Now();
		if ( name == "archive.save" || name == "archive.limit" )
		{
			var allowed = host is not null && !query && (command ? actor is not null : _script.EventName != "") && _writes.Allow( "commit", RealTime.NowDouble, 1 );
			if ( name == "archive.limit" )
			{
				if ( !allowed ) return SBDataValue.Bool( false );
				var before = Book.Rows.Count;
				var ok = Book.Limit( now, SuperuserArgumentParser.ReadInteger( args[0].Text ), SuperuserArgumentParser.ReadInteger( args[1].Text ), SuperuserArgumentParser.ReadInteger( args[2].Text ) );
				if ( before != Book.Rows.Count ) Changed();
				return SBDataValue.Bool( ok );
			}
			var target = args[2].Text;
			if ( !allowed || target != "" && _state.Vanish.IsVanished( target ) ) return SBDataValue.Text( "" );
			var id = Book.Save( now, buffers, args[0].Text, args[1].Text, target, SuperuserArgumentParser.ReadNumber( args[3].Text ),
				SuperuserArgumentParser.ReadNumber( args[4].Text ), args[5].Text, args.Count > 6 ? args[6].Text : "", args.Count > 7 ? args[7].Text : "",
				args.Count > 8 ? args[8].Text : "", args.Count > 9 ? args[9].Text : "", SuperuserReplayMap.Key( host.Scene ) );
			if ( id != "" ) Changed();
			return SBDataValue.Text( id );
		}
		if ( name == "archive.size" || name == "archive.id" )
		{
			var index = name == "archive.id" ? SuperuserArgumentParser.ReadInteger( args[0].Text ) : -1L;
			int count = 0;
			if ( actor is not null )
			{
				var rows = Book.Rows;
				for ( int i = rows.Count - 1; i >= 0; i-- ) if ( Visible( rows[i], now ) && count++ == index ) return SBDataValue.Text( rows[i].Id );
			}
			return name == "archive.size" ? SBDataValue.Int( count ) : SBDataValue.Text( "" );
		}
		if ( name == "archive.purge" )
		{
			if ( !command || actor is null || _state.Resolver.RankGroup( actor ) != SuperuserGroup.OwnerId || !_writes.Allow( "manage", RealTime.NowDouble, 1 ) ) return SBDataValue.Int( -1 );
			var count = Book.Purge( now );
			if ( count != 0 ) Changed();
			return SBDataValue.Int( count );
		}
		var row = actor is null ? null : Find( args[0].Text, now );
		if ( SBArchiveCatalog.Metadata( name ) ) return SBArchiveEntry.Field( name, row );
		if ( !command || row is null ) return SBDataValue.Bool( false );
		if ( name == "archive.open" ) return SBDataValue.Bool( Open( host, row, now, args.Count > 1 ? SuperuserArgumentParser.ReadNumber( args[1].Text ) : 0,
			args.Count > 2 ? args[2].Text : "" ) );
		if ( name == "archive.delete" )
		{
			var removed = _writes.Allow( "manage", RealTime.NowDouble, 1 ) && Book.Delete( row, now );
			if ( removed ) Changed();
			return SBDataValue.Bool( removed );
		}
		throw new Exception( "Unsupported archive operation." );
	}
}
