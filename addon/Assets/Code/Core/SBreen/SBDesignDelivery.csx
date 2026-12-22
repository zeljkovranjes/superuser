/// <summary>One real-time payload budget per hub, shared by all scripts and connections.</summary>
public sealed class SBDesignDelivery
{
	public const int ServerRate = 1048576;
	public const int ViewerRate = 131072;
	List<SBDesignLane> _waiting = new List<SBDesignLane>();
	Dictionary<Guid, SBDesignCredit> _viewers = new Dictionary<Guid, SBDesignCredit>();
	SBDesignCredit _server = new SBDesignCredit( ServerRate );
	List<Guid> _idle = new List<Guid>();
	double _now, _cleanup;
	int _next;
	public int Waiting => _waiting.Count;

	bool TrySend( SBDesignLane lane )
	{
		var message = lane.Pending[0];
		var length = message.Parts[message.Index].Length;
		if ( !_server.CanSend( length, _now ) ) return false;
		if ( !_viewers.ContainsKey( lane.Player ) ) _viewers[lane.Player] = new SBDesignCredit( ViewerRate );
		var credit = _viewers[lane.Player];
		if ( !credit.CanSend( length, _now ) ) return false;
		credit.Spend( length );
		_server.Spend( length );
		lane.Step();
		return true;
	}

	public void Schedule( SBDesignLane lane )
	{
		if ( lane.Scheduled || lane.Pending.Count == 0 ) return;
		// Do not charge a frame of latency to a one-piece design when there is room now.
		if ( lane.Pending[0].Parts.Count == 1 && TrySend( lane ) && lane.Pending.Count == 0 ) return;
		lane.Scheduled = true;
		_waiting.Add( lane );
	}

	public void Forget( SBDesignLane lane )
	{
		if ( lane.Scheduled )
		{
			var i = _waiting.IndexOf( lane );
			if ( i >= 0 ) { _waiting.RemoveAt( i ); if ( i < _next ) _next--; }
		}
		lane.Clear();
	}

	public void Tick( double now )
	{
		_now = now;
		if ( now >= _cleanup && _viewers.Count > 0 )
		{
			foreach ( var id in _viewers.Keys ) if ( _viewers[id].Idle( now ) ) _idle.Add( id );
			foreach ( var id in _idle ) _viewers.Remove( id );
			_idle.Clear();
			_cleanup = now + 5;
		}
		var skipped = 0;
		while ( skipped < _waiting.Count )
		{
			if ( _next >= _waiting.Count ) _next = 0;
			var lane = _waiting[_next];
			if ( lane.Pending.Count != 0 && !TrySend( lane ) )
			{
				// Keep the next recipient at the head while waiting for aggregate bandwidth.
				var message = lane.Pending[0];
				if ( !_server.CanSend( message.Parts[message.Index].Length, _now ) ) break;
				_next++;
				skipped++;
				continue;
			}
			skipped = 0;
			if ( lane.Pending.Count > 0 ) { _next++; continue; }
			lane.Scheduled = false;
			_waiting.RemoveAt( _next );
		}
	}
}
