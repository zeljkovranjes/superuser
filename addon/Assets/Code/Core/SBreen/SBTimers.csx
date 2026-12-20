public sealed class SBTimers
{
	readonly List<SBTimerSlot> _slots = new List<SBTimerSlot>();
	readonly SBWindowLimit _starts = new SBWindowLimit( 64, 1 );
	readonly SBWindowLimit _fires = new SBWindowLimit( 64, 1 );

	public void Revoke( HashSet<string> closed )
	{
		for ( var i = _slots.Count - 1; i >= 0; i-- )
			if ( closed.Contains( _slots[i].Gate ) ) _slots.RemoveAt( i );
	}

	public string Take( double now )
	{
		for ( var i = 0; i < _slots.Count; i++ )
		{
			var slot = _slots[i];
			if ( slot.Paused || slot.Due > now ) continue;
			if ( !_fires.Allow( now ) ) break;
			_slots.RemoveAt( i );
			if ( slot.Count != 1 )
			{
				if ( slot.Count > 0 ) slot.Count--;
				slot.Due = now + slot.Interval;
				_slots.Add( slot );
			}
			return slot.Key;
		}
		return null;
	}

	public SBValue Call( string name, List<SBValue> args, double now, string gate )
	{
		var count = _slots.Count;
		if ( name == "timers.clear" ) _slots.Clear();
		if ( name == "timers.clear" || name == "timers.count" ) return SBDataValue.Int( count );
		var original = name == "timers.every" || name == "timers.after";
		var start = original || name == "timers.repeat" || name == "timers.debounce" || name == "timers.throttle";
		var key = args[start ? 1 : 0].Text;
		if ( key.Length > 64 ) throw new Exception( "Timer key exceeds 64 characters." );
		count = 0;
		var next = -1.0;
		for ( var i = _slots.Count - 1; i >= 0; i-- )
		{
			var slot = _slots[i];
			if ( key != slot.Key ) continue;
			var delay = slot.Paused ? slot.Due : Math.Max( 0.0, slot.Due - now );
			if ( name == "timers.cancel" ) _slots.RemoveAt( i );
			if ( name == "timers.paused" && !slot.Paused ) continue;
			if ( name == "timers.pause" || name == "timers.resume" )
			{
				if ( slot.Paused == (name == "timers.pause") ) continue;
				slot.Paused = !slot.Paused;
				slot.Due = slot.Paused ? delay : now + delay;
			}
			if ( next < 0 || delay < next ) next = delay;
			count++;
		}
		if ( name == "timers.remaining" ) return SBDataValue.Number( next );
		if ( !start ) return SBDataValue.Int( count );
		var seconds = SuperuserArgumentParser.ReadNumber( args[0].Text );
		var repeat = name == "timers.repeat" ? SuperuserArgumentParser.ReadInteger( args[2].Text ) : 1L;
		if ( !double.IsFinite( seconds ) || seconds < 0.25 || seconds > 86400 || repeat < 1 || repeat > 3600 ) throw new Exception( "Timer duration or count out of range." );
		if ( name == "timers.throttle" && count > 0 ) return SBDataValue.Bool( false );
		if ( _slots.Count - (name == "timers.debounce" ? count : 0) >= 16 || !_starts.Allow( now ) )
		{
			if ( original ) throw new Exception( "Timer limits exceeded." );
			return SBDataValue.Bool( false );
		}
		if ( name == "timers.debounce" )
			for ( var i = _slots.Count - 1; i >= 0; i-- ) if ( _slots[i].Key == key ) _slots.RemoveAt( i );
		_slots.Add( new SBTimerSlot { Key = key, Gate = gate, Due = now + seconds, Interval = seconds, Count = name == "timers.every" ? -1 : (int)repeat } );
		return original ? null : SBDataValue.Bool( true );
	}
}
