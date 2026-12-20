public static class SuperuserChatLogTests
{
	const long Now = 1796472000;

	static SuperuserMenuLogEntry Message( int i )
	{
		var row = new SuperuserMenuLogEntry();
		row.Kind = "chat";
		row.AtTicks = SuperuserUtc.ToDateTime( Now + i ).Ticks;
		row.ActorSteamId = "76561198000000001";
		row.ActorName = "Renée";
		row.Text = "Public: " + i;
		row.Arrival = 42;
		return row;
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		var disk = new SuperuserMemoryStore();
		var store = new SuperuserHandoffStore( disk, true );
		var chat = new SuperuserChatLog();
		chat.Open( store, Now );
		for ( int i = 0; i <= 200; i++ ) chat.Add( Message( i ) );
		if ( chat.Flush( store ) is not null || store.Carried.Count != 0 ) failures.Add( "Keep chat on this host only" );
		var next = new SuperuserChatLog();
		next.Open( store, Now + 300 );
		if ( next.Lines.Count != 200 || next.Lines[0].Text != "Public: 1" || next.Lines[199].Text != "Public: 200" )
		{
			failures.Add( "A restart should restore the newest 200 messages in order" );
			return failures;
		}
		var restored = next.Lines[199];
		if ( restored.Id != chat.Lines[199].Id || restored.ActorName != "Renée" || restored.ActorSteamId != "76561198000000001"
			|| restored.AtTicks != Message( 200 ).AtTicks || restored.Arrival != 0 || restored.Kind != "chat" )
			failures.Add( "History must retain identity and UTC time without increasing the live count" );
		next.Add( Message( 201 ) );
		if ( next.Lines[199].Id == restored.Id ) failures.Add( "A new message reused an existing log ID" );
		disk.CutWrites = true;
		if ( next.Flush( store ) is null || !next.Dirty ) failures.Add( "Interrupted saves must stay pending" );
		disk.CutWrites = false;
		var restart = new SuperuserChatLog();
		restart.Open( store, Now + 310 );
		if ( restart.Lines.Count != 200 || restart.Lines[199].Text != "Public: 200" ) failures.Add( "Interrupted save lost the last complete history" );
		if ( next.Flush( store ) is not null ) failures.Add( "Retry failed" );
		var saved = new SuperuserChatLog();
		saved.Open( store, Now + 320 );
		if ( saved.Lines.Count != 200 || saved.Lines[0].Text != "Public: 2" || saved.Lines[199].Text != "Public: 201" ) failures.Add( "Retry skipped or duplicated messages" );
		var history = saved.Lines;
		var cutoff = Message( 200 ).AtTicks;
		if ( !saved.Prune( cutoff ) || history.Count != 2 || history[0].Id != restored.Id || history[1].Text != "Public: 201" )
			failures.Add( "Retention must update the live list and keep the exact cutoff and newer messages" );
		disk.CutWrites = true;
		if ( saved.Flush( store ) is null || !saved.Dirty ) failures.Add( "Interrupted cleanup must stay pending" );
		disk.CutWrites = false;
		if ( saved.Flush( store ) is not null || saved.Prune( cutoff ) || saved.Dirty ) failures.Add( "Retry should persist cleanup without recurring writes" );
		var clean = new SuperuserChatLog();
		clean.Open( store, Now + 330 );
		if ( clean.Lines.Count != 2 || clean.Lines[0].Id != restored.Id ) failures.Add( "Pruned history changed after restart" );
		disk.Damage( "superuser/chat/recent.a.json", "bad" );
		var recovered = new SuperuserChatLog();
		recovered.Open( store, Now + 340 );
		if ( recovered.Lines.Count != 2 || recovered.Lines[0].Id != restored.Id ) failures.Add( "Recovery must not restore expired chat" );
		if ( !recovered.Prune( Message( 202 ).AtTicks ) || recovered.Flush( store ) is not null ) failures.Add( "Expired chat must clear even on an idle server" );
		var empty = new SuperuserChatLog();
		empty.Open( store, Now + 350 );
		if ( empty.Lines.Count != 0 ) failures.Add( "Expired messages returned after restart" );
		empty.Add( Message( 202 ) );
		if ( empty.Lines[0].Id == next.Lines[199].Id ) failures.Add( "Clearing the history reused the last message ID" );
		return failures;
	}
}
