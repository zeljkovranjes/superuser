/// <summary>One ordered delta stream per effective grant. Joining viewers catch up from the frozen sample,
/// not an older packet. Multi-part baselines never stall a privacy withdrawal.</summary>
public sealed class SBPublicChannel
{
	public readonly List<SBPublicRecipient> Members = new List<SBPublicRecipient>();
	public readonly SBPublicAccess Access;
	public int Waiting, Finished;
	SBPublicView _view, _building;
	int _row, _delivery, _round, _hot, _limit, _pulse;
	bool _baseline, _more, _active, _settling;
	string _packet;

	public SBPublicChannel( SBPublicAccess access ) { Access = access; }

	// Text parsing is substantially dearer than the numeric lane on a listen host.
	SBPublicView NewView() => new SBPublicView { Allowed = Access.Allows, Access = Access, Limit = 704 };

	// A sample taken before this group existed can lack the values it needs. It starts with the next one.
	public void Skip( int round ) => Finished = _round = round;

	public void Detach( SBPublicRecipient member )
	{
		var index = Members.IndexOf( member );
		if ( _active && index < _delivery ) _delivery--;
		if ( _active && index < _limit ) _limit--;
		Members.RemoveAt( index );
	}

	public void Redact( SBPublicRecipient member, SBPublicAccess next )
	{
		_view?.Redact( member.Send, next );
		if ( _building != _view ) _building?.Redact( member.Send, next );
	}

	// The update in progress continues. The withdrawn part is cut out of the packet some members still wait for,
	// and the frame has already dropped it from the sample.
	public void Withdraw( string ticket, int slot, string key )
	{
		var known = _view?.Knows( ticket, key ) == true || _building?.Knows( ticket, key ) == true;
		var packet = SBPublicView.Withdraw( ticket, key );
		foreach ( var member in Members ) if ( known || member.Waiting && member.Holds ) member.Send( packet );
		_view?.Forget( ticket, slot, key );
		if ( _building != _view ) _building?.Forget( ticket, slot, key );
		if ( _packet is not null && slot >= 0 ) _packet = SBPublicView.Strip( _packet, slot, key );
	}

	void Begin( SBPublicFrame frame, bool baseline )
	{
		_round = frame.Round;
		_active = true;
		_baseline = baseline;
		_settling = false;
		_row = _delivery = _hot = 0;
		_limit = Members.Count;
		_packet = null;
		_more = true;
		if ( baseline ) _building = NewView();
		else _building = _view;
		_building.Visible( frame.Tickets );
		_pulse = frame.Pulses.Count;
		if ( !baseline && Access.Hidden.Count == 0 && Access.Keys.Hot == frame.Hot )
		{
			_hot = frame.Rows.Count;
			_pulse = 0;
		}
	}

	bool Build( SBPublicFrame frame, long deadline )
	{
		if ( _pulse < frame.Pulses.Count )
		{
			_packet = frame.Pulses[_pulse++];
			_more = _pulse < frame.Pulses.Count || frame.Cold.Count != 0;
			return true;
		}
		if ( !_baseline )
		{
			while ( _hot < frame.Rows.Count )
			{
				if ( !_building.Room ) { _packet = _building.Packet(); _more = true; return true; }
				var row = frame.Rows[_hot++];
				if ( row.Changed != 0 && !Access.Hidden.Contains( row.Ticket ) ) _building.Numbers( row, row.Changed & Access.Keys.Hot );
				if ( (_hot & 7) == 0 && DateTime.UtcNow.Ticks >= deadline ) return false;
			}
		}
		var rows = _baseline ? frame.Rows : frame.Cold;
		while ( _row < rows.Count )
		{
			var row = rows[_row];
			if ( !row.Gone && !Access.Hidden.Contains( row.Ticket ) && !_building.Project( row.Ticket, row, !_baseline && !row.New ) ) break;
			_row++;
			if ( DateTime.UtcNow.Ticks >= deadline ) return false;
		}
		_more = _row < rows.Count;
		_packet = _building.Packet() ?? "";
		return true;
	}

	bool Settle( long deadline )
	{
		while ( _delivery < _limit )
		{
			var member = Members[_delivery++];
			if ( !member.Waiting && member.Settle() && DateTime.UtcNow.Ticks >= deadline ) return false;
		}
		return true;
	}

	public bool Step( SBPublicFrame frame, long deadline )
	{
		if ( Members.Count == 0 ) return true;
		if ( !_active )
		{
			if ( _round == frame.Round ) return true;
			Begin( frame, Waiting == Members.Count );
		}
		if ( !_settling )
		{
			if ( _packet is null && _more && !Build( frame, deadline ) ) return false;
			// Empty when a withdrawal took everything out, or nothing changed. The last part still ends a baseline.
			while ( _delivery < _limit && (_packet != "" || _baseline && !_more) )
			{
				var member = Members[_delivery++];
				if ( member.Waiting != _baseline ) continue;
				if ( _packet != "" )
				{
					member.Open();
					member.Deliver( _packet );
				}
				if ( _baseline && !_more ) { member.Waiting = false; Waiting--; }
				if ( _delivery < _limit && DateTime.UtcNow.Ticks >= deadline ) return false;
			}
			_packet = null;
			_delivery = 0;
			if ( _more ) return false;
			_settling = true;
		}
		if ( !Settle( deadline ) ) return false;
		if ( !_baseline && Waiting > 0 ) { Begin( frame, true ); return false; }
		if ( _baseline ) _view = _building;
		_active = false;
		return true;
	}
}
