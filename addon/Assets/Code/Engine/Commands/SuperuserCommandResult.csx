/// <summary>
/// Addon API: IsOk, Outcome and Message.
/// How a command ended: an audit outcome (success, nochange, invalid, failed, storage, ...), the reply in plain words,
/// and the command lines that undo it ('\n' between them; "" when it can't be undone).
/// </summary>
public sealed class SuperuserCommandResult
{
	/// <summary>Whether it was done.</summary>
	public bool IsOk => Outcome == "success";
	public string Outcome { get; private set; }
	public string Message { get; private set; }
	internal string Undo { get; private set; } = "";
	internal JsonObject Listing { get; set; }

	internal SuperuserCommandResult( string outcome, string message )
	{
		Outcome = outcome;
		Message = message ?? "";
	}

	internal static SuperuserCommandResult Success( string message ) => new SuperuserCommandResult( "success", message );
	internal static SuperuserCommandResult Refused( string outcome, string message ) => new SuperuserCommandResult( outcome, message );

	/// <summary>The disk refuses writes: the change is in force and queued, and the reply says so.</summary>
	internal void MarkUnsaved() => Message = (Message + " In force, but not saved yet.").Trim();

	/// <summary>A success that the given command lines undo.</summary>
	internal static SuperuserCommandResult Undoable( string message, string undo )
	{
		var result = new SuperuserCommandResult( "success", message );
		result.Undo = undo ?? "";
		return result;
	}
}
