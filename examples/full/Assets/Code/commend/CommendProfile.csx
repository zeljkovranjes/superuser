/// <summary>The profile tab: how often this player was commended, and a button for staff who may clear it.</summary>
public sealed class CommendProfile : SuperuserPanel
{
	Sandbox.UI.Label _count;

	public override void Build()
	{
		_count = Stat( this, "Commendations", "…" );
		Ask( "count", SteamId, Show );
		// Opens Superuser's form for the command: staff see what will run, and run it themselves
		if ( Has( "commend.clear" ) ) Button( this, "Clear commendations", "secondary", Clear );
	}

	void Clear() => OpenCommand( "commendclear", new List<string> { SteamId } );

	void Show( bool ok, string answer ) => _count.Text = ok ? answer : "?";
}
