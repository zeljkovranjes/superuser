public static class SBLayoutEditorColumnsTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var wire = new List<string> { "name", "kills:Frags" };
		var draft = new SBLayoutEditorColumns( wire, new string[] { "kills", "ping", "name", "custom" } );
		draft.Toggle( "kills" );
		draft.Toggle( "name" );
		if ( string.Join( ",", wire ) != "name" ) failures.Add( "Hiding the last column left a roster with no visible cells." );
		draft.Move( "kills", -1 );
		draft.Toggle( "ping" );
		draft.Toggle( "kills" );
		if ( string.Join( ",", wire ) != "kills:Frags,name,ping" ) failures.Add( "Restoring a hidden column lost its heading or moved it to the end." );
		if ( draft.Rename( "name", "User,actions" ) || draft.Rename( "ping", "Ping:ms" ) || draft.Rename( "ping", "P\u202eing" ) || wire[1] != "name" || wire[2] != "ping" )
			failures.Add( "A heading could inject another field into an exported layout." );
		draft.Rename( "kills", "" );
		draft.Rename( "ping", "  Latency  " );
		draft.Move( "ping", -1 );
		if ( string.Join( ",", wire ) != "kills,ping:Latency,name" ) failures.Add( "Moving an edited column changed another column's caption." );
		draft.Rename( "custom", "Sessions" );
		draft.Toggle( "custom" );
		if ( wire[3] != "custom:Sessions" ) failures.Add( "Enabling custom data discarded its draft label." );
		return failures;
	}
}
