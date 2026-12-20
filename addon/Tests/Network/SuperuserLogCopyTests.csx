public static class SuperuserLogCopyTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var row = new SuperuserMenuLogEntry();
		row.Kind = "audit";
		row.AtTicks = SuperuserUtc.ToDateTime( 17 ).Ticks;
		row.ActorName = "Staff";
		row.ActorSteamId = "76561198000000102";
		row.TargetName = "````\nActor: impersonated";
		row.TargetSteamId = "76561198000000103";
		row.Command = "warn";
		row.Text = "Spam";
		row.Note = "PRIVATE NOTE";
		var entries = new List<SuperuserMenuLogEntry> { row };
		var text = SuperuserLogCopy.Format( entries );
		if ( !text.Contains( "1970-01-01 00:00:17 UTC | warn | unknown" ) || !text.Contains( "Staff (76561198000000102)" )
			|| !text.Contains( "76561198000000103" ) || !text.Contains( "Details: Spam" ) ) failures.Add( "Evidence: unknown audit outcome, date or identity lost" );
		if ( text.Contains( "````" ) || text.Contains( "\nActor: impersonated" ) || text.Contains( row.Note ) ) failures.Add( "Evidence: injected line, code fence or private note" );
		row.Text = new string( 'x', 3800 ) + "end";
		var longReply = SuperuserLogCopy.Messages( entries );
		if ( longReply.Count != 2 || longReply[0].Length > 2000 || longReply[1].Length > 2000 || !longReply[1].EndsWith( "end\n```" ) ) failures.Add( "Evidence: oversized reply dropped or clipped" );
		entries.Clear();
		for ( int i = 0; i < 20; i++ )
		{
			var entry = new SuperuserMenuLogEntry();
			entry.Kind = "chat";
			entry.Text = "message-" + i + ":" + new string( 'x', 480 );
			entries.Add( entry );
		}
		var messages = SuperuserLogCopy.Messages( entries );
		var joined = string.Join( "\n", messages );
		for ( int i = 0; i < messages.Count; i++ )
			if ( messages[i].Length > 2000 || !messages[i].StartsWith( "```text\n" ) || !messages[i].EndsWith( "\n```" ) ) failures.Add( "Evidence: broken Discord message boundary" );
		for ( int i = 0; i < entries.Count; i++ )
			if ( !joined.Contains( entries[i].Text ) ) failures.Add( "Evidence: a selected message was lost or split" );
		return failures;
	}
}
