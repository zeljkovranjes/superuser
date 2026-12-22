/// <summary>Per connection. A removed subject is never rebound to a different player's cell references.</summary>
public sealed class SBPublicCells
{
	public string Ticket;
	public int Offset;
	public bool Suppressed;
	public bool Hidden;
	public SBPublicCell[] Numbers = new SBPublicCell[SBPublicRow.Fast];
	readonly Dictionary<string, SBPublicCell> _named = new Dictionary<string, SBPublicCell>();
	const int MaxMissing = 96;
	static readonly int MaxKeys = MaxMissing + 32 + 2 * SBPublicStore.Limit * SuperuserModulePlan.MaximumModules;
	HashSet<string> _bound;
	HashSet<string> _stale;
	int _numbers;

	// A replacement baseline may span several packets. Retain identical cells but remove any
	// previously present value omitted from the new snapshot when its row ends.
	public void Restart()
	{
		_stale ??= new HashSet<string>();
		_stale.Clear();
		foreach ( var key in _named.Keys )
		{
			if ( key == "id" || key == "name" || key == "prefix" || key == "prefixTitle" || key == "ink" || key == "buddy" ) continue;
			if ( _named[key].Available ) _stale.Add( key );
		}
		_numbers = 0;
		for ( int i = 0; i < Numbers.Length; i++ ) if ( Numbers[i]?.Available == true ) _numbers |= 1 << i;
	}

	public void KeepNumber( int index ) => _numbers &= ~(1 << index);
	public void Keep( string key )
	{
		_stale.Remove( key );
		var index = SBPublicRow.Index( key );
		if ( index >= 0 ) KeepNumber( index );
	}

	public bool Complete()
	{
		if ( _numbers == 0 && _stale.Count == 0 ) return false;
		for ( int i = 0; i < Numbers.Length; i++ ) if ( (_numbers & (1 << i)) != 0 ) Numbers[i]?.Clear();
		foreach ( var key in _stale ) Remove( key );
		return true;
	}

	// Only the compiled plan asks to bind an unavailable input. Arbitrary local.value reads never grow a row.
	// A cell that already has a value is kept as well, or clearing it would leave the label on an orphan.
	public SBPublicCell Bind( string key )
	{
		var value = Find( key, false );
		if ( SBPublicRow.Index( key ) >= 0 ) return value ?? Find( key, true );
		_bound ??= new HashSet<string>();
		if ( value is null && _bound.Count >= MaxMissing ) return null;
		_bound.Add( key );
		return value ?? Find( key, true );
	}

	public SBPublicCell Find( string key, bool create )
	{
		var index = SBPublicRow.Index( key );
		if ( index >= 0 )
		{
			if ( Numbers[index] is null && create ) Numbers[index] = new SBPublicCell();
			return Numbers[index];
		}
		if ( _named.ContainsKey( key ) ) return _named[key];
		if ( !create || _named.Count >= MaxKeys ) return null;
		var cell = new SBPublicCell();
		_named[key] = cell;
		return cell;
	}

	public void Remove( string key )
	{
		var cell = Find( key, false );
		if ( cell is not null ) cell.Clear();
		// Rebinding an absent key must reuse its stable slot, not consume another missing-input slot.
		if ( _bound is null || !_bound.Contains( key ) ) _named.Remove( key );
	}

	// The local vanish list and reliable deltas are different streams. Keep a private copy through
	// reordering but never let an old render binding keep, or later regain, a hidden value.
	public SBPublicCells Hide()
	{
		var next = new SBPublicCells { Ticket = Ticket, Offset = Offset, Hidden = true };
		next._stale = _stale;
		next._numbers = _numbers;
		foreach ( var key in _named.Keys )
			if ( _named[key].Available ) next.Find( key, true ).Set( _named[key].Text );
		for ( int i = 0; i < Numbers.Length; i++ )
		{
			var value = Numbers[i];
			if ( value is null || !value.Available ) continue;
			var copy = new SBPublicCell();
			copy.Set( value.Text );
			next.Numbers[i] = copy;
		}
		Clear();
		return next;
	}

	public void Clear()
	{
		foreach ( var value in _named.Values ) value.Clear();
		foreach ( var value in Numbers ) if ( value is not null ) value.Clear();
		_named.Clear();
	}
}
