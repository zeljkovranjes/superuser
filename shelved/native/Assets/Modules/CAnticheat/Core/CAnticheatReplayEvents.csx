/// <summary>Capture the time a check noticed something, not when a delayed report was released.</summary>
public sealed class CAnticheatReplayEvents
{
	const int Flags = 32;
	const int Hits = 128;
	double[] _at = new double[Flags];
	string[] _checks = new string[Flags];
	int _flags;
	double[] _taken = new double[Hits];
	Guid[] _from = new Guid[Hits];
	int _hits;

	public void Flag( double time, string check )
	{
		var index = _flags % Flags;
		_at[index] = time;
		_checks[index] = check;
		_flags++;
	}

	public void Wound( double time, Guid from )
	{
		var index = _hits % Hits;
		_taken[index] = time;
		_from[index] = from;
		_hits++;
	}

	public bool HurtBy( Guid attacker, double since )
	{
		for ( var i = _hits - 1; i >= 0 && i >= _hits - Hits; i-- )
		{
			if ( _taken[i % Hits] < since ) break;
			if ( _from[i % Hits] == attacker ) return true;
		}
		return false;
	}

	public void Write( JsonObject clip, double zero, double now )
	{
		var incidents = new JsonArray();
		for ( int n = Math.Max( 0, _flags - Flags ); n < _flags; n++ )
		{
			var i = n % Flags;
			if ( _at[i] < zero || _at[i] > now ) continue;
			var marker = new JsonArray();
			var time = Math.Round( (_at[i] - zero) * 1000.0 ) / 1000.0;
			marker.Add( JsonValue.Create( time ) );
			marker.Add( JsonValue.Create( _checks[i] ) );
			// A held hint can arrive after a newer check. Preserve ties in detection order.
			var position = incidents.Count;
			while ( position > 0 && incidents[position - 1][0].GetValue<double>() > time ) position--;
			incidents.Insert( position, marker );
		}
		if ( incidents.Count > 0 ) clip["incidents"] = incidents;
		var wounds = new JsonArray();
		for ( int n = Math.Max( 0, _hits - Hits ); n < _hits; n++ )
		{
			var at = _taken[n % Hits];
			if ( at >= zero && at <= now ) wounds.Add( JsonValue.Create( Math.Round( (at - zero) * 1000.0 ) / 1000.0 ) );
		}
		if ( wounds.Count > 0 ) clip["wounds"] = wounds;
	}
}
