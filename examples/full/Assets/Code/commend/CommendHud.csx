/// <summary>A line in the corner of every player's screen with their own count. A HUD has no stylesheet of Superuser's, so it styles itself.</summary>
public sealed class CommendHud : SuperuserPanel
{
	const float EverySeconds = 10f;
	Sandbox.UI.Label _label;
	float _askedAt = -100f;

	public override void Build()
	{
		_label = AddChild( new Sandbox.UI.Label( "" ) );
		_label.Style.Position = PositionMode.Absolute;
		_label.Style.Right = Length.Pixels( 24f );
		_label.Style.Top = Length.Pixels( 24f );
		_label.Style.FontSize = Length.Pixels( 16f );
		_label.Style.FontColor = Color.White;
	}

	public override void OnTick()
	{
		if ( RealTime.Now - _askedAt < EverySeconds ) return;
		_askedAt = RealTime.Now;
		Ask( "mine", "", Show );
	}

	void Show( bool ok, string answer )
	{
		if ( ok ) _label.Text = answer == "0" ? "" : $"Commendations: {answer}";
	}
}
