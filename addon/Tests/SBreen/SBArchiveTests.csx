public static class SBArchiveTests
{
	static SBValue Text( string value ) => SBDataValue.Text( value );
	static SBValue Int( int value ) => SBDataValue.Int( value );
	static void Push( SBBuffers buffers, string key, double time, SBValue value, int capacity = 5 )
	{
		if ( buffers.Call( "buffer.push", new List<SBValue> { Text( key ), Int( capacity ), value }, time ).Text != "true" ) throw new Exception( "Push rejected." );
	}

	static string Save( SBArchiveBook book, SBBuffers buffers, long now ) => book.Save( now, buffers, "Recorded π", "case-1", "123", 1.25, 4, "x:*,x:y,,z", "Review" );

	public static List<string> Run()
	{
		var failed = new List<string>();
		var buffers = new SBBuffers( true );
		Push( buffers, "x:y", 2, Text( "overwritten" ) );
		Push( buffers, "x:y", 4, Text( "last\nπ" ) );
		Push( buffers, "x:y", 1.25, Int( 5 ) );
		Push( buffers, "x:y", 1.25, Text( "tie" ) );
		Push( buffers, "x:y", 4.01, Text( "late" ) );
		Push( buffers, "x:y", 1.24, Text( "early" ) );
		Push( buffers, "x:empty", 9, Text( "outside" ) );
		Push( buffers, "unrelated", 3, Text( "private" ) );
		Push( buffers, "z", 3, Text( "" ) );
		var store = new SuperuserMemoryStore();
		var book = new SBArchiveBook( store, "series", true, 100 );
		if ( Save( book, buffers, 100 ) != "" || store.Written.Count != 0 ) failed.Add( "Snapshot committed without a retention policy." );
		if ( !book.Limit( 100, 2, 1, 1 ) ) failed.Add( "Retention policy failed." );
		var first = Save( book, buffers, 100 );
		if ( first == "" ) { failed.Add( "Snapshot commit failed." ); return failed; }
		var path = store.Written[1];
		Push( buffers, "x:y", 3.5, Text( "later write" ) );
		var stale = book;
		book = new SBArchiveBook( store, "series", true, 101 );
		var row = book.Rows[0];
		var text = book.Payload( row, 101 );
		var data = SBArchiveSnapshot.Decode( row, text );
		var stream = data.Stream( "x:y" );
		Transfer( failed, row, text );
		if ( row.Id != first || row.Badge != "Review" || row.Event != "case-1" || row.Target != "123" || row.Title != "Recorded π" || row.Bytes != SBCompiler.Bytes( text ) ) failed.Add( "Metadata or encoded byte size lost after reload." );
		if ( data.Streams.Count != 2 || stream.Count != 3 || data.Stream( "z" ).Count != 1 || stream.At( 0 ) != "5" || stream.At( 1 ) != "tie" || stream.At( 2 ) != "last\nπ" || stream.Time( 2 ) != 4 ) failed.Add( "Inclusive window, isolation, tie order or wraparound changed." );
		if ( stream.Index( 1.24 ) != -1 || stream.Index( 1.25 ) != 1 || stream.Index( 3.99 ) != 1 || stream.Index( 4 ) != 2 ) failed.Add( "Wrong sample bracket." );
		if ( data.Call( "archive.at", new List<SBValue> { Text( "x:y" ), Int( 1 ) } ).Text != "tie" || data.Call( "archive.title", new List<SBValue> { Text( "other" ) } ).Text != "" || data.Call( "archive.start", new List<SBValue> { Text( first ) } ).Text != "1.25" ) failed.Add( "Preview escaped its snapshot or lost sample data." );
		var local = new SBArchiveBook( store, "series", false, 101 );
		if ( local.Rows.Count != 0 || local.Payload( row, 101 ) is not null || local.Purge( 101 ) != 0 || new SBArchiveBook( store, "another", true, 101 ).Rows.Count != 0 ) failed.Add( "Crossed archive scopes." );
		var second = Save( book, buffers, 101 );
		if ( stale.Purge( 101 ) != -1 || store.Read( path ) is null ) failed.Add( "Stale writer removed a live snapshot." );
		store.RefusePrefix = path.Substring( 0, path.LastIndexOf( '/' ) + 1 ) + "index";
		var before = store.Written.Count;
		if ( Save( book, buffers, 102 ) != "" || book.Rows[0].Id != first || store.Read( store.Written[before] ) is not null ) failed.Add( "Index refusal leaked data or evicted an older snapshot." );
		store.RefusePrefix = "";
		store.RefuseDelete = path;
		var third = Save( book, buffers, 103 );
		if ( third == "" || book.Rows.Count != 2 || book.Rows[0].Id != second || book.Payload( row, 103 ) is not null ) failed.Add( "FIFO eviction left a stale entry accessible." );
		store.RefuseDelete = "";
		book = new SBArchiveBook( store, "series", true, 104 );
		if ( !book.Sweep( 104 ) || store.Read( path ) is not null ) failed.Add( "Restart left a retired payload." );
		if ( !book.Sweep( 86501 ) || book.Rows.Count != 1 || book.Rows[0].Id != third ) failed.Add( "Expiry boundary changed after restart." );
		if ( !book.Delete( book.Rows[0], 86502 ) || book.Rows.Count != 0 ) failed.Add( "Single deletion failed." );
		if ( Save( book, buffers, 86503 ) == "" || book.Purge( 86504 ) != 1 || new SBArchiveBook( store, "series", true, 86505 ).Rows.Count != 0 ) failed.Add( "Purge did not survive reload." );
		var folder = path.Substring( 0, path.LastIndexOf( '/' ) );
		foreach ( var name in store.Files( folder ) )
			if ( name.EndsWith( ".stream" ) || store.Read( folder + "/" + name ).Contains( "case-1" ) ) failed.Add( "Storage retained a purged stream or its event link." );
		// A cut directory listing at startup cannot make a later purge overlook an interrupted commit.
		store.Damage( path, text );
		store.HiddenFolder = folder;
		book = new SBArchiveBook( store, "series", true, 86506 );
		store.HiddenFolder = "";
		if ( book.Purge( 86507 ) != 0 || store.Read( path ) is not null ) failed.Add( "Interrupted save survived a subsequent complete purge." );
		Queue( failed );
		Quota( failed );
		Inspector( failed );
		return failed;
	}

	static void Inspector( List<string> failed )
	{
		var store = new SuperuserMemoryStore();
		var book = new SBArchiveBook( store, "series", false, 100 );
		book.Limit( 100, 2, 1, 2 );
		var buffers = new SBBuffers( true );
		Push( buffers, "notes:123", 4, Text( "4:last;4:info;" ) );
		Push( buffers, "notes:123", 1.25, Text( "5:first;7:warning;" ) );
		Push( buffers, "notes:123", 2.5, Text( "not packed" ) );
		Push( buffers, "cue", 2, Text( "private" ) );
		Push( buffers, "notes:456", 3, Text( "6:hidden;" ) );
		var old = book.Save( 101, buffers, "First", "", "123", 1, 4, "", "Check:One" );
		var id = book.Save( 102, buffers, "Second", "", "123", 1, 4, "", "Check:One", "B", "3:a;b;0:;1:π;", "notes:123" );
		if ( old == "" || id == "" ) { failed.Add( "Archive inspector metadata prevented saving." ); return; }
		if ( book.Save( 103, buffers, "Broken", "", "123", 1, 4, "", "Review", "B", "9:wrong;" ) != "" ) failed.Add( "Malformed fields evicted a saved entry." );
		book = new SBArchiveBook( store, "series", false, 104 );
		var rules = "Check*:A".Split( ',' );
		var entry = book.Rows[1];
		if ( book.Capacity != 2097152 || entry.Category( rules ) != "B" || book.Rows[0].Category( rules ) != "A" || entry.Fields.Count != 3
			|| entry.Fields[0] != "a;b" || entry.Fields[1] != "" || entry.Fields[2] != "π" ) failed.Add( "Saved fields, legacy badge mapping or quota did not survive reload." );
		foreach ( var row in book.Rows )
		{
			var events = SBArchiveSnapshot.Events( row, book.Payload( row, 104 ), row.Id == old ? "notes:{target}" : "notes:456", "cue" );
			if ( events.Count != 3 || events[0]["label"].GetValue<string>() != "first" || events[0]["offset"].GetValue<double>() != 0.25
				|| events[0]["tone"].GetValue<string>() != "warning" || events[1]["label"].GetValue<string>() != "Check:One"
				|| events[1]["offset"].GetValue<double>() != 1 || events[2]["label"].GetValue<string>() != "last" )
				failed.Add( "Inspector lost event ordering, time origin, cue or stream isolation." );
		}
		var program = SBCompiler.Compile( "module \"series\" {} on(\"preview.frame\")(delta,action,value) { if archive.cursor()==1.25 { preview.close(); } }" );
		var payload = book.Payload( entry, 104 );
		var wire = SBArchiveWire.Decode( SBArchiveWire.Encode( program.Id, "series.view", program.PreviewSource, entry, payload, 1.25 ) );
		var preview = new SBPreviewRun( wire.Program, wire.Snapshot );
		if ( preview.Frame( 0, "", 0 ) || !preview.Closed || wire.Snapshot.Entry.Fields.Count != 0 ) failed.Add( "Private preview lost the requested position or received index-only fields." );
		var end = SBArchiveWire.Decode( SBArchiveWire.Encode( program.Id, "series.view", program.PreviewSource, entry, payload, 99 ) );
		if ( end.Snapshot.Cursor != 3 ) failed.Add( "Initial offset escaped the archived time range." );
		var linked = SBArchiveWire.Decode( SBArchiveWire.Encode( program.Id, "series.view", program.PreviewSource, entry, payload, 0.125, "notes:123" ) );
		if ( linked.Snapshot.Cursor != 0.375 ) failed.Add( "Linked playback did not seek relative to the earliest sample of an out-of-order stream." );
		if ( SBArchiveWire.Encode( program.Id, "series.view", program.PreviewSource, entry, payload, 0, "missing" ) is not null )
			failed.Add( "Missing cue silently opened an unrelated point in the recording." );
		for ( int i = 0; i < 140; i++ ) Push( buffers, "many", 1.5, Text( "1:x;" ), 256 );
		book.Save( 105, buffers, "Many", "", "", 1, 4, "many,cue", "Marker", "", "", "many" );
		var latest = book.Rows[1];
		var limited = SBArchiveSnapshot.Events( latest, book.Payload( latest, 105 ), "", "cue" );
		if ( limited.Count != 128 || limited[127]["label"].GetValue<string>() != "Marker" ) failed.Add( "Event quota lost the cue or overflowed the inspector." );
	}

	static void Transfer( List<string> failed, SBArchiveEntry row, string payload )
	{
		var program = SBCompiler.Compile( "module \"series\" {} on(\"start\")() { buffer.push(\"private\",1,1); } "
			+ "on(\"preview.frame\")(delta,action,value) { let id=archive.current(); if archive.title(id)==\"Recorded π\" && archive.at(\"x:y\",archive.index(\"x:y\",archive.start(id)))==\"tie\" { preview.close(); } }" );
		var wire = SBArchiveWire.Encode( program.Id, "series.view", program.PreviewSource, row, payload );
		var inbox = new SBArchiveInbox();
		var ticket = Guid.NewGuid();
		var other = Guid.NewGuid();
		var parts = (wire.Length + 63) / 64;
		inbox.Accept( 1, 64, other, 0, 2, wire.Substring( 0, 64 ) );
		string text = null;
		for ( int i = 0; i < parts; i++ )
		{
			var piece = wire.Substring( i * 64, Math.Min( 64, wire.Length - i * 64 ) );
			if ( i == 1 ) inbox.Accept( 2, 64, ticket, 2, parts, piece );
			text = inbox.Accept( 2, 64, ticket, i, parts, piece );
		}
		if ( inbox.Accept( 31, 64, other, 1, 2, "late" ) is not null ) failed.Add( "Expired transfer completed." );
		var received = SBArchiveWire.Decode( text );
		var preview = new SBPreviewRun( received.Program, received.Snapshot );
		if ( received.Permission != "series.view" || preview.Frame( 0, "", 0 ) || !preview.Closed ) failed.Add( "The projected VM did not resolve the private sample after transfer." );
	}

	static void Queue( List<string> failed )
	{
		var buffers = new SBBuffers();
		for ( int i = 0; i < 5; i++ ) Push( buffers, "q", i, Int( i ), 3 );
		var key = new List<SBValue> { Text( "q" ) };
		if ( buffers.Call( "buffer.shift", key, 5 ).Text != "2" || buffers.Call( "buffer.stat", new List<SBValue> { Text( "q" ), Text( "sum" ) }, 5 ).Text != "7" ) failed.Add( "Shift retained a wrapped sample in statistics." );
		Push( buffers, "q", 5, Int( 5 ), 3 );
		for ( int i = 3; i <= 5; i++ ) if ( buffers.Call( "buffer.shift", key, 6 ).Text != i.ToString() ) failed.Add( "FIFO lost a sample." );
		if ( buffers.Size != 0 ) failed.Add( "Queue did not release its key." );
		var pattern = Text( "a*:point" );
		buffers.Call( "buffer.spatial", new List<SBValue> { pattern, Int( 1 ) }, 6 );
		var query = new List<SBValue> { pattern, Int( 1 ), Text( "0,0,0" ), Int( 5 ), Int( 7 ), Int( 1 ) };
		Push( buffers, "a1:point", 6, Text( "1:x;5:0,0,0;" ) );
		Push( buffers, "a2:point", 7, Text( "1:x;5:3,4,0;" ), 2 );
		Push( buffers, "a2:point", 8, Text( "1:x;5:4,4,0;" ), 2 );
		if ( buffers.Call( "buffer.near", query, 8 ).Text != "a2:point" ) failed.Add( "Spatial index lost an earlier boundary sample." );
		query.Add( Int( 7 ) );
		Push( buffers, "a3:point", 8, Text( "1:x;5:3,4,0;" ) );
		Push( buffers, "a2:point", 9, Text( "malformed" ), 2 );
		if ( buffers.Call( "buffer.near", query, 9 ).Text != "" ) failed.Add( "Malformed or retired point matched the query." );
		var before = buffers.Copy();
		buffers.Call( "buffer.clear", new List<SBValue> { Text( "a1:point" ) }, 10 );
		Push( buffers, "a2:point", 10, Text( "1:x;5:0,0,0;" ), 2 );
		if ( before.Size != 3 || before.Call( "buffer.time", new List<SBValue> { Text( "a2:point" ), Int( 1 ) }, 10 ).Text != "9" ) failed.Add( "A copied store followed its original." );
		if ( before.Call( "buffer.near", new List<SBValue> { pattern, Int( 1 ), Text( "0,0,0" ), Int( 5 ), Int( 6 ) }, 60 ).Text != "a1:point,a3:point" ) failed.Add( "A copied store lost its spatial index." );
		var broad = new SBBuffers( true );
		broad.Call( "buffer.spatial", new List<SBValue> { pattern, Int( 1 ) }, 7 );
		Push( broad, "a0:point", 7, Text( "1:x;5:3,4,0;" ), 256 );
		for ( int i = 1; i < SBBuffers.MaxSlots / 256; i++ ) Push( broad, "padding" + i, 7, Int( 1 ), 256 );
		for ( int i = 0; i < 4; i++ ) broad.Call( "buffer.near", query, 8 );
		if ( broad.Call( "buffer.near", query, 8 ).Text != "" || broad.Call( "buffer.near", query, 9 ).Text != "a0:point" ) failed.Add( "A full spatial scan escaped its budget or failed to refill." );
	}

	static void Quota( List<string> failed )
	{
		var store = new SuperuserMemoryStore();
		var book = new SBArchiveBook( store, "size", true, 100 );
		var buffers = new SBBuffers( true );
		book.Limit( 100, 8, 1, 1 );
		var sample = Text( "x".PadRight( 4096, 'x' ) );
		for ( int i = 0; i < 130; i++ ) Push( buffers, "z", 2, sample, 256 );
		var first = Save( book, buffers, 101 );
		var second = Save( book, buffers, 102 );
		if ( first == "" || second == "" || book.Rows.Count != 1 || book.Rows[0].Id != second ) failed.Add( "Byte quota failed to evict the oldest payload." );
		for ( int i = 130; i < 256; i++ ) Push( buffers, "z", 2, sample, 256 );
		if ( Save( book, buffers, 103 ) != "" || book.Rows[0].Id != second ) failed.Add( "Oversized commit replaced a valid payload." );
	}
}
