public static class SBDesignTests
{
	const string Fields = "title:text:100=Hello;size:int:0:100=12;alpha:number:0:1=0.5;show:bool=true;ink:color=#abcdef;mode:choice:a,b=a;row.*.name:text:40=;row.*.link:design=";
	public static SBDesignSchema Schema()
	{
		var schema = new SBDesignSchema();
		schema.Add( Fields );
		schema.Add( "body:multiline:2048=" );
		schema.Preset( "Basic", "{\"title\":\"First\"}" );
		schema.Preset( "Bold", "{\"size\":\"80\"}" );
		return schema;
	}

	public static string Shipped( List<string> bundles )
	{
		int count = 0;
		foreach ( var source in bundles )
		{
			if ( !source.Contains( "gui.schema" ) ) continue;
			var program = SBCompiler.Compile( source );
			var schema = program.Gui.Designs;
			if ( schema is null ) continue;
			var editor = new SBDesignSession( schema );
			var imported = new SBDesignSession( schema );
			foreach ( var name in schema.Presets.Keys )
			{
				var rules = editor.Draft;
				editor.Begin();
				editor.Edit( "load", name, "" );
				var text = editor.Export();
				var error = TransferImport( imported, text );
				if ( error != "" || text.Length > SBDesign.PortableMaximum || !text.Contains( program.Id + "@" + program.Version ) ) throw new Exception( program.Id + " preset " + name + ": " + error );
				foreach ( var key in schema.Fields.Keys )
				{
					var expected = schema.Fields[key].Behaviour ? rules : schema.Presets[name];
					if ( imported.Draft.Get( key ) != expected.Get( key ) ) throw new Exception( "Preset value changed: " + name + "." + key );
				}
				// Importing the preset's raw JSON is a full restore, unlike loading it as a style.
				var raw = schema.Presets[name];
				if ( TransferImport( editor, raw.Export() ) != "" || TransferImport( imported, editor.Export() ) != "" || !imported.Draft.Same( raw ) ) throw new Exception( "Preset import lost values: " + name );
				count++;
			}
		}
		return "Round-tripped " + count + " shipped document presets.";
	}

	static string TransferImport( SBDesignSession editor, string text )
	{
		return editor.PreviewImport( text ) == "" ? editor.Import( text ) : editor.ConfirmImport( text );
	}

	static void Portable( List<string> failures )
	{
		var schema = Schema();
		schema.Module = "store";
		schema.Version = "1.2.0";
		var editor = new SBDesignSession( schema );
		if ( editor.Import( "{}" ) != "" || editor.Draft.Get( "title" ) != "Hello" ) failures.Add( "Empty defaults rejected." );
		var defaults = editor.Export();
		editor.Edit( "set", "size", "77" );
		var changed = editor.Export();
		if ( editor.Import( defaults ) != "" || editor.Draft.Get( "size" ) != "12" || !defaults.Contains( "store@1.2.0" ) ) failures.Add( "Default document failed to round trip." );
		if ( editor.Import( changed ) != "" || editor.Draft.Get( "size" ) != "77" || editor.Draft.Values.Count != 1 ) failures.Add( "Portable field lost its value." );
		if ( editor.Import( changed.Replace( "store@", "maps@" ) ).IndexOf( "different module" ) < 0 || editor.Export() != changed ) failures.Add( "Cross-module import replaced a draft." );
		if ( editor.Import( "{\"unknown\":\"one\",\"size\":\"bad\"}" ) == "" || editor.Export() != changed ) failures.Add( "Invalid data was treated as an empty document." );
	}

	public static List<string> Pieces( string text )
	{
		var parts = new List<string>();
		for ( int i = 0; i < text.Length; i += 6000 ) parts.Add( text.Substring( i, Math.Min( 6000, text.Length - i ) ) );
		return parts;
	}

	public static void Live( SBDesignSession session, List<string> parts )
	{
		for ( int i = 0; i < parts.Count; i++ ) session.Part( i, parts.Count, parts[i] );
		while ( session.Pending ) session.Advance();
	}

	public static List<string> Declarations()
	{
		var failures = new List<string>();
		const string header = "module \"docprobe\" {} gui.surface(\"main\",layer:\"hud\") gui.surface(\"editor\",layer:\"panel\",perm:\"docprobe.manage\") ";
		var source = header + "on(\"gui.open\")(s){gui.schema(\"title:text:40=Hi;\"+\"show:bool=true;size:int:1:10=3\") gui.preset(\"First\",\"{\\\"title\\\":\\\"Welcome\\\"}\")} "
			+ "on(\"gui.click\")(s,id){gui.edit(\"set\",\"size\",8) gui.set(\"seen\",gui.info(\"dirty\")) gui.set(\"title\",gui.title(\"role\",\"pilot\"))} "
			+ "on(\"gui.render\")(s){if gui.flag(\"show\"){gui.text(gui.read(\"title\")+text.string(gui.number(\"size\")),\"\",\"label\")}}";
		var full = SBCompiler.Compile( source );
		var program = SBCompiler.Compile( SBGuiSource.Filter( full, 1 ) );
		var run = new SBGuiRun( program, program.Gui.Surfaces["main"], new SBGuiState(), null );
		run.Designs = new SBDesignSession( program.Gui.Designs );
		var id = SBDataValue.Text( "main" );
		run.Fire( "gui.open", id );
		run.Fire( "gui.click", id, id );
		run.Render( 1 );
		if ( run.Tree.Nodes["label"].Text != "Welcome3" || run.Designs.Info( "dirty" ) != "false" || program.Gui.Surfaces.ContainsKey( "editor" ) ) failures.Add( "Filtered viewer lost the schema or edited a private draft." );
		var titles = new SBDesignBook( program.Gui.Designs );
		Live( run.Designs, new SBDesignPublication( titles, null, text => Pieces( text ) ).Parts( null ) );
		Send( run.Designs, new SBDesignWire( titles, "", null ).Editor( true ) );
		Send( run.Designs, SBWorkbenchChoices.Encode( new Dictionary<string, string> { { "pilot", "Race official" } }, new List<string>() ) );
		run.Fire( "gui.click", id, id );
		if ( run.State.Get( "title" ) != "" ) failures.Add( "A non-workbench surface read restricted picker data." );
		run.Workbench = true;
		run.Fire( "gui.click", id, id );
		if ( run.State.Get( "title" ) != "Race official" ) failures.Add( "The caption picker showed a role key rather than its title." );
		if ( run.Designs.Draft.Get( "size" ) != "8" || run.Designs.Active.Get( "size" ) != "3" ) failures.Add( "A workbench edit reached a public surface." );
		foreach ( var bad in new[] { "gui.schema(s)", "gui.schema(\"x:bool=1\")", "gui.schema(\"a.*.*:bool=false\")", "gui.schema(\"z:int:4:1=2\")", "gui.schema(\"a.*:bool=true;a.0:bool=true\")", "gui.preset(\"One\",\"{}\")" } )
		{
			try { SBCompiler.Compile( header + "on(\"gui.open\")(s){" + bad + "} on(\"gui.render\")(s){gui.text(s)}" ); failures.Add( "Accepted: " + bad ); }
			catch ( Exception ) { }
		}
		return failures;
	}

	static void Local( List<string> failures )
	{
		var editor = new SBDesignSession( Schema() );
		if ( !SBDesignSchema.ValidName( "Chomnr's Chatbox" ) || SBDesignSchema.ValidName( ",foo" ) || SBDesignSchema.ValidName( "a|b" ) ) failures.Add( "Invalid name alphabet." );
		if ( editor.Import( "{\"body\":\"a\\r\\nb\\tc\"}" ) != "" || editor.Draft.Get( "body" ) != "a\r\nb\tc" || editor.Import( "{\"title\":\"a\\nb\"}" ) == "" ) failures.Add( "Multiline controls leaked into single-line text." );
		editor.Edit( "reset", "", "" );
		editor.Edit( "set", "size", "88.7" );
		editor.Edit( "set", "alpha", "2" );
		if ( editor.Draft.Get( "size" ) != "89" || editor.Draft.Get( "alpha" ) != "1" ) failures.Add( "Slider was not normalized." );
		editor.Edit( "undo", "", "" );
		if ( editor.Draft.Get( "size" ) != "12" || editor.Draft.Get( "alpha" ) != "0.5" || editor.Info( "dirty" ) != "false" ) failures.Add( "Gesture was not undone together." );
		editor.Edit( "redo", "", "" );
		if ( editor.Draft.Get( "size" ) != "89" ) failures.Add( "Gesture could not be redone." );
		editor.Edit( "new", "", "" );
		for ( int i = 0; i < 40; i++ ) { editor.Begin(); editor.Edit( "set", "size", i.ToString() ); }
		for ( int i = 0; i < 33; i++ ) { editor.Begin(); editor.Edit( "undo", "", "" ); }
		if ( editor.Draft.Get( "size" ) != "7" || editor.Info( "undo" ) != "false" ) failures.Add( "Undo exceeded its 32 entry bound." );
		editor.Edit( "set", "row.0.name", "A" );
		editor.Edit( "set", "row.1.name", "B" );
		editor.Edit( "set", "row.2.link", "Basic" );
		editor.Edit( "copy", "row.0.", "row.2." );
		if ( editor.Draft.Get( "row.2.link" ) != "" || editor.Draft.Get( "row.2.name" ) != "A" ) failures.Add( "Row copy retained stale target values." );
		editor.Edit( "move", "row.0.", "row.2." );
		if ( editor.Draft.Get( "row.0.name" ) != "B" || editor.Draft.Get( "row.2.name" ) != "A" ) failures.Add( "Move lost a row." );
		editor.Edit( "remove", "row.0.", "" );
		editor.Edit( "clear", "row.1.", "" );
		if ( editor.Draft.Get( "row.0.name" ) != "A" || editor.Draft.Get( "row.1.name" ) != "" || editor.Draft.Get( "row.2.name" ) != "" ) failures.Add( "Remove or clear failed." );
		var unicode = "Привет 世界 \ud83c\udf0d";
		var good = "{\"title\":\"" + unicode + "\",\"show\":\"maybe\",\"extra\":\"bad\",\"mode\":\"b\",\"size\":\"700\",\"ink\":\"#abcdef44\"}";
		if ( editor.Import( good ) != "" || editor.Draft.Get( "title" ) != unicode || editor.Draft.Get( "size" ) != "100" || editor.Draft.Get( "mode" ) != "b" || editor.Draft.Values.Count != 4 ) failures.Add( "A bad field broke a valid import: " + editor.Info( "status" ) );
		var before = editor.Export();
		if ( editor.Import( "{\"title\":\"ok\",\"extra\":{\"nested\":true}}" ) == "" || editor.Export() != before ) failures.Add( "Nested import changed the draft." );
		foreach ( var invalid in new[] { "not JSON", "[]", "{\"size\":7}", "{\"title\":\"one\",\"title\":\"two\"}", "{\"title\":\"\\u0000\"}", "{\"mode\":\"z\",\"row.32.name\":\"x\"}", "{\"mode\":\"b\",\"title\":[]}", new string( ' ', 24576 ) + "{}" } )
			if ( editor.Import( invalid ) == "" || editor.Export() != before ) failures.Add( "Invalid import replaced the draft." );
		if ( editor.Import( before ) != "" || editor.Draft.Get( "title" ) != unicode ) failures.Add( "Unicode failed to round trip." );
		editor.Begin();
		for ( int i = 0; i < 16; i++ ) { editor.Edit( "new", "", "" ); editor.Edit( "set", "size", i.ToString() ); }
		editor.Edit( "set", "size", "100" );
		if ( editor.Draft.Get( "size" ) != "15" || !editor.Info( "status" ).Contains( "32" ) ) failures.Add( "A new draft reset the gesture budget." );
	}

	public static void Send( SBDesignSession session, string text )
	{
		if ( text is null ) return;
		var tag = Guid.NewGuid().ToString( "N" );
		var count = (text.Length + 5999) / 6000;
		for ( int i = 0; i < count; i++ ) session.Part( i, count, tag + text.Substring( i * 6000, Math.Min( 6000, text.Length - i * 6000 ) ) );
		while ( session.Pending ) session.Advance();
	}

	public static SBDesignEdit Edit( SBDesignBook book, string op, string name, SBDesign value ) => new SBDesignEdit( book.Schema,
		SBDesignEdit.Encode( Guid.NewGuid().ToString( "N" ), book.Revision, op, name, "", value, book.Generation ) );

	static void Editors( List<string> failures )
	{
		var schema = Schema();
		var book = new SBDesignBook( schema );
		var one = new SBDesignSession( schema );
		var two = new SBDesignSession( schema );
		var viewer = new SBDesignSession( schema );
		var mount = new SBDesignWire( book, "customchat", null );
		var initial = new SBDesignPublication( book, null, text => Pieces( text ) );
		foreach ( var session in new[] { one, two, viewer } ) { Live( session, initial.Parts( null ) ); Send( session, mount.Editor( session != viewer ) ); }
		if ( one.Info( "chatbox" ) != "customchat" || viewer.Info( "chatbox" ) != "" ) failures.Add( "Wrong editor mount audience." );
		string pending = null;
		one.Send = payload => pending = payload;
		two.Send = payload => pending = payload;
		two.Edit( "set", "title", "Other editor" );
		two.Edit( "save", "One", "" );
		var stale = new SBDesignEdit( schema, pending );
		one.Edit( "set", "title", "Only staff" );
		one.Edit( "save", "One", "" );
		var save = new SBDesignEdit( schema, pending );
		var visible = book.Commit( save, text => null );
		var wire = new SBDesignWire( book, "customchat", save );
		if ( wire.Editor( true ) is null || visible || wire.Editor( false ) is not null ) failures.Add( "A save was sent outside the editor audience." );
		Send( one, wire.Editor( true ) );
		Send( two, wire.Editor( true ) );
		if ( one.Info( "name" ) != "One" || one.Info( "dirty" ) != "false" || one.Info( "used" ) != book.Used.ToString() || one.Info( "maximum" ) != "524288" ) failures.Add( "Editor acknowledgment lost name, dirty state or byte budget." );
		if ( two.Draft.Get( "title" ) != "Other editor" || two.Info( "status" ) != SBDesignBook.Conflict ) failures.Add( "External change clobbered a draft." );
		try { book.Commit( stale, text => null ); failures.Add( "A stale editor overwrote a newer revision." ); }
		catch ( Exception error ) { if ( error.Message != SBDesignBook.Conflict ) failures.Add( error.Message ); }
		pending = null;
		two.Edit( "save", "One", "" );
		if ( pending is not null || two.Info( "status" ) != SBDesignBook.Conflict ) failures.Add( "Conflict silently rebased." );
		pending = null;
		one.Edit( "new", "", "" );
		one.Edit( "save", "Repeat", "" );
		if ( pending is not null ) failures.Add( "A gesture sent two server changes." );
		one.Begin();
		one.Edit( "set", "row.0.link", "One" );
		one.Edit( "set", "row.1.link", "Bold" );
		one.Edit( "publish", "Live", "" );
		var publish = new SBDesignEdit( schema, pending );
		if ( !book.Commit( publish, text => null ) ) failures.Add( "New publication was not broadcast." );
		wire = new SBDesignWire( book, "customchat", publish );
		var live = new SBDesignPublication( book, initial, text => Pieces( text ) );
		Live( viewer, live.Parts( initial.Ids ) );
		Live( one, live.Parts( initial.Ids ) );
		Send( one, wire.Editor( true ) );
		if ( viewer.Info( "saved" ) != "" || viewer.Find( "One", false ).Get( "title" ) != "Only staff" || viewer.Find( "Bold", false ).Get( "size" ) != "80" || book.Links.Count != 2 ) failures.Add( "Missing explicit publication links or leaked private list." );
		one.Begin();
		one.Edit( "publish", "Live", "" );
		if ( book.Commit( new SBDesignEdit( schema, pending ), text => "Unexpected write" ) ) failures.Add( "Repeated publication was broadcast." );
		var privateCopy = schema.Initial().Copy();
		privateCopy.Set( "title", "Secret new value" );
		book.Commit( Edit( book, "save", "One", privateCopy ), text => null );
		var next = new SBDesignWire( book, "", null );
		var late = new SBDesignPublication( book, null, text => Pieces( text ) );
		if ( string.Join( "", late.Parts( null ) ).Contains( "Secret" ) || next.Editor( false ) is not null || book.Links["One"].Get( "title" ) != "Only staff" ) failures.Add( "Private edits changed a public link." );
		book.Commit( Edit( book, "delete", "One", null ), text => null );
		if ( book.Links["One"].Get( "title" ) != "Only staff" ) failures.Add( "Deleting the saved row removed its published copy." );
		Send( two, SBDesignWire.Provider( "replacement" ) );
		if ( two.Info( "chatbox" ) != "replacement" || two.Draft.Get( "title" ) != "Other editor" ) failures.Add( "Provider update reset the editor." );
		Send( two, SBDesignWire.Closed );
		if ( two.Info( "saved" ) != "" || two.Info( "chatbox" ) != "" || two.Draft.Get( "title" ) == "Other editor" || two.Info( "undo" ) == "true" ) failures.Add( "Revoked manager retained unpublished state." );
	}

	static void Transfer( List<string> failures )
	{
		var t = new SBDesignTransfer( SBDesignEdit.Maximum );
		var a = new string( 'a', 32 );
		var b = new string( 'b', 32 );
		var body = new string( 'x', 6000 );
		t.Add( 0, 3, a + body, 0 );
		if ( t.Add( 2, 3, a + "last", 0 ) is not null || t.Add( 1, 3, a + body, 0 ) is not null || t.Add( 2, 3, a + "last", 0 ) is not null ) failures.Add( "Accepted missing or out-of-order chunks." );
		t.Add( 0, 2, b + body, 0 );
		t.Add( 0, 2, b + body, 0 );
		if ( t.Add( 1, 2, b + "repeat", 0 ) is not null ) failures.Add( "Repeated piece committed." );
		t.Add( 0, 2, a + body, 0 );
		if ( t.Add( 1, 2, b + "splice", 0 ) is not null ) failures.Add( "Mixed document chunks." );
		t.Add( 0, 2, b + body, 0 );
		if ( t.Add( 1, 2, b + "late", 11 ) is not null ) failures.Add( "Timed-out transfer committed." );
		t.Add( 0, 2, a + body, 12 );
		if ( t.Add( 1, 2, a + "ok", 12 ) != body + "ok" || t.Add( 1, 2, a + "ok", 12 ) is not null ) failures.Add( "Transfer did not recover exactly once." );
		for ( int i = 0; i < 41; i++ ) if ( t.AllowPiece( 0 ) != (i < 40) || t.AllowEdit( 0 ) != (i < 4) ) failures.Add( "Upload or edit rate was not enforced." );
		if ( !t.AllowPiece( 5 ) || !t.AllowEdit( 5 ) ) failures.Add( "Expired rate slots stayed blocked." );
		var paced = new SBDesignTransfer( SBDesignWire.Maximum );
		paced.Add( 0, 2, a + body, 0 );
		if ( paced.Add( 1, 2, a + "done", 15 ) != body + "done" ) failures.Add( "A paced authorized snapshot expired behind other viewers." );
	}

	public static List<string> Run()
	{
		var failures = Declarations();
		Portable( failures );
		Local( failures );
		Editors( failures );
		Transfer( failures );
		return failures;
	}
}
