/// <summary>A frozen round, shared by every consumer. No sampling may supersede a partially encoded round.</summary>
public sealed class SBPublicFrame
{
	public readonly List<SBPublicRow> Rows = new List<SBPublicRow>();
	public readonly List<SBPublicRow> Cold = new List<SBPublicRow>();
	public readonly HashSet<string> Tickets = new HashSet<string>();
	public readonly StringBuilder Numbers = new StringBuilder();
	public readonly List<string> Pulses = new List<string>();
	public int Hot;
	public int Round;
	int _cursor, _complete;
	double _next;

	// A viewer can receive public data even when their own subject is withheld.
	public bool Subject( string ticket, bool vanished ) => !vanished && Tickets.Add( ticket );

	// A slow server has fewer frames, not less time: 2.4% of each, never above a millisecond, and as many packets
	// a second as at 60 frames.
	public static long Budget( double elapsed ) => Math.Clamp( (long)(elapsed * 240000), 4000L, 8500L );
	public static int Burst( double elapsed ) => Math.Clamp( (int)(elapsed * 60 + 0.5), 1, 3 );

	public bool Due( double now )
	{
		if ( now < _next ) return false;
		_next = now + 0.1;
		return true;
	}

	public bool Dispatch( List<SBPublicChannel> groups, long deadline, int burst = 1 )
	{
		// A few packets per audience per frame. Small groups use spare time instead of waiting
		// behind every page of an unrelated group's catch-up snapshot.
		for ( int pass = 0; pass < groups.Count * burst && _complete < groups.Count && DateTime.UtcNow.Ticks < deadline; pass++ )
		{
			var channel = groups[_cursor++];
			if ( _cursor == groups.Count ) _cursor = 0;
			if ( channel.Finished == Round || !channel.Step( this, deadline ) ) continue;
			channel.Finished = Round;
			_complete++;
		}
		return _complete == groups.Count;
	}

	// Viewers can move between groups while a round is under way. Finished groups stay finished.
	public void Regroup( List<SBPublicChannel> groups )
	{
		_cursor = _complete = 0;
		foreach ( var group in groups ) if ( group.Finished == Round ) _complete++;
	}

	// Nothing withdrawn may still leave in this round. Returns the subject's slot, or -1 if the round doesn't hold it.
	public int Withdraw( string ticket, string key )
	{
		SBPublicRow row = null;
		foreach ( var item in Rows ) if ( item.Ticket == ticket ) { row = item; break; }
		if ( row is null ) return -1;
		row.Withhold( key );
		// Only whole subjects and the common readings travel in the shared number packets.
		if ( key != "" && SBPublicRow.Index( key ) < 0 ) return row.Slot;
		var numbers = SBPublicView.Strip( Numbers.ToString(), row.Slot, key );
		Numbers.Clear();
		Numbers.Append( numbers );
		for ( int i = 0; i < Pulses.Count; i++ ) Pulses[i] = SBPublicView.Strip( Pulses[i], row.Slot, key );
		return row.Slot;
	}

	public void Begin( int hot )
	{
		Rows.Clear();
		Cold.Clear();
		Numbers.Clear();
		Pulses.Clear();
		Hot = hot;
		_cursor = _complete = 0;
		Round++;
	}

	public void Add( SBPublicRow row )
	{
		if ( !Tickets.Contains( row.Ticket ) ) return;
		Rows.Add( row );
		row.Round = Round;
		row.Gone = false;
		row.New = row.SentRevision == -1;
		if ( row.Revision != row.SentRevision )
		{
			Cold.Add( row );
			row.SentRevision = row.Revision;
		}
		var previous = row.Previous;
		var current = row.Numbers;
		var used = Math.Max( row.Used, row.PriorUsed );
		row.PriorUsed = row.Used;
		var address = 256 + row.Slot * 8;
		var changed = 0;
		for ( int i = 0; i < used; i++ )
		{
			var value = current[i];
			if ( previous[i] == value ) continue;
			previous[i] = value;
			// A slot address cannot precede its ticket. First readings travel with the row header.
			if ( row.New || (Hot & (1 << i)) == 0 ) continue;
			changed |= 1 << i;
			Numbers.Append( (char)(address + i) ).Append( (char)(32 + value) );
		}
		row.Changed = changed;
	}

	public void Finish()
	{
		// A listen host also decodes these immediately. Bound that work per packet.
		for ( int i = 0; i < Numbers.Length; i += 384 ) Pulses.Add( Numbers.ToString( i, Math.Min( 384, Numbers.Length - i ) ) );
		Numbers.Clear();
	}
}
