public static class SBDesignMetadataTests
{
	const string Private = "not-for-clients";

	static void Limits( List<string> failures )
	{
		var schema = SBDesignTests.Schema();
		var book = new SBDesignBook( schema );
		var entries = new List<string>();
		for ( int i = 0; i < 64; i++ ) entries.Add( i.ToString().PadLeft( 64, 'x' ) );
		book.Remember = change =>
		{
			for ( int i = 0; i < 8; i++ ) change.Metadata.Set( "list" + i, entries );
		};
		string disk = null;
		book.Commit( SBDesignTests.Edit( book, "publish", "Full", schema.Initial() ), text => { disk = text; return null; } );
		entries.Clear();
		var loaded = new SBDesignBook( schema );
		loaded.Load( disk );
		var copy = loaded.Metadata.Get( "list7" );
		if ( loaded.Metadata.Count != 8 || copy.Count != 64 || copy[63].Length != 64 || book.Used != disk.Length || book.Used < 8 * 64 * 64 ) failures.Add( "Maximum server lists were truncated or excluded from the quota." );
		copy.Clear();
		if ( loaded.Metadata.Get( "list7" ).Count != 64 || book.Metadata.Get( "list0" ).Count != 64 ) failures.Add( "Server metadata was mutable through a producer or getter's list." );
		try { loaded.Metadata.Forget( "list7", loaded.Metadata.Get( "list7" )[0] ); failures.Add( "Metadata mutated outside a transaction." ); } catch ( Exception error ) { if ( !error.Message.Contains( "transaction" ) ) failures.Add( error.Message ); }
		var next = loaded.Metadata.Fork();
		try { next.Add( "list8", "x" ); failures.Add( "Ninth list accepted." ); } catch ( Exception error ) { if ( !error.Message.Contains( "8" ) ) failures.Add( error.Message ); }
		try { next.Add( "list1", "more" ); failures.Add( "65th entry accepted." ); } catch ( Exception error ) { if ( !error.Message.Contains( "64" ) ) failures.Add( error.Message ); }
		try { next.Set( "list2", new List<string> { new string( 'x', 65 ) } ); failures.Add( "65-character entry accepted." ); } catch ( Exception error ) { if ( !error.Message.Contains( "64" ) ) failures.Add( error.Message ); }
		var under = new SBDesignBook( schema ) { Quota = new SBDataQuota() };
		under.Quota.Account( "other", SBDataQuota.Maximum - 1024 );
		under.Remember = change => change.Metadata.Set( "list1", loaded.Metadata.Get( "list1" ) );
		int writes = 0;
		try { under.Commit( SBDesignTests.Edit( under, "publish", "Over", schema.Initial() ), text => { writes++; return null; } ); failures.Add( "Server list bypassed remaining module quota." ); }
		catch ( Exception error ) { if ( !error.Message.Contains( "Storage full" ) ) failures.Add( error.Message ); }
		if ( writes != 0 || under.Metadata.Count != 0 || under.Revision != 0 ) failures.Add( "Oversized metadata escaped staging." );
	}

	static void Lifecycle( List<string> failures )
	{
		var schema = SBDesignTests.Schema();
		schema.Module = "example";
		var book = new SBDesignBook( schema );
		var writes = 0;
		string disk = null;
		Func<string, string> save = text => { writes++; disk = text; return null; };
		book.Commit( SBDesignTests.Edit( book, "publish", "Original", schema.Initial() ), save );
		var original = disk;
		book = new SBDesignBook( schema );
		book.Load( disk );
		if ( book.Metadata.Count != 0 || book.Published == 0 ) failures.Add( "A pre-metadata book did not open as a published design with empty lists." );
		book.Remember = change =>
		{
			if ( change.Before.Get( "title" ) != change.Published.Get( "title" ) ) change.Metadata.Add( "retired", Private );
		};
		var edit = SBDesignTests.Edit( book, "publish", "Replacement", schema.Presets["Bold"] );
		try { book.Commit( edit, text => "disk full" ); failures.Add( "Failed metadata write succeeded." ); }
		catch ( Exception error ) { if ( error.Message != "disk full" ) failures.Add( error.Message ); }
		if ( book.Metadata.Count != 0 || book.Revision != 1 || book.Name != "Original" || original != disk ) failures.Add( "Failed write split document and metadata state." );
		book.Commit( edit, save );
		if ( writes != 2 || !disk.Contains( Private ) || book.Metadata.Get( "retired" )[0] != Private ) failures.Add( "Metadata was not saved with its publication." );
		var updated = new SBDesignSchema { Module = "example", Version = "2.0.0" };
		updated.Add( "title:text:100=Hello;size:int:0:50=12" );
		var after = new SBDesignBook( updated );
		after.Load( disk );
		if ( after.Active.Get( "size" ) != "50" || after.Metadata.Get( "retired" )[0] != Private ) failures.Add( "Module migration dropped private metadata." );
		var client = new SBDesignSession( updated );
		var parts = new SBDesignPublication( after, null, text => SBDesignTests.Pieces( text ) ).Parts( null );
		var list = new SBDesignWire( after, "", null ).Editor( true );
		SBDesignTests.Live( client, parts );
		SBDesignTests.Send( client, list );
		if ( string.Join( "", parts ).Contains( Private ) || list.Contains( Private ) || client.Export().Contains( Private ) ) failures.Add( "Metadata reached a viewer, editor or export." );
		if ( client.Import( "{\"title\":\"imported\"}" ) != "" ) failures.Add( "Valid document import failed." );
		after.Commit( SBDesignTests.Edit( after, "save", "Private", client.Draft ), save );
		var rename = new SBDesignEdit( updated, SBDesignEdit.Encode( Guid.NewGuid().ToString( "N" ), after.Revision, "rename", "Renamed", "Private", null, 0 ) );
		after.Commit( rename, save );
		after.Commit( SBDesignTests.Edit( after, "delete", "Renamed", null ), save );
		// The older module has no producer or reader for this list. Its own publish must preserve it.
		var older = new SBDesignBook( schema );
		older.Load( disk );
		older.Commit( SBDesignTests.Edit( older, "publish", "Downgraded", schema.Initial() ), save );
		var restarted = new SBDesignBook( schema );
		restarted.Load( disk );
		if ( restarted.Metadata.Get( "retired" )[0] != Private ) failures.Add( "Import, rename, delete or older module publish erased the list." );
		var manager = new SBDesignSession( schema );
		SBDesignTests.Send( manager, new SBDesignWire( restarted, "", null ).Editor( true ) );
		if ( manager.Info( "canForget" ) != "false" ) failures.Add( "A regular editor saw owner controls." );
		SBDesignTests.Send( manager, SBDesignWire.Grant( true ) );
		if ( manager.Info( "canForget" ) != "true" ) failures.Add( "Promotion did not reveal owner controls." );
		SBDesignTests.Send( manager, SBDesignWire.Grant( false ) );
		if ( manager.Info( "canForget" ) != "false" ) failures.Add( "Demotion left owner controls visible." );
		string request = null;
		manager.Send = text => request = text;
		manager.Edit( "forget", "retired", Private );
		var forget = new SBDesignEdit( schema, request );
		try { restarted.Commit( forget, save ); failures.Add( "Non-owner erased a private entry." ); }
		catch ( Exception error ) { if ( !error.Message.Contains( "owner" ) ) failures.Add( error.Message ); }
		if ( restarted.Commit( forget, save, true ) ) failures.Add( "Forgetting a token broadcast a live design." );
		var receipt = new SBDesignWire( restarted, "", forget ).Editor( true );
		SBDesignTests.Send( manager, receipt );
		if ( manager.Info( "status" ) != "Entry forgotten." ) failures.Add( "Owner did not receive the removal receipt." );
		SBDesignTests.Send( manager, SBDesignWire.Grant( true ) );
		SBDesignTests.Send( manager, SBDesignWire.Closed );
		if ( manager.Info( "canForget" ) != "false" ) failures.Add( "Removing the editor grant kept owner controls." );
		after.Load( disk );
		if ( receipt.Contains( Private ) || receipt.Contains( "retired" ) || after.Metadata.Count != 0 ) failures.Add( "Owner removal failed or the receipt echoed server data." );
	}

	static void Forward( List<string> failures )
	{
		var schema = SBDesignTests.Schema();
		var book = new SBDesignBook( schema );
		string disk = null;
		Func<string, string> save = text => { disk = text; return null; };
		book.Commit( SBDesignTests.Edit( book, "save", "Example", schema.Initial() ), save );
		var source = SuperuserJson.Parse( disk );
		var extra = SuperuserJson.Parse( "{\"key\":[false,12,null,{\"retained\":\"unknown to this version\"}]}" );
		source["newSetting"] = extra;
		source["futureFlag"] = JsonValue.Create( true );
		var current = new SBDesignBook( schema );
		current.Load( source.ToJsonString() );
		current.Commit( SBDesignTests.Edit( current, "save", "Another", schema.Presets["Bold"] ), save );
		var saved = SuperuserJson.Parse( disk );
		if ( saved["newSetting"].ToJsonString() != extra.ToJsonString() || saved["futureFlag"].ToJsonString() != "true" || current.Used != disk.Length ) failures.Add( "A save discarded, retyped or undercounted unknown book fields." );
		saved["v"] = JsonValue.Create( SBDesignBook.Format + 1 );
		disk = saved.ToJsonString();
		var before = disk;
		try { current.Load( disk ); failures.Add( "Unsupported future book opened." ); }
		catch ( Exception error ) { if ( !error.Message.Contains( "newer format" ) || !error.Message.Contains( "not changed" ) ) failures.Add( error.Message ); }
		try { current.Commit( SBDesignTests.Edit( current, "delete", "Another", null ), save ); failures.Add( "Older writer replaced a newer format." ); }
		catch ( Exception error ) { if ( !error.Message.Contains( "Upgrade Superuser" ) ) failures.Add( error.Message ); }
		if ( before != disk ) failures.Add( "Opening a newer file changed it." );
	}

	static void FutureFields( List<string> failures )
	{
		var newer = new SBDesignSchema { Module = "example", Version = "2.0.0" };
		var older = new SBDesignSchema { Module = "example", Version = "1.0.0" };
		const string common = "title:text:64=;@target:design=";
		older.Add( common );
		newer.Add( common + ";future:text:128=;@futureRule:text:64=" );
		var source = new SBDesignBook( newer );
		string disk = null;
		Func<string, string> save = text => { disk = text; return null; };
		var linked = newer.Read( "{\"title\":\"Link\",\"future\":\"future-link\"}", false );
		var live = newer.Read( "{\"title\":\"Published\",\"future\":\"future-live\",\"target\":\"Link\",\"futureRule\":\"future-rule\"}", false );
		var draft = newer.Read( "{\"title\":\"Private\",\"future\":\"future-draft\"}", false );
		source.Commit( SBDesignTests.Edit( source, "save", "Link", linked ), save );
		source.Commit( SBDesignTests.Edit( source, "publish", "Example", live ), save );
		source.Commit( SBDesignTests.Edit( source, "save", "Example", draft ), save );
		source.Commit( SBDesignTests.Edit( source, "save", "Private", draft ), save );
		var book = new SBDesignBook( older );
		book.Load( disk );
		var client = new SBDesignSession( older );
		var parts = new SBDesignPublication( book, null, text => SBDesignTests.Pieces( text ) ).Parts( null );
		var list = new SBDesignWire( book, "", null ).Editor( true );
		SBDesignTests.Live( client, parts );
		SBDesignTests.Send( client, list );
		client.Edit( "load", "Example", "" );
		if ( client.Draft.Get( "title" ) != "Private" || book.Active.Get( "future" ) != "" || book.Shared.Get( "futureRule" ) != "" ||
			string.Join( "", parts ).Contains( "future" ) || list.Contains( "future" ) || client.Export().Contains( "future" ) )
			failures.Add( "Unknown document fields reached an older module, client or export." );
		client.Begin();
		client.Edit( "set", "title", "Edited" );
		book.Commit( SBDesignTests.Edit( book, "publish", "Example", client.Draft ), save );
		book.Commit( SBDesignTests.Edit( book, "save", "Example", client.Draft ), save );
		if ( book.Used != disk.Length || string.Join( "", new SBDesignPublication( book, null, text => SBDesignTests.Pieces( text ) ).Parts( null ) ).Contains( "future" ) )
			failures.Add( "Republishing exposed or undercounted opaque fields." );
		var restored = new SBDesignBook( newer );
		restored.Load( disk );
		if ( restored.Active.Get( "title" ) != "Edited" || restored.Saved["Example"].Get( "title" ) != "Edited" ||
			restored.Active.Get( "future" ) != "future-live" || restored.Saved["Example"].Get( "future" ) != "future-draft" ||
			restored.Links["Link"].Get( "future" ) != "future-link" || restored.Shared.Get( "futureRule" ) != "future-rule" )
			failures.Add( "Downgrade merged private and public future fields or lost an older module's edits." );
		var rename = new SBDesignEdit( older, SBDesignEdit.Encode( Guid.NewGuid().ToString( "N" ), book.Revision, "rename", "Renamed", "Example", null, 0 ) );
		book.Commit( rename, save );
		book.Commit( SBDesignTests.Edit( book, "apply", "Renamed", older.Read( "{\"target\":\"Private\"}", false ) ), save );
		restored.Load( disk );
		if ( restored.Active.Get( "future" ) != "future-live" || restored.Saved["Renamed"].Get( "future" ) != "future-draft" ||
			restored.Links["Private"].Get( "future" ) != "" || restored.Saved["Private"].Get( "future" ) != "future-draft" )
			failures.Add( "Rename lost future fields or a new assignment published a hidden private value." );

		var fullSchema = new SBDesignSchema();
		fullSchema.Add( "t.*:text:2048=;mark:text:128=" );
		var full = new SBDesignBook( fullSchema );
		full.Commit( SBDesignTests.Edit( full, "save", "Full", SBDesignSizeTests.Sized( fullSchema, SBDesign.Maximum, "large", false ) ), save );
		var before = disk;
		var limited = new SBDesignBook( older );
		limited.Load( disk );
		try { limited.Commit( SBDesignTests.Edit( limited, "save", "Full", client.Draft ), save ); failures.Add( "Unknown fields bypassed the document limit." ); }
		catch ( Exception error ) { if ( !error.Message.Contains( "24576" ) ) failures.Add( error.Message ); }
		if ( disk != before || limited.Revision != 1 ) failures.Add( "Oversized opaque-field merge changed the saved book." );
	}

	static void Retired( List<string> failures )
	{
		var schema = new SBDesignSchema();
		schema.Add( "route.*.name:text:20=;route.*.prefix:text:1=" );
		var privateRoute = schema.Read( "{\"route.0.name\":\"staff\",\"route.0.prefix\":\"+\"}", false );
		var store = new SBDesignBook( schema );
		store.Remember = change => SBChatText.Remember( change.Metadata, change.Before, change.Published );
		string disk = null;
		Func<string, string> save = text => { disk = text; return null; };
		store.Commit( SBDesignTests.Edit( store, "publish", "Team", privateRoute ), save );
		store.Commit( SBDesignTests.Edit( store, "publish", "New", schema.Initial() ), save );
		var reload = new SBDesignBook( schema );
		reload.Load( disk );
		var protectedPrefixes = new HashSet<string>();
		foreach ( var prefix in reload.Metadata.Get( "retired" ) ) protectedPrefixes.Add( prefix );
		if ( !SBChatText.Shortcut( "+ staff only", protectedPrefixes ) ) failures.Add( "A removed private shortcut was exposed to public chat after restart." );
		var view = new SBDesignPublication( reload, null, text => SBDesignTests.Pieces( text ) );
		if ( string.Join( "", view.Parts( null ) ).Contains( "retired" ) ) failures.Add( "Retired shortcuts leaked into the public projection." );
		reload.Remember = store.Remember;
		reload.Commit( SBDesignTests.Edit( reload, "publish", "Back", privateRoute ), save );
		if ( reload.Metadata.Get( "retired" ).Count != 0 ) failures.Add( "A republished shortcut remained retired." );
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		Limits( failures );
		Lifecycle( failures );
		Forward( failures );
		FutureFields( failures );
		Retired( failures );
		return failures;
	}
}
