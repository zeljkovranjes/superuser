/// <summary>Host-measured round trips for one live connection. Never use a peer-supplied timestamp.</summary>
public sealed class SBPeerPulseSession
{
	public object Peer;
	public List<SBPeerPulseProbe> Open = new List<SBPeerPulseProbe>();
	public double Next;
	public double Jitter { get; private set; }
	double _average = -1;
	double _window;
	int _replies;

	public double Allowance( double pingMs ) => Math.Clamp( Math.Max( pingMs * 0.004, _average + 4 * Jitter ), 0, 8 );

	public bool Receive( Guid ticket, double now )
	{
		if ( Open.Count == 0 || ticket == Guid.Empty ) return false;
		if ( now >= _window ) { _window = now + 1; _replies = 0; }
		if ( _replies >= 8 ) return false;
		_replies++;
		foreach ( var probe in Open )
		{
			if ( ticket != probe.Ticket || now < probe.Sent || now >= probe.Close ) continue;
			probe.Ticket = Guid.Empty;
			probe.RoundTrip = now - probe.Sent;
			if ( now >= probe.Due ) { probe.Status = "late"; return false; }
			probe.Status = "answered";
			// RFC 6298 smoothing, with the previous average for the deviation sample.
			if ( _average < 0 )
			{
				_average = probe.RoundTrip;
				Jitter = _average / 2;
			}
			else
			{
				Jitter += (Math.Abs( probe.RoundTrip - _average ) - Jitter) / 4;
				_average += (probe.RoundTrip - _average) / 8;
			}
			return true;
		}
		return false;
	}
}
