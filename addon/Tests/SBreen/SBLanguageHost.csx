/// <summary>Observes only values crossing the interpreter boundary. All other operations remain denied.</summary>
public sealed class SBLanguageHost : SBHost
{
	public List<string> Lines = new List<string>();
	public string Health;
	public bool Cancelled;
	public SBValue Delivered;
	public int PermissionChecks;
	public string Denial;
	public SBAppearanceRule Appearance;
	public List<SBValue> OperationArgs;

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		if ( name == "settings.step" ) return new SBValue( "int", "3" );
		if ( name.StartsWith( "text." ) ) return SBDataText.Call( name, args );
		if ( name == "player.name" ) return new SBValue( "string", args[0].Text == "42" ? "Lee" : "Jo" );
		if ( name == "player.rank" ) return new SBValue( "string", args[0].Text == "42" ? "staff" : "player" );
		if ( name == "hasPerm" )
		{
			PermissionChecks++;
			return new SBValue( "bool", args[0].Text == "clinic.heal" ? "true" : "false" );
		}
		if ( name == "msg.sender" ) return new SBValue( "player", "42" );
		if ( name == "msg.segments" ) return SBChatText.Plain( "Good evening" );
		if ( name == "chat.badge" ) return SBChatText.Segment( "badge", args[0].Text, named );
		if ( name == "msg.setSegments" ) Delivered = SBChatText.Validate( args[0], "42" );
		else if ( name == "print" ) Lines.Add( args[0].Text );
		else if ( name == "event.cancel" ) Cancelled = true;
		else if ( name == "rule.deny" ) Denial = args[0].Text;
		else if ( name == "appearance.deny" ) Appearance.Deny( args[0].Text );
		else if ( name == "appearance.limit" ) Appearance.Limit( args );
		else if ( name == "ownership.grant" || name == "ownership.removeCategory" ) OperationArgs = args;
		else if ( name == "players.health" ) Health = args[0].Text + ":" + args[1].Text;
		else throw new Exception( "Unexpected operation: " + name );
		return new SBValue( "nil", "" );
	}
}
