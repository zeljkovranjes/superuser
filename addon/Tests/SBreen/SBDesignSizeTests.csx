/// <summary>Exercise the serialized limits, including private rows that have diverged from every live link.</summary>
public static class SBDesignSizeTests
{
	public static SBDesign Sized( SBDesignSchema schema, int length, string marker, bool links )
	{
		var design = new SBDesign( schema );
		design.Values["mark"] = marker + "\\\"\ud83c\udf0d日本語";
		if ( links ) for ( int i = 0; i < 12; i++ ) design.Values["link." + i] = "D" + i;
		var left = length - design.Export().Length;
		for ( int i = 0; left > 0; i++ )
		{
			var key = "t." + i;
			left -= key.Length + 6;
			var n = Math.Min( left, 2048 );
			if ( left > n && left - n < 12 ) n -= 12;
			design.Values[key] = new string( 'x', n );
			left -= n;
		}
		return design;
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		var schema = new SBDesignSchema();
		schema.Add( "t.*:text:2048=;link.*:design=;mark:text:128=" );
		var portable = new SBDesignSchema { Module = "docprobe", Version = "1.0.1" };
		portable.Add( "t.*:text:2048=;mark:text:128=" );
		var limit = Sized( portable, 24576, "portable", false );
		var editor = new SBDesignSession( portable );
		if ( editor.Import( limit.Export() ) != "" || editor.Export().Length > SBDesign.PortableMaximum || editor.Import( editor.Export() ) != "" || !editor.Draft.Same( limit ) ) failures.Add( "Portable marker broke the 24 Ki round trip." );
		var original = new SBDesignBook( portable );
		string disk = null;
		original.Commit( SBDesignTests.Edit( original, "save", "Full", limit ), json => { disk = json; return null; } );
		original.Commit( SBDesignTests.Edit( original, "publish", "Full", limit ), json => { disk = json; return null; } );
		var upgrade = new SBDesignSchema { Module = portable.Module, Version = "100.100.100" };
		upgrade.Add( "t.*:text:2048=;mark:text:128=" );
		var upgraded = new SBDesignBook( upgrade );
		upgraded.Load( disk );
		if ( !upgraded.Active.Same( limit ) || !upgraded.Saved["Full"].Same( limit ) || !upgrade.Import( editor.Export() ).Same( limit ) ) failures.Add( "Version growth made a full saved or exported document unreadable." );
		editor.Edit( "set", "mark", limit.Get( "mark" ) + "x" );
		if ( !editor.Draft.Same( limit ) || !editor.Info( "status" ).Contains( "24576" ) ) failures.Add( "Overflow left an unexportable draft." );
		var at = Sized( schema, 24576, "maximum", false );
		var text = at.Export();
		if ( text.Length != 24576 || !schema.Read( text, true ).Same( at ) || !text.Contains( "\\u" ) || !text.Contains( "\\\\" ) ) failures.Add( "Escaped document at 24576 did not round trip." );
		try { schema.Read( text + " ", true ); failures.Add( "Oversize import accepted." ); } catch ( Exception ) { }
		at.Values["mark"] += "x";
		try { at.Export(); failures.Add( "Oversize document exported." ); } catch ( Exception ) { }
		var book = new SBDesignBook( schema ) { Quota = new SBDataQuota() };
		string saved = null;
		int writes = 0;
		Func<string, string> save = value => { saved = value; writes++; return null; };
		for ( int i = 0; i < 12; i++ ) book.Commit( SBDesignTests.Edit( book, "save", "D" + i, Sized( schema, 21000, "old" + i, false ) ), save );
		var live = Sized( schema, 21000, "live", true );
		book.Commit( SBDesignTests.Edit( book, "publish", "Published", live ), save );
		var packet = new SBDesignPublication( book, null, value => SBDesignTests.Pieces( value ) ).Parts( null );
		var session = new SBDesignSession( schema );
		SBDesignTests.Live( session, packet );
		if ( writes != 13 || SuperuserJson.Array( SuperuserJson.Parse( saved ), "documents", 25, "file" ).Count != 13 || !session.Active.Same( live ) || !session.Find( "D11", false ).Same( book.Saved["D11"] ) ) failures.Add( "Publish duplicated saved documents, wrote more than once or lost a link in transfer." );
		for ( int i = 0; i < 11; i++ ) book.Commit( SBDesignTests.Edit( book, "save", "D" + i, Sized( schema, 21000, "new" + i, false ) ), save );
		book.Commit( SBDesignTests.Edit( book, "save", "D11", Sized( schema, 1200, "new11", false ) ), save );
		var room = 1200 + SuperuserModuleData.MaximumLength - saved.Length;
		book.Commit( SBDesignTests.Edit( book, "save", "D11", Sized( schema, room, "new11", false ) ), save );
		if ( saved.Length != 524288 || book.Used != saved.Length || SuperuserJson.Array( SuperuserJson.Parse( saved ), "documents", 25, "file" ).Count != 25 ) failures.Add( "25 distinct documents did not reach the file bound: " + saved.Length );
		var before = book.Revision;
		var tooBig = Sized( schema, room + 1, "new11", false );
		try { book.Commit( SBDesignTests.Edit( book, "save", "D11", tooBig ), save ); failures.Add( "Allowed 524289 serialized characters." ); }
		catch ( Exception error ) { if ( !error.Message.Contains( "524288/524288" ) || !error.Message.Contains( "524289" ) || !error.Message.Contains( "Delete" ) ) failures.Add( error.Message ); }
		if ( writes != before || book.Revision != before || book.Used != 524288 || !book.Active.Same( live ) || book.Saved["D11"].Same( tooBig ) ) failures.Add( "Failed save changed the visible revision." );
		var files = new SuperuserModuleData();
		var store = new SuperuserMemoryStore();
		var file = SBDesignBook.File( true );
		var errorReason = files.Check( store, "docprobe", file, saved, 100 ) ?? files.Apply( store, "docprobe", file, saved, 1, 100 );
		if ( errorReason is not null ) failures.Add( errorReason );
		var path = SuperuserModuleData.BasePath( "docprobe", file ) + ".a.json";
		var record = store.Read( path );
		if ( !SuperuserRemotePaths.IsSafe( path ) || record is null || !SuperuserRemoteTable.Carried( path, record, record.Length ) || record.Length * 2 + path.Length + 7 > 2000000 ) failures.Add( "Remote restore cannot carry the maximum wrapped record." );
		var restored = new SBDesignBook( schema );
		restored.Load( new SuperuserModuleData().Read( store, "docprobe", file, 101 ) );
		if ( restored.Used != 524288 || restored.Revision != before || restored.Links.Count != 12 || restored.Saved.Count != 12 || !restored.Active.Same( live ) ) failures.Add( "Full book did not survive the module-data reader." );
		for ( int i = 0; i < 12; i++ )
		{
			var name = "D" + i;
			if ( !restored.Links[name].Get( "mark" ).StartsWith( "old" + i ) || !restored.Saved[name].Get( "mark" ).StartsWith( "new" + i ) ) failures.Add( "Mixed private and public generations." );
		}
		var shared = new SBDesignBook( schema ) { Quota = new SBDataQuota() };
		shared.Quota.Account( "other", SBDataQuota.Maximum - 18000 );
		try { shared.Commit( SBDesignTests.Edit( shared, "save", "One", live ), save ); failures.Add( "Document bypassed existing tables' quota." ); } catch ( Exception ) { }
		shared.Commit( SBDesignTests.Edit( shared, "save", "One", Sized( schema, 16000, "new", false ) ), save );
		if ( shared.Maximum != 18000 || shared.Quota.Reserve( "more", 2000 ) ) failures.Add( "Other tables bypassed document usage." );
		return failures;
	}
}
