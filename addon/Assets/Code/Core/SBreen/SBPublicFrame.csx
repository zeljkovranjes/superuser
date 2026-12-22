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

	public bool Due( double now )
	{
		if ( now < _next ) return false;
		_next = now + 0.1;
		return true;
	}

	public bool Dispatch( List<SBPublicChannel> groups, long deadline )
	{
		// One packet per audience per frame. Small groups use spare time instead of waiting
		// behind every page of an unrelated group's catch-up snapshot.
		for ( int pass = 0; pass < groups.Count && _complete < groups.Count && DateTime.UtcNow.Ticks < deadline; pass++ )
		{
			var channel = groups[_cursor++];
			if ( _cursor == groups.Count ) _cursor = 0;
			if ( channel.Finished == Round || !channel.Step( this, deadline ) ) continue;
			channel.Finished = Round;
			_complete++;
		}
		return _complete == groups.Count;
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
	}
}
