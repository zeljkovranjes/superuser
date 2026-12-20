/// <summary>One private request. Consume the ticket on receipt, before deferring dispatch to the host update.</summary>
public sealed class SBPeerPulseProbe
{
	public SBPeerPulseSession Session;
	public object Listener;
	public Guid Ticket = Guid.NewGuid();
	public double Sent;
	public double Due;
	public double RoundTrip = -1;
	public string Status = "";

	// The holdback distinguishes a stalled but responsive peer from silence. It never extends validity.
	public double Close => Due + 2;

	public List<SBValue> Arguments( string id ) => new List<SBValue> {
		new SBValue( "player", id ), SBDataValue.Text( Status ), SBDataValue.Number( Sent ),
		SBDataValue.Number( RoundTrip ), SBDataValue.Number( Session.Jitter ), SBDataValue.Number( Due - Sent )
	};
}
