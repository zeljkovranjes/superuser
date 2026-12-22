public static class SBDesignRecoveryTests
{
	const long Now = 1796472000;
	const string Module = "banktest";

	static SuperuserData Boot( SuperuserStore store )
	{
		var data = new SuperuserData();
		for ( int i = 0; i < 60 && !data.Step( store, Now ); i++ ) { }
		var journal = new SuperuserJournal();
		journal.Open( store, Now );
		for ( int i = 0; i < 20 && !journal.Replay( store, data, Now ); i++ ) { }
		return data;
	}

	static string Write( SuperuserStore store, SuperuserModuleData files, SuperuserJournal journal, string json, bool stop )
	{
		var file = SBDesignBook.File( true );
		var problem = files.Check( store, Module, file, json, Now );
		if ( problem is not null ) return problem;
		var generation = files.NextGeneration( store, Module, file, Now );
		var change = SuperuserJournalChange.ModuleState( SuperuserModuleChanges.Data( Module, file, generation, json ) );
		problem = journal.Commit( store, change );
		if ( problem is not null || stop ) return problem;
		problem = files.Apply( store, Module, file, json, generation, Now );
		if ( problem is null ) files.Settled( Module, file );
		else if ( files.WriteProblem( Module, file ) is null ) files.Defer( Module, file, json, generation );
		else return problem;
		return null;
	}

	static void Interrupt( List<string> failures, string stage )
	{
		var disk = new SBDesignDisk();
		var data = Boot( disk );
		var journal = new SuperuserJournal();
		journal.Open( disk, Now );
		var schema = SBDesignTests.Schema();
		var book = new SBDesignBook( schema );
		book.Remember = change => change.Metadata.Set( "history", new List<string> { change.Published.Get( "title" ) } );
		Func<string, string> write = json => Write( disk, data.ModuleData, journal, json, disk.Interrupt == "after journal" );
		var old = schema.Initial().Copy();
		old.Set( "row.0.link", "Bold" );
		book.Commit( SBDesignTests.Edit( book, "publish", "First", old ), write );
		var next = schema.Initial().Copy();
		next.Set( "title", "Updated" );
		next.Set( "row.0.link", "Basic" );
		disk.Interrupt = stage;
		var accepted = false;
		try { accepted = book.Commit( SBDesignTests.Edit( book, "publish", "Second", next ), write ); }
		catch ( Exception error ) { if ( !error.Message.Contains( "write" ) ) failures.Add( error.Message ); }
		disk.Interrupt = "";
		var committed = !stage.StartsWith( "journal" );
		if ( accepted != committed || book.Revision != (committed ? 2 : 1) || !book.Active.Same( committed ? next : old ) ) failures.Add( "Incorrect in-memory decision at " + stage );
		var restored = new SBDesignBook( schema );
		restored.Load( Boot( disk ).ModuleData.Read( disk, Module, SBDesignBook.File( true ), Now ) );
		if ( !restored.Active.Same( committed ? next : old ) || restored.Revision != book.Revision || restored.Links.Count != 1 || !restored.Links.ContainsKey( committed ? "Basic" : "Bold" ) ) failures.Add( "Torn publication at " + stage );
		if ( restored.Metadata.Get( "history" )[0] != restored.Active.Get( "title" ) || book.Metadata.Get( "history" )[0] != book.Active.Get( "title" ) ) failures.Add( "Metadata diverged from publication at " + stage );
	}

	static void Carry( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var data = Boot( store );
		var files = data.ModuleData;
		var schema = SBDesignTests.Schema();
		var book = new SBDesignBook( schema );
		var file = SBDesignBook.File( true );
		var scenario = new SBDataScenario( "" );
		scenario.Feed.Server.Data( "data.setServer", new List<SBValue> { SBDataValue.Text( "round" ), SBDataValue.Int( 39 ) } );
		var row = scenario.Table.Db( "db.insert", new List<SBValue>() );
		scenario.Table.Db( "db.set", new List<SBValue> { SBDataValue.Text( "houses" ), row, SBDataValue.Text( "owner" ), SBDataValue.Text( "Evening" ) } );
		var kv = new SBFields( "{\"key\":\"kept\"}", "1.0.0" );
		if ( files.Apply( store, Module, "sbreen-data-server", scenario.Feed.Server.Document.ToJsonString(), 1, Now ) is not null
			|| files.Apply( store, Module, "sbreen-data-houses", scenario.Table.Document.ToJsonString(), 1, Now ) is not null
			|| files.Apply( store, Module, "sbreen-kv", kv.Pack( "1.0.0" ), 1, Now ) is not null ) failures.Add( "Could not initialize existing module data." );
		var journal = new SuperuserJournal();
		journal.Open( store, Now );
		var draft = schema.Initial().Copy();
		draft.Set( "size", "91" );
		draft.Set( "mode", "b" );
		book.Remember = change => change.Metadata.Add( "history", "retained" );
		Func<string, string> write = json => Write( store, files, journal, json, false );
		book.Commit( SBDesignTests.Edit( book, "save", "My copy", draft ), write );
		book.Commit( SBDesignTests.Edit( book, "publish", "My copy", draft ), write );
		var saved = files.Read( store, Module, file, Now );
		var update = new SBDesignSchema();
		update.Add( "title:text:100=Default;size:int:1:50=5;new:bool=true" );
		var candidate = new SBDesignBook( update );
		candidate.Load( saved );
		if ( candidate.Active.Get( "size" ) != "50" || candidate.Active.Get( "new" ) != "true" || candidate.Active.Get( "mode" ) != "" || candidate.Saved["My copy"].Get( "title" ) != "First" ) failures.Add( "Module update did not migrate the active and saved data together." );
		var startup = new SBStartupStore( store, new List<string> { Module } );
		var generation = files.NextGeneration( store, Module, file, Now );
		candidate.Commit( SBDesignTests.Edit( candidate, "delete", "My copy", null ), text => startup.Put( Module, file, text, generation ) );
		if ( !startup.Current( Module, file, generation ) || startup.Value( Module, file ) == saved || files.Read( store, Module, file, Now ) != saved ) failures.Add( "Staged data escaped a failed start." );
		// Discard the staged set. Disabling and removing an installation do not delete module-data files.
		data.Modules.Set( Module, false );
		data.MarkModules();
		for ( int i = 0; i < 200 && data.IsDirty; i++ ) data.SaveNext( store, Now );
		var disabled = Boot( store );
		if ( disabled.Modules.IsEnabled( Module ) || disabled.ModuleData.Read( store, Module, file, Now ) != saved ) failures.Add( "Disabled module lost its saved data." );
		disabled.Modules.Set( Module, true );
		var reinstall = new SBDesignBook( schema );
		reinstall.Load( disabled.ModuleData.Read( store, Module, SBDesignBook.File( true ), Now ) );
		if ( !reinstall.Active.Same( draft ) || !reinstall.Saved["My copy"].Same( draft ) || disabled.ModuleData.Read( store, Module, SBDesignBook.File( false ), Now ) is not null ) failures.Add( "Reinstall lost data or crossed local/registry scope." );
		if ( reinstall.Metadata.Get( "history" )[0] != "retained" ) failures.Add( "Module update, failed start or reinstall lost server metadata." );
		// The unchanged 0.1.18 readers only open their own files; the extra A/B pair is an ordinary module file.
		var legacy = disabled.ModuleData;
		var server = new SBDataBook( scenario.Program.Data, "server", legacy.Read( store, Module, "sbreen-data-server", Now ) );
		var table = new SBDataBook( scenario.Program.Data, "houses", legacy.Read( store, Module, "sbreen-data-houses", Now ) );
		var fields = new SBFields( legacy.Read( store, Module, "sbreen-kv", Now ), "1.0.0" );
		if ( server.Get( "", server.Field( "round" ) ).Text != "39" || table.Get( row.Text, table.Field( "owner" ) ).Text != "Evening" || SBFields.Field( fields.Values, "key" ) != "kept" || legacy.Names( store, Module ).Count != 4 ) failures.Add( "Document save broke a legacy reader." );
		var bad = SuperuserJson.Parse( saved );
		bad["v"] = JsonValue.Create( int.MaxValue );
		try { reinstall.Load( bad.ToJsonString() ); failures.Add( "Future format accepted." ); } catch ( Exception ) { }
		if ( !reinstall.Active.Same( draft ) || reinstall.Revision != book.Revision ) failures.Add( "Failed load changed the current publication." );
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		foreach ( var stage in new[] { "journal write", "journal read", "after journal", "copy write", "copy read" } ) Interrupt( failures, stage );
		Carry( failures );
		return failures;
	}
}
