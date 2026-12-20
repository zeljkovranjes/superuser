public static class SBRecordTests
{
	const string Module = "module \"locker\" {} ";
	const string Collection = "ui.collection(\"items\",\"Item\",\"Details\",spatial:true,scope:\"map\",templates:true,perm:\"locker.manage\"); ";
	const string Variant = "ui.variant(\"weight\",\"Weight\",\"Physics\",\"Active\",\"box\",\"Mass\",quick:true); ";
	const string Attribute = "ui.attribute(\"weight\",\"scale\",\"Scale\",\"number\",\"1\",min:-2,max:5); ";
	const string Row = "{\"id\":\"\",\"name\":\"North\",\"priority\":3,\"color\":\"#aabbcc\",\"shape\":\"box:0,0,0;4,6,8\",\"parts\":[]}";

	public static List<string> Run()
	{
		var failures = new List<string>();
		var render = "on(\"editor.render\")() { editor.strip(\"top\"); editor.label(editor.name()); editor.label(editor.height() + \"u\"); }";
		var local = SBCompiler.Compile( Module + Collection + "ui.end(); on(\"join\")(p) {print(p.name);} " + render + " on(\"editor.place\")(p){editor.set(\"last\",p);}" );
		var projected = SBRecordSchema.Read( SBViewWire.Tree( local, new Dictionary<string,string>() )[0].Children[0] );
		var handlers = new SBParser( projected.EditorSource, null ).EditorHandlers();
		if ( handlers.Count != 2 || handlers[0].Name != "editor.render" || handlers[1].Args[0].Type != "string" || projected.EditorSource.Contains( "print" ) )
			failures.Add( "The client must receive only local editor callbacks, with complete typed bodies." );
		foreach ( var bad in new[] { "on(\"join\")(p){}", "on(\"editor.drag\")(h){kv.set(\"a\",\"b\");}", "on(\"editor.open\")(){print(1);}",
			"on(\"editor.undo\")(){editor.bind(\"map\",\"j\");}", "on(\"editor.render\")(){editor.setSnap(32);}", "on(\"editor.render\")(){editor.set(\"x\",\"y\");}", render + render } )
		{
			try { new SBParser( bad, null ).EditorHandlers(); failures.Add( "Unsafe editor projection: " + bad ); }
			catch ( Exception ) { }
		}
		var program = SBCompiler.Compile( Module + "ui.page(\"Storage\"); " + Collection + Variant + Attribute
			+ "ui.attribute(\"weight\",\"mode\",\"Mode\",\"select\",\"small\",options:\"small|large\"); ui.end(); ui.stat(\"After\",\"ok\");" );
		var page = SBViewWire.Tree( program, new Dictionary<string, string>(), true )[0];
		var schema = SBRecordSchema.Read( page.Children[0] );
		if ( page.Children.Count != 2 || !schema.Templates || !schema.Spatial || schema.Perm != "locker.manage" || schema.Scope != "map"
			|| !schema.Variants[0].Quick || schema.Variants[0].Fields[0].Min != -2 || schema.Variants[0].Fields[1].Options != "small|large" )
			failures.Add( "The projected collection lost its declaration boundaries or field metadata." );
		foreach ( var invalid in new[] { Variant, Collection + "ui.end();" + Attribute, Collection + "ui.card();", Collection + "ui.end();" + Collection,
			render, Collection + "ui.end(); on(\"join\")(p){editor.name();}", Collection + "ui.end(); on(\"editor.open\")(){ players.kick(caller,\"x\"); }",
			"settings { title:string=\"x\" } " + Collection + "ui.end(); on(\"editor.render\")(){ editor.label(settings.title); }",
			Collection.Replace( "locker.manage", "other.manage" ), Collection.Replace( ",perm:\"locker.manage\"", "" ), Collection.Replace( "map", "client" ),
			Collection + Attribute + Variant, Collection + Variant + Variant, Collection + Variant + Attribute + Attribute,
			Collection + Variant.Replace( "quick:true", "quick:true,repeatable:true" ), Collection + Variant + Attribute.Replace( "min:-2", "min:6" ),
			Collection + Variant + Attribute.Replace( "\"1\"", "\"NaN\"" ), Collection + Variant + "ui.attribute(\"weight\",\"x\",\"X\",\"select\",\"z\",options:\"x|y\");",
			Collection + Variant + "ui.attribute(\"weight\",\"x\",\"X\",\"sound\",\"../private.sound\");",
			"settings { k:string=\"Scale\" } " + Collection + Variant + Attribute.Replace( "\"Scale\"", "settings.k" ),
			"command \"info\"(){perm:\"locker.manage\";print(records.count())}",
			Collection.Replace( "spatial:true", "spatial:false" ) + "ui.end(); command \"info\"(){perm:\"locker.manage\";print(records.shape(\"first\"))}" } )
		{
			var result = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", Module + invalid } } );
			if ( result.Program is not null ) failures.Add( "Unsafe collection declaration accepted: " + invalid );
		}
		var plain = SBCompiler.Compile( Module + "ui.collection(\"entries\",\"Entry\",\"Details\",perm:\"locker.manage\");" );
		var entry = SuperuserJson.Parse( Row );
		entry["id"] = JsonValue.Create( "one" );
		entry["shape"] = JsonValue.Create( "" );
		plain.Collection.Validate( entry );
		var notch = "prism:0:10:0,0,0;8,0,0;8,8,0;6,8,0;6,2,0;2,2,0;2,8,0;0,8,0";
		if ( !SBGeometry.Contains( notch, SBRecordCenter.Of( notch ) ) || SBRecordCenter.Of( "box:0,0,0;4,6,8" ) != "2,3,4" )
			failures.Add( "Travel chose a point outside the saved footprint or missed the center." );
		Transactions( failures, program.Collection );
		return failures;
	}

	static void Transactions( List<string> failures, SBRecordSchema schema )
	{
		var book = new SBRecordBook( schema, "maps/a.scene" );
		var other = new SBRecordBook( schema, "maps/b.scene" );
		var store = new SuperuserMemoryStore();
		var files = new SuperuserModuleData();
		var key = book.FileName;
		Func<string, string> save = text => files.Apply( store, "locker", key, text, files.NextGeneration( store, "locker", key, 1000 ), 1000 );
		var initial = book.Revision;
		var first = SuperuserJson.Parse( Row );
		first["count"] = JsonValue.Create( 42 );
		var id = book.Commit( initial, false, first, "1", save );
		var second = book.Commit( book.Revision, false, SuperuserJson.Parse( Row ), "2", save );
		if ( book.Rows[0]["id"].GetValue<string>() != (string.CompareOrdinal( id, second ) < 0 ? id : second) || book.Find( id ).ContainsKey( "count" ) )
			failures.Add( "Equal-priority records lost their stable ID order or saved a client count." );
		var args = new List<SBValue> { SBDataValue.Text( id ), SBDataValue.Text( "weight" ), SBDataValue.Text( "scale" ), SBDataValue.Text( "3.5" ) };
		var edit = book.Draft( "records.set", args );
		edit["priority"] = JsonValue.Create( 99L );
		edit = SuperuserJson.Parse( edit.ToJsonString() );
		book.Commit( book.Revision, false, edit, "3", save );
		var version = book.Revision;
		var saved = files.Read( store, "locker", key, 1000 );
		var restored = new SBRecordBook( schema, "maps/a.scene" );
		restored.Load( saved );
		var part = restored.Rows[0]["parts"][0];
		if ( restored.Revision != version || SBRecordBook.Id( restored.Rows[0] ) != id || restored.Author( id ) != "3" || restored.Author( second ) != "2"
			|| part["config"]["scale"].GetValue<string>() != "3.5" || part["config"]["mode"].GetValue<string>() != "small" || !part["enabled"].GetValue<bool>() )
			failures.Add( "Reload lost a singleton's defaults, author, priority or revision." );
		if ( files.Read( store, "locker", other.FileName, 1000 ) is not null ) failures.Add( "A different map shared the document." );
		try { other.Load( saved ); failures.Add( "A misfiled map document was accepted." ); } catch ( Exception ) { }
		var before = store.Written.Count;
		var remove = restored.Draft( "records.delete", args );
		try { restored.Commit( initial, true, remove, "1", save ); failures.Add( "An old revision could delete a newer edit." ); } catch ( Exception ) { }
		foreach ( var invalid in new[] { "NaN", "1e1", "6", "", "-3" } )
		{
			args[3] = SBDataValue.Text( invalid );
			try { restored.Commit( version, false, restored.Draft( "records.set", args ), "1", save ); failures.Add( "Invalid numeric edit accepted: " + invalid ); } catch ( Exception ) { }
		}
		foreach ( var bad in new[] { "0,0,0", "sphere:1.0:0,0,0", "box:4,6,8;0,0,0" } )
		{
			var draft = SuperuserJson.Parse( Row );
			draft["shape"] = JsonValue.Create( bad );
			try { restored.Commit( version, false, draft, "1", save ); failures.Add( "Invalid spatial record accepted." ); } catch ( Exception ) { }
		}
		var duplicate = (JsonObject)restored.Rows[0].DeepClone();
		var parts = duplicate["parts"] as JsonArray;
		parts.Add( parts[0].DeepClone() );
		try { restored.Commit( version, false, duplicate, "1", save ); failures.Add( "Duplicate singleton accepted." ); } catch ( Exception ) { }
		if ( store.Written.Count != before ) failures.Add( "A rejected edit reached persistence." );
		store.CutWrites = true;
		try { restored.Commit( version, true, remove, "1", save ); failures.Add( "An interrupted delete succeeded." ); } catch ( Exception ) { }
		if ( restored.Revision != version || restored.Author( id ) != "3" || restored.Find( id ) is null || other.Rows.Count != 0 ) failures.Add( "A failed edit or map load published partial state." );
		store.CutWrites = false;
		restored.Commit( version, true, remove, "1", save );
		book.Load( files.Read( store, "locker", key, 1000 ) );
		if ( book.Author( id ) != "" || book.Rows.Count != 1 || SBRecordBook.Id( book.Rows[0] ) != second ) failures.Add( "Delete left orphan data or affected the wrong record." );
	}
}
