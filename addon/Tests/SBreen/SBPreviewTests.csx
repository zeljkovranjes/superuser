public static class SBPreviewTests
{
	const string Module = "module \"sceneview\" {}\n";

	static SBArchiveSnapshot Snapshot()
	{
		const string text = "{\"id\":\"item\",\"streams\":[[\"body\",14,\"16,2,7\",10,\"0,2,7\",15,\"19,2,7\"]]}";
		return SBArchiveSnapshot.Decode( new SBArchiveEntry { Id = "item", Start = 10, End = 15, Bytes = text.Length }, text );
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		var program = SBCompiler.Compile( Module
			+ "on(\"preview.frame\")(dt,action,value){"
			+ "if action == \"open\" { preview.set(\"t\", archive.start(archive.current())) }"
			+ "if action == \"seek\" { preview.set(\"t\", value) }"
			+ "if action == \"exit\" { preview.close() }"
			+ "preview.scrub(\"seek\",text.number(preview.get(\"t\")),10,15) preview.label(text.string(dt)) }"
			+ "on(\"preview.stream\")(key){ let t = text.number(preview.get(\"t\")) let i = archive.index(key,t) "
			+ "let f = math.inverseLerp(archive.time(key,i),archive.time(key,i+1),t) "
			+ "let x = math.lerp(space.x(archive.at(key,i)),space.x(archive.at(key,i+1)),f) "
			+ "preview.avatar(key,\"\",space.point(x,2,7),\"0,90,0\",\"1,0.751234568,-1.5\") preview.each(key,10,14) }"
			+ "on(\"preview.point\")(key,i){ preview.mark(archive.time(key,i),preview.alpha(\"#123456\",0.5),archive.at(key,i)) }" );
		var viewer = new SBPreviewRun( SBCompiler.Compile( program.PreviewSource ), Snapshot() );
		viewer.Frame( 1, "seek", 12 );
		if ( viewer.Draws[2].Text( 2 ) != "0,2,7" || viewer.Draws[1].Text( 0 ) != "0" ) failures.Add( "A new surface must initialize at open with no previous input or elapsed time." );
		viewer.Frame( 0.125, "seek", 11 );
		var draws = viewer.Draws;
		var scale = draws[2].Scale( 4 );
		if ( draws.Count != 5 || draws[0].Number( 1 ) != 11 || draws[1].Text( 0 ) != "0.125" || draws[2].Text( 2 ) != "4,2,7"
			|| scale is null || scale[0] != 1 || scale[1] != 0.751234568 || scale[2] != -1.5 )
			failures.Add( "A seek must deliver real timestamps, unmodified nonuniform scale and the position computed in script." );
		if ( draws[3].Number( 0 ) != 14 || draws[4].Number( 0 ) != 10 || draws[3].Text( 1 ) != "#12345680" || draws[3].Text( 2 ) != "16,2,7" )
			failures.Add( "Windowed point dispatch must preserve exact endpoints, newest first." );
		viewer.Frame( 0.25, "", 0 );
		if ( viewer.Draws[2].Text( 2 ) != "4,2,7" ) failures.Add( "The host advanced the script clock without being asked." );
		if ( viewer.Frame( 0, "exit", 0 ) || viewer.Frame( 0, "", 0 ) || draws.Count != 0 || !viewer.Closed ) failures.Add( "A closed preview retained the previous frame or could be restarted." );
		var again = new SBPreviewRun( program, Snapshot() );
		again.Frame( 0, "", 0 );
		again.Close();
		if ( again.Frame( 0, "", 0 ) || again.Draws.Count > 0 ) failures.Add( "External revocation did not release the viewer." );
		foreach ( var call in new[] { "people.count()", "kv.get(\"private\")", "server.clock()", "archive.delete(\"item\")", "space.trace(\"0,0,0\",\"1,0,0\")", "preview.each(\"body\",0,14)" } )
		{
			try { SBCompiler.Compile( Module + "on(\"preview.frame\")(){" + call + "}" ); }
			catch ( Exception ) { continue; }
			failures.Add( "Client preview accepted " + call );
		}
		foreach ( var path in new[] { "../body.vmdl", "file:///body.vmdl", "https://example.com/body.vmdl", "org.model", "models/hat.prefab", "mount://game/../body.vmdl" } )
			if ( SBPreviewDraw.LocalPath( path ) != "" ) failures.Add( "An untrusted model reference escaped the local asset boundary: " + path );
		if ( SBPreviewDraw.LocalPath( "models/body.vmdl_c" ) != "models/body.vmdl" ) failures.Add( "Compiled local models must remain usable." );
		Controls( failures );
		Markers( failures );
		Priority( failures );
		Revocation( failures );
		return failures;
	}

	static void Controls( List<string> failures )
	{
		var program = SBCompiler.Compile( Module
			+ "on(\"preview.frame\")(dt,action,value){"
			+ "if preview.pressed(\"h\") { return }"
			+ "preview.scenery(\"map\") preview.card(\"fold\",\"Subject\",\"https://invalid\",\"#aabbcc\",\"Tag\",\"warning\",\"Details\",value==1) "
			+ "preview.group(\"left\") preview.icon(\"run\",\"play\",\"Start\",preview.pressed(\"space\"),\"primary\") "
			+ "preview.readout(preview.clock(59.96),preview.clock(-1)) "
			+ "preview.group(\"center\") preview.segments(\"mode\",1,\"A,B\",\"First,Second\") "
			+ "preview.group(\"right\") preview.exit(\"Leave\") }" );
		var run = new SBPreviewRun( SBCompiler.Compile( program.PreviewSource ), Snapshot() );
		run.Press( "h" );
		run.Frame( 0, "", 0 );
		var shown = run.Draws;
		if ( shown[1].Text( 2 ) != "" || shown[4].Text( 0 ) != "01:00.0" || shown[4].Text( 1 ) != "00:00.0" )
			failures.Add( "A card accepted an arbitrary avatar or an elapsed time did not round across the minute." );
		if ( run.Press( "escape" ) || run.Press( "x" ) ) failures.Add( "The preview intercepted an undeclared key." );
		run.Press( "space" );
		run.Frame( 0, "fold", 1 );
		if ( shown[1].Text( 7 ) != "true" || shown[3].Text( 3 ) != "true" ) failures.Add( "A hotkey and click in the same frame must both reach the script." );
		run.Frame( 0, "", 0 );
		if ( shown[3].Text( 3 ) != "false" ) failures.Add( "A single press was delivered twice." );
		run.Press( "h" );
		run.Frame( 0, "", 0 );
		if ( shown.Count != 0 ) failures.Add( "Hiding all controls left old HUD content visible." );
		run.Close();
	}

	static void Markers( List<string> failures )
	{
		var text = "{\"id\":\"item\",\"streams\":[[\"ticks\",15,\"4:Last;4:cyan;\",10,\"4:Open;6:danger;\",10,\"3:Tie;7:warning;\",11,\"broken\"";
		for ( int i = 0; i < 130; i++ ) text += ",15,\"1:X;4:info;\"";
		text += "]]}";
		var data = SBArchiveSnapshot.Decode( new SBArchiveEntry { Id = "item", Start = 10, End = 15, Bytes = text.Length }, text );
		var program = SBCompiler.Compile( Module + "on(\"preview.frame\")(){ preview.marks(\"ticks\") preview.marks(\"ticks\") }" );
		var run = new SBPreviewRun( program, data );
		run.Frame( 0, "", 0 );
		var marks = run.Draws;
		if ( marks.Count != 127 || marks[0].Text( 2 ) != "Open · 00:00.0" || marks[1].Text( 1 ) != "warning"
			|| marks[1].Text( 2 ) != "Tie · 00:00.0" || marks[2].Text( 2 ) != "Last · 00:05.0" || marks[2].Number( 0 ) != 15 )
			failures.Add( "Bound markers must keep timestamp order and ties, skip malformed labels and respect the shared row limit." );
		run.Close();
	}

	static void Priority( List<string> failures )
	{
		var rows = new List<string>();
		for ( int i = 0; i < 128; i++ ) rows.Add( "[\"source" + i + "\",10,\"ok\"]" );
		rows.Add( "[\"selected\",10,\"first\",10,\"last\"]" );
		var text = "{\"id\":\"item\",\"streams\":[" + string.Join( ",", rows ) + "]}";
		var data = SBArchiveSnapshot.Decode( new SBArchiveEntry { Id = "item", Start = 10, End = 15, Bytes = text.Length }, text );
		var program = SBCompiler.Compile( Module
			+ "on(\"preview.frame\")(){ preview.order(\"selected\") } "
			+ "on(\"preview.stream\")(key){ preview.each(key,10,10) } "
			+ "on(\"preview.point\")(key,i){ preview.label(key+archive.at(key,i)) }" );
		var run = new SBPreviewRun( program, data );
		run.Frame( 0, "", 0 );
		if ( run.Draws.Count != 128 || run.Draws[0].Text( 0 ) != "selectedlast" || run.Draws[1].Text( 0 ) != "selectedfirst"
			|| run.Draws[2].Text( 0 ) != "source0ok" || run.Draws[127].Text( 0 ) != "source125ok" )
			failures.Add( "Priority streams outside the first page must be drawn first without losing ties or exceeding the shared draw budget." );
		run.Close();
	}

	static void Revocation( List<string> failures )
	{
		var program = SBCompiler.Compile( Module + "on(\"preview.frame\")(){ preview.label(\"private\") preview.set(\"\",1) }" );
		var run = new SBPreviewRun( program, Snapshot() );
		try
		{
			run.Call( "archive.delete", new List<SBValue> { SBDataValue.Text( "item" ) }, new Dictionary<string, SBValue>() );
			failures.Add( "A non-read operation reached the preview host." );
		}
		catch ( Exception error ) { if ( !error.Message.Contains( "Not available" ) ) failures.Add( error.Message ); }
		try { run.Frame( 0, "", 0 ); }
		catch ( Exception error ) { if ( !error.Message.Contains( "state limit" ) ) failures.Add( error.Message ); }
		if ( !run.Closed || run.Draws.Count != 0 ) failures.Add( "A fault must fail closed and discard partially drawn private content." );
	}
}
