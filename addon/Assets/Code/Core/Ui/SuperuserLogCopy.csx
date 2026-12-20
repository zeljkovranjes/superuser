/// <summary>Public evidence, not staff notes. Keep each Discord message under the standard 2,000 character limit.</summary>
public static class SuperuserLogCopy
{
	const string Start = "```text\n";
	const string End = "\n```";
	const int Limit = 2000;

	public static string Format( List<SuperuserMenuLogEntry> entries ) => string.Join( "\n", Messages( entries ) );

	public static List<string> Messages( List<SuperuserMenuLogEntry> entries )
	{
		var messages = new List<string>();
		var block = new StringBuilder();
		for ( int i = 0; i < entries.Count; i++ )
		{
			var line = Line( entries[i] );
			if ( block.Length > 0 && block.Length + 2 + line.Length + End.Length > Limit )
			{
				messages.Add( block.ToString() + End );
				block.Clear();
			}
			// Unusually long module replies may exceed an entire message. Never cut a UTF-16 pair.
			var length = Limit - Start.Length - End.Length;
			var offset = 0;
			while ( line.Length - offset > length )
			{
				var count = length;
				if ( line[offset + count - 1] >= '\uD800' && line[offset + count - 1] <= '\uDBFF' ) count--;
				messages.Add( Start + line.Substring( offset, count ) + End );
				offset += count;
			}
			block.Append( block.Length == 0 ? Start : "\n\n" );
			block.Append( offset == 0 ? line : line.Substring( offset ) );
		}
		if ( block.Length > 0 ) messages.Add( block.ToString() + End );
		return messages;
	}

	static string Line( SuperuserMenuLogEntry row )
	{
		var at = new DateTime( row.AtTicks, DateTimeKind.Utc );
		var time = $"{at.Year:0000}-{at.Month:00}-{at.Day:00} {at.Hour:00}:{at.Minute:00}:{at.Second:00} UTC";
		var actor = Person( row.ActorName, row.ActorSteamId, "Server" );
		var target = Person( row.TargetName, row.TargetSteamId, "-" );
		var command = row.Command == "" ? row.Kind : row.Command;
		var outcome = row.Outcome == "" ? (row.Kind == "audit" ? "unknown" : "recorded") : row.Outcome;
		var details = row.Text;
		if ( row.Message != "" && row.Message != details ) details += (details == "" ? "" : " / ") + row.Message;
		return time + " | " + Safe( command ) + " | " + Safe( outcome ) + "\nActor: " + actor + "  →  Target: " + target
			+ "\nDetails: " + (details == "" ? "-" : Safe( details ));
	}

	static string Person( string name, string id, string fallback )
	{
		if ( name == "" ) return id == "" ? fallback : Safe( id );
		return Safe( name ) + (id == "" || name == id ? "" : " (" + Safe( id ) + ")");
	}

	// Player-controlled names, chat and reasons cannot close the code fence or forge another record.
	static string Safe( string text ) => text.Replace( "`", "'" ).Replace( "\r", " " ).Replace( "\n", " " ).Replace( "\t", " " );
}
