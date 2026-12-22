/// <summary>The profile tab: how often this player was commended.</summary>
public sealed class CommendProfile : SuperuserPanel
{
	Sandbox.UI.Label _count;

	public override void Build()
	{
		_count = Stat( this, "Commendations", "…" );
		Ask( "count", SteamId, Show );
	}

	void Show( bool ok, string answer ) => _count.Text = ok ? answer : "?";
}
