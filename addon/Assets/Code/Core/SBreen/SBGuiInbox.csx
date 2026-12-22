/// <summary>Deliver visible pushes in order. While suspended or backlogged, overwrite the newest
/// pending value per key. Only the primary chat replacement owes a native fallback.</summary>
public sealed class SBGuiInbox
{
	List<SBGuiEvent> _items = new List<SBGuiEvent>();
	Dictionary<string, SBGuiEvent> _updates = new Dictionary<string, SBGuiEvent>();
	int _size, _stateCount;
	SBGuiEvent _unhandled;
	public int Count => _items.Count;

	public bool Add( bool unavailable, SBGuiRun origin, string name, SBValue first, SBValue second, SBValue third, SBValue fourth, bool replacesChat )
	{
		if ( name == "gui.state" )
		{
			var key = first.Text;
			var size = key.Length + second.Text.Length;
			if ( size > 32768 ) return false;
			if ( (unavailable || _stateCount >= 32) && _updates.ContainsKey( key ) )
			{
				var existing = _updates[key];
				_size += second.Text.Length - existing.Second.Text.Length;
				existing.Second = second;
				while ( _size > 32768 ) Evict( existing );
				return true;
			}
			while ( _stateCount >= 256 || _size + size > 32768 ) Evict( null );
			_size += size;
			_stateCount++;
		}
		else if ( unavailable || _items.Count - _stateCount >= 32 ) return false;
		var item = new SBGuiEvent { Origin = origin, Name = name, First = first, Second = second, Third = third, Fourth = fourth, ReplacesChat = replacesChat };
		if ( name == "gui.state" ) _updates[first.Text] = item;
		_items.Add( item );
		return true;
	}

	void Evict( SBGuiEvent keep )
	{
		for ( int i = 0; i < _items.Count; i++ )
		{
			if ( _items[i] == keep || _items[i].Name != "gui.state" ) continue;
			Remove( i );
			return;
		}
	}

	void Remove( int index )
	{
		var item = _items[index];
		if ( item.Name == "gui.state" )
		{
			if ( _updates[item.First.Text] == item ) _updates.Remove( item.First.Text );
			_stateCount--;
			_size -= item.First.Text.Length + item.Second.Text.Length;
		}
		_items.RemoveAt( index );
	}

	public SBGuiEvent Take()
	{
		var item = _items[0];
		Remove( 0 );
		if ( item.ReplacesChat ) _unhandled = item;
		return item;
	}

	public void Handled() => _unhandled = null;

	public void CancelInput()
	{
		if ( _items.Count == _stateCount ) return;
		for ( int i = _items.Count - 1; i >= 0; i-- ) if ( _items[i].Origin is not null ) Remove( i );
	}

	public void RestoreChat( Action<string> display )
	{
		if ( _unhandled is not null )
		{
			var item = _unhandled;
			_unhandled = null;
			display( item.ChatLine() );
		}
		if ( _items.Count == _stateCount ) return;
		for ( int i = 0; i < _items.Count; )
		{
			var item = _items[i];
			if ( !item.ReplacesChat ) { i++; continue; }
			Remove( i );
			display( item.ChatLine() );
		}
	}
}
