public static class SBDesignBehaviourTests
{
	static SBDesignSchema Schema()
	{
		var schema = new SBDesignSchema();
		schema.Add( "width:int:100:900=300;ink:text:20=black;!media:bool=true;!wait:int:0:60=0;!role.*.target:text:48=;!role.*.link:design=" );
		schema.Preset( "Basic", "{}" );
		schema.Preset( "Wide", "{\"width\":\"700\",\"media\":\"true\",\"wait\":\"15\",\"role.1.target\":\"everyone\"}" );
		return schema;
	}

	static void Do( SBDesignSession editor, string op, string key = "", string value = "" )
	{
		editor.Begin();
		editor.Edit( op, key, value );
	}

	static void History( List<string> failures )
	{
		var schema = Schema();
		var book = new SBDesignBook( schema );
		var editor = new SBDesignSession( schema );
		var saved = schema.Read( "{\"ink\":\"red\",\"role.0.target\":\"owner\"}", false );
		book.Commit( SBDesignTests.Edit( book, "save", "Personal", saved ), text => null );
		SBDesignTests.Send( editor, new SBDesignWire( book, "", null ).Editor( true ) );
		Do( editor, "set", "ink", "orange" );
		Do( editor, "set", "media", "false" );
		Do( editor, "set", "wait", "5" );
		Do( editor, "set", "role.0.target", "helper" );
		Do( editor, "set", "role.0.link", "Personal" );
		var before = editor.Draft;
		Do( editor, "load", "Wide" );
		var wide = editor.Draft;
		if ( wide.Get( "ink" ) != "black" || wide.Get( "width" ) != "700" || wide.Get( "wait" ) != "5" || wide.Get( "media" ) != "false" || wide.Get( "role.0.target" ) != "helper" || wide.Get( "role.0.link" ) != "Personal" || wide.Get( "role.1.target" ) != "" ) failures.Add( "Built-in preset replaced behaviour or did not restore its appearance." );
		Do( editor, "load", "Personal" );
		if ( !editor.Draft.Same( saved ) ) failures.Add( "Owner's saved document did not restore every field." );
		var json = "{\"width\":\"420\",\"media\":\"false\",\"wait\":\"6\",\"role.2.target\":\"admin\"}";
		if ( editor.Import( json ) == "" || editor.ConfirmImport( json ) == "" || !editor.Draft.Same( saved ) ) failures.Add( "Behaviour changed without explicit confirmation." );
		var changes = editor.PreviewImport( json ).Split( ',' );
		if ( changes.Length != 4 || !changes.Contains( "media" ) || !changes.Contains( "wait" ) || !changes.Contains( "role.0.target" ) || !changes.Contains( "role.2.target" ) || !editor.Draft.Same( saved ) ) failures.Add( "Import preview did not report exactly the changed rules, including resets." );
		if ( editor.ConfirmImport( "{}" ) == "" || !editor.Draft.Same( saved ) ) failures.Add( "Confirmation authorized different text." );
		editor.PreviewImport( json );
		Do( editor, "set", "wait", "1" );
		if ( editor.ConfirmImport( json ) == "" || editor.Draft.Get( "wait" ) != "1" ) failures.Add( "Confirmation authorized a different draft." );
		Do( editor, "undo" );
		editor.PreviewImport( json );
		if ( editor.ConfirmImport( json ) != "" || !editor.Draft.Same( schema.Import( json ) ) ) failures.Add( "Confirmed import did not restore all values." );
		var imported = editor.Draft;
		var expected = new[] { before, wide, saved, imported };
		var names = new[] { "Basic", "Wide", "Personal", "Personal" };
		for ( int i = 2; i >= 0; i-- )
		{
			Do( editor, "undo" );
			if ( !editor.Draft.Same( expected[i] ) || editor.Info( "name" ) != names[i] ) failures.Add( "Undo did not restore selection " + i );
		}
		Do( editor, "undo" );
		if ( editor.Draft.Get( "role.0.link" ) != "" || editor.Draft.Get( "role.0.target" ) != "helper" ) failures.Add( "Load destroyed earlier edit history." );
		for ( int i = 0; i <= 3; i++ )
		{
			Do( editor, "redo" );
			if ( !editor.Draft.Same( expected[i] ) || editor.Info( "name" ) != names[i] ) failures.Add( "Redo did not restore selection " + i );
		}
		if ( editor.PreviewImport( json ) != "" || editor.Import( json.Replace( "420", "410" ) ) != "" || editor.Draft.Get( "width" ) != "410" ) failures.Add( "Appearance-only import asked for confirmation." );
		var plain = new SBDesignSession( SBDesignTests.Schema() );
		Do( plain, "set", "title", "my title" );
		Do( plain, "load", "Bold" );
		if ( plain.Draft.Get( "title" ) != "Hello" || plain.Draft.Get( "size" ) != "80" || plain.PreviewImport( "{}" ) != "" || plain.Import( "{}" ) != "" ) failures.Add( "Unmarked schemas no longer replace the entire draft." );
	}

	static SBDesignPublication Sync( SBDesignBook book, SBDesignPublication prior, SBDesignSession first, SBDesignSession second )
	{
		var live = new SBDesignPublication( book, prior, text => SBDesignTests.Pieces( text ) );
		var parts = live.Parts( prior?.Ids );
		SBDesignTests.Live( first, parts );
		SBDesignTests.Live( second, parts );
		return live;
	}

	static void Settings( List<string> failures )
	{
		var schema = Schema();
		var book = new SBDesignBook( schema );
		var a = new SBDesignSession( schema );
		var b = new SBDesignSession( schema );
		var options = new Dictionary<string, string> { ["width"] = "320", ["wait"] = "3", ["media"] = "false" };
		book.Seed( options );
		var live = Sync( book, null, a, b );
		var list = new SBDesignWire( book, "", null ).Editor( true );
		SBDesignTests.Send( a, list );
		SBDesignTests.Send( b, list );
		if ( a.Info( "source" ) != "settings" || a.Draft.Get( "width" ) != "320" || book.Seed( options ) ) failures.Add( "Settings source failed to mount or republished unchanged settings." );
		Do( a, "set", "wait", "9" );
		Do( b, "set", "ink", "green" );
		var stale = SBDesignTests.Edit( book, "publish", "Stale", b.Draft );
		options["wait"] = "9";
		options["width"] = "430";
		book.Seed( options );
		live = Sync( book, live, a, b );
		options["wait"] = "11";
		options["ink"] = "blue";
		book.Seed( options );
		live = Sync( book, live, a, b );
		if ( a.Draft.Get( "wait" ) != "9" || a.Draft.Get( "ink" ) != "blue" || b.Draft.Get( "wait" ) != "11" || b.Draft.Get( "ink" ) != "green" || a.Active.Get( "width" ) != "430" || a.Info( "dirty" ) != "true" ) failures.Add( "A settings update lost a local edit or leaked it to a peer." );
		Do( b, "undo" );
		if ( b.Draft.Get( "ink" ) != "blue" || b.Draft.Get( "width" ) != "430" || b.Info( "dirty" ) != "false" ) failures.Add( "Undo restored stale settings." );
		Do( b, "redo" );
		Do( a, "load", "Wide" );
		options["width"] = "500";
		options["media"] = "true";
		book.Seed( options );
		live = Sync( book, live, a, b );
		if ( a.Draft.Get( "width" ) != "700" || a.Draft.Get( "media" ) != "true" || a.Draft.Get( "wait" ) != "9" || b.Draft.Get( "width" ) != "500" || b.Draft.Get( "ink" ) != "green" ) failures.Add( "Settings did not respect a preset's appearance or a local override." );
		try { book.Commit( stale, text => null ); failures.Add( "A late first publish reverted settings." ); }
		catch ( Exception error ) { if ( !error.Message.Contains( "Settings changed" ) || book.Revision != 0 ) failures.Add( error.Message ); }
		string request = null;
		b.Send = text => request = text;
		Do( b, "publish", "Live" );
		var publish = new SBDesignEdit( schema, request );
		book.Commit( publish, text => null );
		live = Sync( book, live, a, b );
		var receipt = new SBDesignWire( book, "", publish ).Editor( true );
		SBDesignTests.Send( a, receipt );
		SBDesignTests.Send( b, receipt );
		options["width"] = "800";
		if ( book.Seed( options ) || book.Settings is not null || a.Info( "source" ) != "published" || b.Info( "source" ) != "published" || b.Active.Get( "width" ) != "500" || a.Draft.Get( "width" ) != "700" || a.Info( "status" ) != SBDesignBook.Conflict ) failures.Add( "First publish did not retire settings or preserve another editor's draft." );
	}

	static void SavedCopy( List<string> failures )
	{
		var schema = Schema();
		var book = new SBDesignBook( schema );
		var options = new Dictionary<string, string> { ["width"] = "410" };
		book.Seed( options );
		var current = new SBDesignSession( schema );
		var other = new SBDesignSession( schema );
		var live = Sync( book, null, current, other );
		SBDesignTests.Send( current, new SBDesignWire( book, "", null ).Editor( true ) );
		string request = null;
		current.Send = text => request = text;
		Do( current, "set", "ink", "red" );
		Do( current, "save", "Red" );
		var save = new SBDesignEdit( schema, request );
		book.Commit( save, text => null );
		SBDesignTests.Send( current, new SBDesignWire( book, "", save ).Editor( true ) );
		options["width"] = "500";
		book.Seed( options );
		live = Sync( book, live, current, other );
		if ( current.Info( "source" ) != "settings" || current.Draft.Get( "width" ) != "500" || current.Draft.Get( "ink" ) != "red" || current.Info( "dirty" ) != "true" || other.Draft.Get( "width" ) != "500" || other.Info( "dirty" ) != "false" ) failures.Add( "A private save stopped settings refresh before publication." );
		Do( current, "load", "Red" );
		options["width"] = "600";
		book.Seed( options );
		Sync( book, live, current, other );
		if ( current.Draft.Get( "width" ) != "410" || current.Active.Get( "width" ) != "600" ) failures.Add( "Settings overwrote a deliberately restored private document." );
		Do( current, "undo" );
		if ( current.Draft.Get( "width" ) != "600" || current.Draft.Get( "ink" ) != "red" ) failures.Add( "Undo did not restore the live draft over updated settings." );
	}

	static void Validation( List<string> failures )
	{
		var schema = Schema();
		schema.Validate = design => { if ( design.Get( "ink" ) == "invisible" ) throw new Exception( "Choose a visible colour." ); };
		var bad = schema.Read( "{\"ink\":\"invisible\"}", false );
		var editor = new SBDesignSession( schema );
		if ( editor.Import( bad.Export() ) != "Choose a visible colour." || editor.Draft.Get( "ink" ) != "black" || editor.Info( "undo" ) != "false" ) failures.Add( "A rejected import replaced the current draft." );
		var book = new SBDesignBook( schema );
		var ran = false;
		book.Remember = change => ran = true;
		try { book.Commit( SBDesignTests.Edit( book, "publish", "Rejected", bad ), text => null ); failures.Add( "A rejected document was published." ); }
		catch ( Exception error ) { if ( error.Message != "Choose a visible colour." ) failures.Add( error.Message ); }
		if ( ran || book.Revision != 0 || book.Active is not null ) failures.Add( "Rejected publish reached the metadata callback." );
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		History( failures );
		Settings( failures );
		SavedCopy( failures );
		Validation( failures );
		return failures;
	}
}
