/// <summary>Bounded, host-thread-only transport. The connection and requesting VM are opaque instance identities.
/// No account, module name, reconnect or hotload can inherit another instance's request.</summary>
public sealed class SBPeerPulseBook
{
	Dictionary<Guid, SBPeerPulseSession> _sessions = new Dictionary<Guid, SBPeerPulseSession>();
	List<SBPeerPulseProbe> _pending = new List<SBPeerPulseProbe>();
	SuperuserRateLimiter _sends = new SuperuserRateLimiter( 16, 64 );
	double _last;
	public int Count => _pending.Count;

	public Guid Begin( object listener, Guid id, object peer, double now, double timeout, double pingMs )
	{
		if ( listener is null || peer is null || id == Guid.Empty || !double.IsFinite( timeout ) || timeout < 3 || timeout > 60 ) return Guid.Empty;
		Advance( now );
		if ( !_sessions.ContainsKey( id ) )
		{
			if ( _sessions.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) return Guid.Empty;
			_sessions[id] = new SBPeerPulseSession { Peer = peer };
		}
		var session = _sessions[id];
		if ( session.Peer != peer || now < session.Next || session.Open.Count >= 4 ) return Guid.Empty;
		foreach ( var open in session.Open ) if ( open.Listener == listener ) return Guid.Empty;
		if ( !_sends.Allow( "send", now, 1 ) ) return Guid.Empty;
		session.Next = now + 0.5;
		var probe = new SBPeerPulseProbe { Session = session, Listener = listener, Sent = now, Due = now + timeout + session.Allowance( pingMs ) };
		session.Open.Add( probe );
		_pending.Add( probe );
		return probe.Ticket;
	}

	public bool Receive( Guid id, object peer, Guid ticket, double now )
	{
		if ( !_sessions.ContainsKey( id ) ) return false;
		var session = _sessions[id];
		return session.Peer == peer && session.Receive( ticket, now );
	}

	// A host stall is not an observation of a remote timeout. Drop even queued results from before the interruption.
	public void Advance( double now )
	{
		if ( Count > 0 && (now < _last || now - _last > 1) )
		{
			foreach ( var probe in _pending ) probe.Session.Open.Clear();
			_pending.Clear();
		}
		_last = now;
	}

	void Remove( int index )
	{
		var probe = _pending[index];
		probe.Session.Open.Remove( probe );
		_pending.RemoveAt( index );
	}

	public SBPeerPulseProbe Take( double now )
	{
		Advance( now );
		for ( int i = 0; i < Count; i++ )
		{
			var probe = _pending[i];
			if ( probe.Status == "" && now < probe.Close ) continue;
			if ( probe.Status == "" ) probe.Status = "unanswered";
			Remove( i );
			return probe;
		}
		return null;
	}

	public void Forget( object listener )
	{
		for ( int i = Count - 1; i >= 0; i-- ) if ( _pending[i].Listener == listener ) Remove( i );
	}

	public void Disconnect( Guid id, object peer )
	{
		if ( !_sessions.ContainsKey( id ) || _sessions[id].Peer != peer ) return;
		_sessions.Remove( id );
		for ( int i = Count - 1; i >= 0; i-- ) if ( _pending[i].Session.Peer == peer ) Remove( i );
	}
}
