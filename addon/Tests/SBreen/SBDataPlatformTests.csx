public static class SBDataPlatformTests
{
	public static List<string> Run()
	{
		var failures = Fields();
		failures.AddRange( Tables() );
		failures.AddRange( Sync() );
		failures.AddRange( Shadow() );
		Reconnect( failures );
		failures.AddRange( Limits() );
		return failures;
	}

	static void Reconnect( List<string> failures )
	{
		var host = new SBDataScenario( "" );
		var id = SBDataScenario.Alice;
		var feed = host.Feed;
		var first = new Guid( "00000000-0000-0000-0000-000000000001" );
		feed.Connect( id, first );
		host.View( id ).Ticket = first;
		var self = new SBValue( "player", id );
		feed.Set( "sync.setFor", new List<SBValue> { self, SBDataValue.Text( "old" ), SBDataValue.Text( "previous_session" ) } );
		var fresh = new SBSyncView { Viewer = id, Ticket = new Guid( "00000000-0000-0000-0000-000000000002" ) };
		feed.Connect( id, fresh.Ticket );
		feed.Set( "sync.setFor", new List<SBValue> { self, SBDataValue.Text( "new" ), SBDataValue.Text( "new_join" ) } );
		feed.Connect( id, fresh.Ticket );
		feed.Views[id] = fresh;
		fresh.Refresh( feed );
		var packet = fresh.Packet( feed );
		if ( !packet.Contains( "new_join" ) || packet.Contains( "previous_session" ) ) failures.Add( "reconnect did not isolate the new join from the old connection" );
	}

	public static List<string> Shadow()
	{
		var failures = new List<string>();
		var host = new SBDataScenario( "on(\"join\")(p){print(sync.set(\"notice\",\"ok\"))}" );
		host.Join();
		if ( string.Join( ",", host.Printed ) != "true" ) failures.Add( "ordinary transient key rejected" );
		try
		{
			SBCompiler.Compile( SBDataScenario.Header + "on(\"start\")(){sync.set(\"notes\",\"leak\")}" );
			failures.Add( "transient key shadowed private field" );
		}
		catch ( Exception e ) { if ( !e.Message.Contains( "Transient keys must not shadow declared data fields." ) ) failures.Add( e.Message ); }
		return failures;
	}

	public static List<string> Fields()
	{
		var failures = new List<string>();
		var host = new SBDataScenario( "on(\"join\")(p){ print(data.get(p,\"coins\")); data.set(p,\"coins\",10); print(data.add(p,\"coins\",2)); "
			+ "print(data.reset(p,\"coins\")); data.setServer(\"round\",7); data.addServer(\"round\",2); print(data.server(\"round\")); data.set(p,\"coins\",25) } "
			+ "on(\"data.changed\")(p,field){print(field);print(data.get(p,\"coins\"))}" );
		host.Join();
		var saved = host.Feed.Players;
		var locals = new Dictionary<string, SBValue>();
		locals["p"] = new SBValue( "player", saved.ChangedId );
		locals["field"] = SBDataValue.Text( saved.ChangedField );
		SBVm.Run( host.Program.Events[1], locals, host );
		if ( string.Join( ",", host.Printed ) != "4,12,4,9,coins,25" ) failures.Add( "unexpected field values: " + string.Join( ",", host.Printed ) );
		var json = saved.Document.ToJsonString();
		var removed = new SBDataBook( new SBDataSchema(), "player", json );
		var back = new SBDataBook( host.Program.Data, "player", removed.Document.ToJsonString() );
		if ( back.Get( SBDataScenario.Alice, back.Field( "coins" ) ).Text != "25" ) failures.Add( "removed field disappeared" );
		var changed = SBCompiler.Compile( "module \"banktest\" {} data player {coins:string=\"new\"}" );
		var reset = new SBDataBook( changed.Data, "player", json );
		if ( reset.Resets.Count != 1 || reset.Get( SBDataScenario.Alice, reset.Field( "coins" ) ).Text != "new" ) failures.Add( "changed type did not reset" );
		var again = new SBDataBook( changed.Data, "player", reset.Document.ToJsonString() );
		if ( again.Resets.Count != 0 ) failures.Add( "type change logged twice" );
		var rollback = new SBDataBook( host.Program.Data, "player", reset.Document.ToJsonString() );
		if ( rollback.Get( SBDataScenario.Alice, rollback.Field( "coins" ) ).Text != "25" ) failures.Add( "previous column lost on rollback" );
		return failures;
	}

	public static List<string> Tables()
	{
		var failures = new List<string>();
		var host = new SBDataScenario( "on(\"join\")(p){ let a=db.insert(\"houses\"); let b=db.insert(\"houses\"); db.set(\"houses\",a,\"owner\",\"blue\"); "
			+ "db.set(\"houses\",b,\"owner\",\"blue\"); db.set(\"houses\",a,\"price\",9); db.set(\"houses\",b,\"price\",11); "
			+ "print(db.get(\"houses\",a,\"price\")); print(db.count(\"houses\")); print(db.id(\"houses\",1)); print(db.find(\"houses\",\"owner\",\"blue\")); "
			+ "print(db.next(\"houses\",\"owner\",\"blue\",a)); print(db.top(\"houses\",\"price\")); print(db.delete(\"houses\",a)); print(db.has(\"houses\",a)); "
			+ "print(db.find(\"houses\",\"owner\",\"blue\")); print(db.clear(\"houses\")); print(db.insert(\"houses\")) }" );
		host.Join();
		if ( string.Join( ",", host.Printed ) != "9,2,2,1,2,2,true,false,2,1,3" ) failures.Add( "unexpected query result: " + string.Join( ",", host.Printed ) );
		var restored = new SBDataBook( host.Program.Data, "houses", host.Table.Document.ToJsonString() );
		if ( restored.Ids.Count != 1 || restored.Ids[0] != "3" || restored.Db( "db.insert", new List<SBValue>() ).Text != "4" ) failures.Add( "rows or sequence did not survive" );
		return failures;
	}

	public static List<string> Sync()
	{
		var failures = new List<string>();
		var host = new SBDataScenario( "on(\"join\")(p){data.set(p,\"coins\",77); data.set(p,\"notes\",\"host_secret\"); data.set(p,\"title\",\"mayor\"); "
			+ "sync.set(\"banner\",\"public\");sync.setFor(p,\"message\",\"private\")}" );
		host.Join();
		var feed = host.Feed;
		var alice = host.View( SBDataScenario.Alice );
		var bob = host.View( SBDataScenario.Bob );
		var mine = alice.Packet( feed );
		var others = bob.Packet( feed );
		if ( mine.Contains( "host_secret" ) || mine.Contains( "notes" ) || !mine.Contains( "private" ) || !mine.Contains( "public" ) || !mine.Contains( "77" ) ) failures.Add( "owner packet: " + mine );
		if ( others.Contains( "host_secret" ) || others.Contains( "notes" ) || others.Contains( "77" ) || others.Contains( "private" ) || others.Contains( "staff_secret" ) || others.Contains( "granted" ) || !others.Contains( "mayor" ) ) failures.Add( "audience: " + others );
		host.Cache.Apply( mine );
		var self = new SBValue( "player", SBDataScenario.Alice );
		if ( host.Call( "sync.get", new List<SBValue> { SBDataValue.Text( "coins" ) }, null ).Text != "77"
			|| host.Call( "sync.of", new List<SBValue> { self, SBDataValue.Text( "title" ) }, null ).Text != "mayor"
			|| host.Call( "sync.server", new List<SBValue> { SBDataValue.Text( "round" ) }, null ).Text != "1" ) failures.Add( "client typed reads" );
		if ( alice.Packet( feed ) is not null || bob.Packet( feed ) is not null ) failures.Add( "unchanged fields sent twice" );
		foreach ( var value in new string[] { "first", "final" } ) host.Call( "data.set", new List<SBValue> { self, SBDataValue.Text( "title" ), SBDataValue.Text( value ) }, null );
		var delta = bob.Packet( feed );
		if ( !delta.Contains( "final" ) || delta.Contains( "first" ) || delta.Contains( "round" ) ) failures.Add( "not a coalesced delta" );
		bob.Staff = true;
		bob.Permissions.Add( "banktest.read" );
		bob.Refresh( feed );
		bob.Staff = false;
		var cache = new SBSyncCache();
		var granted = bob.Packet( feed );
		cache.Apply( granted );
		if ( granted.Contains( "staff_secret" ) || cache.Read( "", "permitted" ) != "granted" ) failures.Add( "wrong grants at send time" );
		bob.Staff = true;
		bob.Refresh( feed );
		cache.Apply( bob.Packet( feed ) );
		if ( cache.Read( "", "confidential" ) != "staff_secret" ) failures.Add( "staff promotion" );
		bob.Staff = false;
		bob.Permissions.Clear();
		bob.Refresh( feed );
		var revoked = bob.Packet( feed );
		cache.Apply( revoked );
		if ( revoked.Contains( "staff_secret" ) || revoked.Contains( "granted" ) || cache.Read( "", "confidential" ) != "" || cache.Read( "", "permitted" ) != "" ) failures.Add( "demotion left private data" );
		return failures;
	}

	public static List<string> Limits()
	{
		var failures = new List<string>();
		var host = new SBDataScenario( "" );
		try { host.Call( "sync.set", new List<SBValue> { SBDataValue.Text( "notes" ), SBDataValue.Text( "private" ) }, null ); failures.Add( "transient override accepted" ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "distinct" ) ) failures.Add( e.Message ); }
		try { SBDataField.Scalar( "number", new SBValue( "number", "NaN" ) ); failures.Add( "nonfinite value accepted" ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "Invalid" ) ) failures.Add( e.Message ); }
		for ( var i = 0; i < 64; i++ ) host.Feed.Set( "sync.set", new List<SBValue> { SBDataValue.Text( "k" + i ), SBDataValue.Int( i ) } );
		if ( host.Feed.Set( "sync.set", new List<SBValue> { SBDataValue.Text( "more" ), SBDataValue.Int( 0 ) } ).Text != "false" ) failures.Add( "transient quota not enforced" );
		return failures;
	}
}
