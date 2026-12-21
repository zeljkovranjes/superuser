/// <summary>Approximate round-trip loss from unreliable probes. Never use this advisory value as a verdict.</summary>
public sealed class SBPacketSamples
{
	public Guid Ticket;
	public double Next;
	double _deadline;
	int _window;
	int _received;
	int _count;

	public double Read( SBHub hub, Connection target )
	{
		var now = RealTime.NowDouble;
		if ( now - Next > 30 ) { _window = 0; _count = 0; _received = 0; Ticket = Guid.Empty; }
		if ( Ticket != Guid.Empty && now >= _deadline ) Record( false );
		if ( Ticket == Guid.Empty && now >= Next )
		{
			Next = now + 1;
			_deadline = now + Math.Clamp( 1.5 + target.Ping / 500.0, 1.5, 5.0 );
			Ticket = Guid.NewGuid();
			using ( Rpc.FilterInclude( target ) ) hub.PacketProbe( Ticket );
		}
		return _count == 0 ? -1 : 100.0 * (_count - _received) / _count;
	}

	public void Reply( Guid ticket )
	{
		if ( ticket != Guid.Empty && Ticket == ticket ) Record( RealTime.NowDouble < _deadline );
	}

	void Record( bool received )
	{
		Ticket = Guid.Empty;
		if ( _count < 20 ) _count++;
		else if ( (_window & 524288) != 0 ) _received--;
		_window = (_window << 1) & 1048575;
		if ( received ) { _window++; _received++; }
	}
}
