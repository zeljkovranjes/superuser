public static class SBCasePreview
{
	static SBArchiveSnapshot Snapshot()
	{
		const string text = "{\"id\":\"demo\",\"streams\":[[\"a\",12,\"later\",10,\"first\"],[\"b\",11,\"second\"]]}";
		var info = new SBArchiveEntry { Id = "demo", Start = 10, End = 12, Title = "Clip", Event = "evt", Badge = "blue", Target = "", Created = 77, Bytes = text.Length };
		return SBArchiveSnapshot.Decode( info, text );
	}

	// Exercise both the lexical checker and the runtime host: an untrusted recording
	// must not acquire staff operations even if an old program was already compiled.
	public static string Denied( string name )
	{
		var blocked = false;
		try { SBCompiler.Compile( "module \"massprobe\" {} on(\"preview.frame\")(){ " + name + "(); }" ); }
		catch ( Exception error ) { blocked = error.Message.Contains( "Call not available in this context: " + name ); }
		if ( !blocked ) throw new Exception( "Missing compile-time restriction on " + name );
		var run = new SBPreviewRun( new SBProgram(), Snapshot() );
		try
		{
			run.Call( name, new List<SBValue>(), new Dictionary<string, SBValue>() );
			return "allowed";
		}
		finally { run.Close(); }
	}

	public static string Render( string source )
	{
		var run = new SBPreviewRun( SBCompiler.Compile( source ), Snapshot() );
		try
		{
			run.Keys.Add( "w" );
			run.DragX = 3;
			run.DragY = -4;
			run.Wheel = 2;
			if ( !run.Frame( 0, "", 0 ) ) return "closed";
			run.Press( "space" );
			if ( !run.Frame( 0.125, "seek", 11 ) ) return "closed";
			var draws = new List<string>();
			foreach ( var draw in run.Draws )
			{
				var values = new List<string>();
				foreach ( var arg in draw.Args ) values.Add( arg.Text );
				draws.Add( draw.Name + ":" + string.Join( "|", values ) );
			}
			return string.Join( "\n", draws );
		}
		finally { run.Close(); }
	}
}
