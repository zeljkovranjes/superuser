/// <summary>What depends on who is looking. It goes to one viewer in its own packets, never in the shared stream, so
/// neither the content, the size nor the timing of a shared packet tells another viewer about it.</summary>
public static class SBPublicMarks
{
	public const char Tag = '*';
	public const string None = "0";

	// "1" and the slots of the marked subjects, or "0" where the game has no buddy list.
	public static string Encode( SuperuserPropProtectionBuddies buddies, string viewer, Dictionary<string, SBPublicRow> visible, HashSet<string> hidden )
	{
		if ( buddies is null ) return None;
		var text = new StringBuilder( "1" );
		foreach ( var other in buddies.Of( viewer ) )
			if ( visible.ContainsKey( other ) && !hidden.Contains( visible[other].Ticket ) ) text.Append( (char)(256 + visible[other].Slot) );
		return text.ToString();
	}
}
