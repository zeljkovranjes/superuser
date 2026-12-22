public static class SBDesignResumeTests
{
	static SBDesignSchema Schema( string version, string fields )
	{
		var schema = new SBDesignSchema { Module = "example", Version = version };
		schema.Add( fields );
		return schema;
	}

	static void Queue( SBDesignSession session, string text )
	{
		var tag = Guid.NewGuid().ToString( "N" );
		var parts = SBDesignTests.Pieces( text );
		for ( int i = 0; i < parts.Count; i++ ) session.Part( i, parts.Count, tag + parts[i] );
	}

	static SBDesignSession Open( SBDesignDrafts drafts, SBDesignBook book )
	{
		var client = new SBDesignSession( book.Schema );
		client.Attach( drafts );
		var parts = new SBDesignPublication( book, null, text => SBDesignTests.Pieces( text ) ).Parts( null );
		for ( int i = 0; i < parts.Count; i++ ) client.Part( i, parts.Count, parts[i] );
		drafts.Tick();
		return client;
	}

	static void Allow( SBDesignDrafts drafts, SBDesignBook book, SBDesignSession session )
	{
		Queue( session, new SBDesignWire( book, "", null ).Editor( true ) );
		drafts.Tick();
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		var drafts = new SBDesignDrafts();
		var fields = "width:int:10:900=100;name:text:32=";
		var book = new SBDesignBook( Schema( "1.0.9", fields ) );
		var options = new Dictionary<string, string> { ["width"] = "200" };
		book.Seed( options );
		var session = Open( drafts, book );
		Allow( drafts, book, session );
		session.Edit( "set", "name", "private" );
		var privateList = new SBDesignWire( book, "Chat", null ).Editor( true );
		Queue( session, privateList );
		Queue( session, SBDesignWire.Closed );
		drafts.Tick();
		if ( session.Draft.Get( "name" ) != "" || session.Info( "chatbox" ) != "" || session.Recovery != "" ) failures.Add( "Withdrawn manager saw the suspended draft or stale private data." );
		Allow( drafts, book, session );
		if ( session.Draft.Get( "name" ) != "private" || session.Info( "dirty" ) != "true" ) failures.Add( "Vanishing destroyed an unsaved draft." );
		session.Suspend();
		options["width"] = "350";
		book.Seed( options );
		var fresh = Open( drafts, book );
		if ( fresh.Draft.Get( "name" ) != "" ) failures.Add( "A public-only lease recovered a private draft." );
		Allow( drafts, book, fresh );
		if ( fresh.Draft.Get( "name" ) != "private" || fresh.Draft.Get( "width" ) != "350" ) failures.Add( "Settings lease replacement did not rebase unsaved edits." );
		fresh.Edit( "set", "width", "825" );
		fresh.Suspend();
		var upgrade = new SBDesignBook( Schema( "1.0.10", fields ) );
		var upgraded = Open( drafts, upgrade );
		Allow( drafts, upgrade, upgraded );
		if ( upgraded.Draft.Get( "width" ) != "825" || upgraded.Draft.Get( "name" ) != "private" || upgraded.Recovery != "" ) failures.Add( "Version-only upgrade lost the draft." );
		var original = upgraded.Export();
		upgraded.Suspend();
		var changed = new SBDesignBook( Schema( "1.0.11", "width:int:10:400=100" ) );
		var migrated = Open( drafts, changed );
		Allow( drafts, changed, migrated );
		if ( migrated.Draft.Get( "width" ) != "400" || migrated.Draft.Values.ContainsKey( "name" ) || migrated.Recovery != original || !migrated.Info( "status" ).Contains( "Export" ) ) failures.Add( "Changed schema did not clamp, remove obsolete fields and retain the original export." );
		original = migrated.Export();
		migrated.Suspend();
		var replaced = new SBDesignBook( Schema( "2.0.0", "unrelated:text:32=baseline" ) );
		var empty = Open( drafts, replaced );
		Allow( drafts, replaced, empty );
		if ( empty.Draft.Get( "unrelated" ) != "baseline" || empty.Recovery != original || !empty.Info( "status" ).Contains( "Export" ) ) failures.Add( "An incompatible draft vanished without an export option." );
		empty.Suspend();
		drafts.Clear();
		var otherHost = Open( drafts, replaced );
		Allow( drafts, replaced, otherHost );
		if ( otherHost.Recovery != "" ) failures.Add( "Draft crossed a host boundary." );
		return failures;
	}
}
