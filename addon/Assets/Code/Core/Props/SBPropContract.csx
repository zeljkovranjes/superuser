/// <summary>Native authority is attached to an operation, never a script's name or permission.</summary>
public static class SBPropContract
{
	// Registry provenance only. These names confer no execution privileges.
	public static bool Official( string id ) => id == "propprotection" || id == "antipropgriefing";
	public const string Owner = "propprotection.owner";
	public const string Clean = "propprotection.clean";
	public const string Buddies = "propprotection.buddies";
	public const string Bypass = "propprotection.bypass";

	public static string Permission( string op )
	{
		switch ( op )
		{
			case "ownership.inspect": return Owner;
			case "ownership.remove": case "ownership.freeze": case "ownership.removeModel": case "ownership.removeCategory": return Clean;
			case "ownership.grant": case "ownership.revoke": case "ownership.list": return Buddies;
		}
		return "";
	}

	public static bool Operation( string name ) => Permission( name ) != "";
	public static bool Mutates( string op ) => Permission( op ) == Clean || op == "ownership.grant" || op == "ownership.revoke";

	// Compare against the dispatcher's positional values, not locals or text re-parsed by a script.
	public static bool Explicit( string name, List<SBValue> args, List<SBValue> supplied )
	{
		if ( !Operation( name ) ) return false;
		var types = SBCatalog.Find( name ).Types;
		if ( args.Count != types.Count ) return false;
		var grant = name == "ownership.grant";
		if ( supplied.Count != args.Count && !(grant && supplied.Count == 1 && args[1].Kind == "string" && args[1].Text == "all") ) return false;
		for ( var i = 0; i < supplied.Count; i++ )
		{
			var value = args[i];
			if ( value.Kind != types[i] && !(grant && i == 1 && value.Kind == "enum") ) return false;
			var original = supplied[i];
			// The VM converts an absent optional string to "" at a host call.
			if ( name == "ownership.removeCategory" && i == 2 && original.Kind == "nil" && value.Text == "" ) continue;
			if ( original.Kind != value.Kind || original.Text != value.Text ) return false;
		}
		return true;
	}

	// Resolve UI hints and inverse operations in the invoking program only. Never route an undo
	// through a short alias or another provider, or widen a grant that this program cannot express.
	public static SBHandler SharingCommand( SBProgram program, string op, int count, string access )
	{
		foreach ( var command in program.Commands )
		{
			if ( command.PropAction != op || command.Args.Count != count ) continue;
			if ( access != "" && command.Args[1].Type == "enum" && !("," + command.Args[1].Choices.ToLowerInvariant() + ",").Contains( "," + access + "," ) ) continue;
			return command;
		}
		return null;
	}

	public static string UndoShare( SBProgram program, string buddy, int previous, bool removed )
	{
		var access = previous == 0 ? "" : SuperuserPropProtectionBuddies.Describe( previous );
		var undo = previous == 0 ? SharingCommand( program, "ownership.revoke", 1, "" ) : SharingCommand( program, "ownership.grant", 2, access );
		if ( undo is null && removed && previous == SuperuserPropProtectionBuddies.All ) undo = SharingCommand( program, "ownership.grant", 1, "" );
		if ( undo is null ) return "";
		return undo.QualifiedName + " " + buddy + (undo.Args.Count == 2 ? " " + access : "");
	}
}
