/// <summary>The panel above the addon's settings. The settings under it are Superuser's own rows.</summary>
public sealed class CommendSettings : SuperuserPanel
{
	public override void Build()
	{
		var card = Card( this, "How it works" );
		Text( card, "Players type /commend and a name. A ban removes a player's commendations." );
		if ( Has( "commend.clear" ) ) Badge( card, "You can clear commendations", "ok" );
	}
}
