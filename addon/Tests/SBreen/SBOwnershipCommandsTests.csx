public static class SBOwnershipCommandsTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var player = new SBValue( "player", "76561199000000001" );
		var selected = new List<SBValue> { player };
		var substituted = new List<SBValue> { new SBValue( "player", "76561199000000002" ) };
		if ( SBPropContract.Explicit( "ownership.remove", substituted, selected ) || SBPropContract.Explicit( "ownership.freeze", substituted, selected ) )
			failures.Add( "A cleanup or freeze must not replace the dispatcher's resolved player." );
		var add = new List<SBValue> { player, new SBValue( "string", "all" ) };
		var restricted = new List<SBValue> { player, new SBValue( "enum", "physgun+use" ) };
		var typed = new List<SBValue> { player, new SBValue( "string", "tool" ) };
		if ( !SBPropContract.Explicit( "ownership.grant", add, selected ) || !SBPropContract.Explicit( "ownership.grant", restricted, restricted )
			|| !SBPropContract.Explicit( "ownership.grant", typed, typed ) ) failures.Add( "A direct grant must accept an explicit enum, string or add-only all." );
		if ( SBPropContract.Explicit( "ownership.grant", add, restricted ) || SBPropContract.Explicit( "ownership.grant", add, typed )
			|| SBPropContract.Explicit( "ownership.grant", typed, selected ) ) failures.Add( "A grant cannot replace an explicit mask or invent one." );

		var category = new SBValue( "enum", "props" );
		var confirm = new SBValue( "enum", "confirm" );
		var absent = new SBValue( "nil", "" );
		var cleanup = new List<SBValue> { category, confirm, new SBValue( "string", "" ) };
		if ( !SBPropContract.Explicit( "ownership.removeCategory", cleanup, new List<SBValue> { category, confirm, absent } ) )
			failures.Add( "An omitted NPC source is an empty VM string for category cleanup." );
		if ( SBPropContract.Explicit( "ownership.removeCategory", cleanup, new List<SBValue> { category, absent, absent } )
			|| SBPropContract.Explicit( "ownership.removeCategory", cleanup, new List<SBValue> { category, confirm, new SBValue( "string", "npc.type" ) } ) )
			failures.Add( "A cleanup must not invent confirmation or erase a supplied NPC filter." );

		var program = SBCompiler.Compile( "module \"workshop\" {}\n"
			+ "command \"sharewith\"(friend:player) { perm: \"workshop.share\"; ownership.grant(friend, \"all\"); }\n"
			+ "command \"allowactions\"(recipient:player, rights:enum(\"tool\",\"physgun+use\")) { perm: \"workshop.share\"; ownership.grant(recipient, rights); }\n"
			+ "command \"forget\"(other:player) { perm: \"workshop.share\"; ownership.revoke(other); }" );
		var id = player.Text;
		if ( SBPropContract.UndoShare( program, id, 0, false ) != "workshop.forget " + id
			|| SBPropContract.UndoShare( program, id, 5, false ) != "workshop.allowactions " + id + " physgun+use"
			|| SBPropContract.UndoShare( program, id, SuperuserPropProtectionBuddies.All, true ) != "workshop.sharewith " + id )
			failures.Add( "Undo must use this program's qualified inverse and restore the exact prior rights." );
		if ( SBPropContract.UndoShare( program, id, 8, true ) != "" ) failures.Add( "Undo cannot widen an unrepresentable prior grant to all." );
		return failures;
	}
}
