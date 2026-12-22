/// <summary>
/// How a command ended: an audit outcome (success, nochange, invalid, failed, storage, ...), the reply in plain words,
/// and the command lines that undo it ('\n' between them; "" when it can't be undone).
/// </summary>
public sealed class SuperuserCommandResult
{
	/// <summary>Whether it was done.</summary>
	public bool IsOk => Outcome == "success";
	public string Outcome { get; private set; }
	public string Message { get; private set; }
	public string Undo { get; private set; } = "";
	public JsonObject Listing { get; set; }

	public SuperuserCommandResult( string outcome, string message )
	{
		Outcome = outcome;
		Message = message ?? "";
	}

	public static SuperuserCommandResult Success( string message ) => new SuperuserCommandResult( "success", message );
	public static SuperuserCommandResult Refused( string outcome, string message ) => new SuperuserCommandResult( outcome, message );

	/// <summary>The disk refuses writes: the change is in force and queued, and the reply says so.</summary>
	public void MarkUnsaved() => Message = (Message + " In force, but not saved yet.").Trim();

	/// <summary>A success that the given command lines undo.</summary>
	public static SuperuserCommandResult Undoable( string message, string undo )
	{
		var result = new SuperuserCommandResult( "success", message );
		result.Undo = undo ?? "";
		return result;
	}
}
