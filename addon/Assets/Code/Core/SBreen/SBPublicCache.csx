/// <summary>Reliable host-only stream. Never recycle a referenced cell when a slot changes owner.</summary>
public sealed class SBPublicCache
{
	readonly Dictionary<string, SBPublicCells> _rows = new Dictionary<string, SBPublicCells>();
	readonly SBPublicCells[] _slots = new SBPublicCells[SuperuserArgumentParser.MaximumOnlinePlayers];
	readonly SBPublicCell[] _hot = new SBPublicCell[SuperuserArgumentParser.MaximumOnlinePlayers * SBPublicRow.Fast];
	readonly Guid _version;
	SBPublicCells _refresh;
	public int Withdrawal, FullWithdrawal, Membership;
	// The viewer's own marks by subject slot. While staged, a label takes its new mark together with the first shared
	// change to that player, and the rest take theirs when the update ends.
	readonly HashSet<int> _marks = new HashSet<int>();
	bool _marked, _staged;
	public bool Missing;
	public readonly HashSet<string> Pending = new HashSet<string>();

	public SBPublicCache( Guid version ) { _version = version; }

	public bool Contains( string ticket ) => _rows.ContainsKey( ticket );
	public int Count => _rows.Count;
	public SBPublicCell Bind( string ticket, string key ) => _rows.ContainsKey( ticket ) && !_rows[ticket].Hidden ? _rows[ticket].Bind( key ) : null;
	public SBPublicCell Cell( string ticket, string key ) => _rows.ContainsKey( ticket ) && !_rows[ticket].Hidden ? _rows[ticket].Find( key, false ) : null;
	public string Value( string ticket, string key, bool visible ) => visible ? Cell( ticket, key )?.Text ?? "" : "";

	void Changed( string ticket )
	{
		Pending.Add( ticket );
		Withdrawal++;
	}

	public bool Hide( string ticket, bool hidden )
	{
		if ( !_rows.ContainsKey( ticket ) ) return false;
		var row = _rows[ticket];
		if ( row.Hidden == hidden ) return false;
		if ( hidden )
		{
			var next = row.Hide();
			if ( _refresh == row ) _refresh = next;
			_rows[ticket] = next;
			_slots[row.Offset / SBPublicRow.Fast] = next;
			for ( int i = 0; i < SBPublicRow.Fast; i++ ) _hot[row.Offset + i] = null;
		}
		else row.Hidden = false;
		Changed( ticket );
		return true;
	}

	public void Local( string ticket, string key, string text )
	{
		if ( !_rows.ContainsKey( ticket ) ) return;
		var cell = _rows[ticket].Find( key, true );
		if ( cell is null ) return;
		if ( cell.Available && cell.Text != text ) Changed( ticket );
		cell.Set( text );
	}

	public void Drop( string ticket )
	{
		if ( !_rows.ContainsKey( ticket ) ) return;
		var row = _rows[ticket];
		row.Suppressed = true;
		if ( _refresh == row ) _refresh = null;
		row.Clear();
		for ( int i = 0; i < SBPublicRow.Fast; i++ ) _hot[row.Offset + i] = null;
		_rows.Remove( ticket );
		Changed( ticket );
		Membership++;
	}

	public void Clear( bool lease = true )
	{
		foreach ( var row in _rows.Values )
		{
			if ( !lease ) Pending.Add( row.Ticket );
			row.Clear();
			for ( int i = 0; i < SBPublicRow.Fast; i++ ) _hot[row.Offset + i] = null;
		}
		_rows.Clear();
		_refresh = null;
		if ( lease ) { FullWithdrawal++; Pending.Clear(); }
		Missing = _marked = _staged = false;
		_marks.Clear();
		for ( int i = 0; i < _slots.Length; i++ ) _slots[i] = null;
		Withdrawal++;
		Membership++;
	}

	void Mark( SBPublicCells row )
	{
		if ( row is null || row.Suppressed ) return;
		if ( _marked ) row.Find( "buddy", true )?.Set( _marks.Contains( row.Offset / SBPublicRow.Fast ) ? "true" : "false" );
		else if ( row.Find( "buddy", false )?.Available == true ) { row.Remove( "buddy" ); Changed( row.Ticket ); }
	}

	bool Marks( string packet )
	{
		if ( packet.Length == 1 )
		{
			if ( _staged ) foreach ( var row in _rows.Values ) Mark( row );
			_staged = false;
			return true;
		}
		if ( packet[1] != '0' && packet[1] != '1' ) return false;
		_marks.Clear();
		for ( int i = 2; i < packet.Length; i++ )
		{
			var slot = packet[i] - 256;
			if ( slot < 0 || slot >= _slots.Length ) return false;
			_marks.Add( slot );
		}
		_marked = packet[1] == '1';
		_staged = true;
		return true;
	}

	// A numeric pair is (256 + subject * 8 + field, 32 + value). Lengths, not delimiters,
	// bound text so a script cannot inject another field, subject or tombstone.
	public bool Receive( Guid version, string packet )
	{
		if ( version == Guid.Empty || version != _version || packet is null || packet.Length > SBPublicView.Size ) return false;
		if ( packet.Length == 0 ) { Clear(); return true; }
		if ( packet == "~" ) { Clear( false ); return true; }
		if ( packet[0] == SBPublicMarks.Tag ) return Marks( packet );
		if ( packet[0] == '!' )
		{
			if ( packet.Length < 37 || packet.Length > 166 ) return false;
			var id = packet.Substring( 1, 36 );
			if ( packet.Length == 37 ) Drop( id );
			else if ( _rows.ContainsKey( id ) ) { _rows[id].Remove( packet.Substring( 37 ) ); Changed( id ); }
			return true;
		}
		SBPublicCells row = null;
		var skip = false;
		var i = 0;
		var hot = _hot;
		var staged = _staged;
		while ( i < packet.Length )
		{
			var tag = packet[i++];
			if ( tag >= 256 )
			{
				var address = tag - 256;
				if ( address >= hot.Length || i == packet.Length ) return false;
				var cell = hot[address];
				if ( cell is null )
				{
					var owner = _slots[address >> 3];
					if ( owner is null ) { Missing = true; return false; }
					if ( owner.Suppressed ) { Missing = true; i++; continue; }
					cell = owner.Numbers[address & 7] ??= new SBPublicCell();
					hot[address] = cell;
				}
				if ( staged ) Mark( _slots[address >> 3] );
				if ( _refresh is not null && _refresh.Offset == (address & ~7) ) _refresh.KeepNumber( address & 7 );
				var value = packet[i++] - 32;
				if ( value < 0 || value > 32768 ) return false;
				if ( value == 0 ) { cell.Clear(); Changed( _slots[address >> 3].Ticket ); }
				else cell.Whole( value - 1 );
				continue;
			}
			if ( tag == '=' )
			{
				if ( i == packet.Length ) return false;
				var slot = packet[i++] - 256;
				if ( _refresh is not null && _refresh.Offset == slot * 8 )
				{
					if ( _refresh.Complete() ) Changed( _refresh.Ticket );
					_refresh = null;
				}
				continue;
			}
			if ( tag == '>' || tag == '+' || tag == '-' )
			{
				if ( i == packet.Length ) return false;
				var index = packet[i++] - 256;
				if ( index < 0 || index >= _slots.Length ) return false;
				row = _slots[index];
				if ( tag == '+' || tag == '-' )
				{
					if ( tag == '+' && row is not null && !row.Suppressed && i + 36 <= packet.Length && packet.Substring( i, 36 ) == row.Ticket )
					{
						i += 36;
						_refresh = row;
						row.Restart();
						if ( staged ) Mark( row );
						skip = false;
						continue;
					}
					if ( row is not null ) Drop( row.Ticket );
					_slots[index] = null;
					row = null;
					if ( tag == '-' ) continue;
					if ( i + 36 > packet.Length ) return false;
					var ticket = packet.Substring( i, 36 );
					i += 36;
					if ( _rows.ContainsKey( ticket ) ) return false;
					row = new SBPublicCells { Ticket = ticket, Offset = index * SBPublicRow.Fast };
					_slots[index] = row;
					_rows[ticket] = row;
					Membership++;
					Mark( row );
				}
				if ( row is null ) { Missing = true; return false; }
				if ( staged ) Mark( row );
				skip = row.Suppressed;
				if ( skip ) Missing = true;
				continue;
			}
			if ( row is null || i >= packet.Length ) return false;
			var token = tag - 65;
			if ( tag == ':' ? i + 2 > packet.Length : token < 0 || token >= SBPublicRow.Common.Length ) return false;
			var size = tag == ':' ? packet[i++] - 32 : 0;
			var length = packet[i++] - 33;
			if ( size < 0 || size > 129 || length < -1 || length > SBPublicLabel.MaxStyled || i + size + Math.Max( 0, length ) > packet.Length ) return false;
			if ( skip ) { i += size + Math.Max( 0, length ); continue; }
			var key = tag == ':' ? packet.Substring( i, size ) : SBPublicRow.Common[token];
			if ( length > 256 && key != "styledName" && key != "styledLabel" ) return false;
			if ( _refresh == row ) row.Keep( key );
			i += size;
			if ( length < 0 ) { row.Remove( key ); Changed( row.Ticket ); }
			else
			{
				var target = row.Find( key, true );
				if ( target is null ) return false;
				target.Set( packet.Substring( i, length ) );
				i += length;
			}
		}
		return true;
	}
}
