/// <summary>Reliable deltas for one lease. Tickets are sent only once, before their first field. A slot may
/// be reused only after a withdrawal in the same reliable stream. The wire never carries a Steam ID.</summary>
public sealed class SBPublicView
{
	public const int Size = 5600;
	public int Limit = Size;
	public System.Func<string, bool> Allowed;
	public SBPublicAccess Access;
	public void Visible( HashSet<string> tickets ) => _visible = tickets;
	public bool Knows( string ticket, string key ) => _sent.ContainsKey( ticket ) && (key == "" || SBPublicRow.Index( key ) >= 0 || _sent[ticket].Values.ContainsKey( key ));
	public bool Room => _packet.Length + 16 <= Limit;
	public static string Withdraw( string ticket, string key ) => "!" + ticket + key;

	public void Numbers( SBPublicRow row, int changed )
	{
		var offset = 256 + row.Slot * 8;
		for ( int i = 0; changed != 0; i++ )
		{
			if ( (changed & 1) != 0 ) _packet.Append( (char)(offset + i) ).Append( (char)(32 + row.Numbers[i]) );
			changed >>= 1;
		}
	}
	readonly Dictionary<string, SBPublicSent> _sent = new Dictionary<string, SBPublicSent>();
	readonly StringBuilder _packet = new StringBuilder();
	readonly List<string> _removed = new List<string>();
	readonly List<int> _free = new List<int>();
	int _next;
	bool _header;
	HashSet<string> _visible;
	string _resumeTicket, _resumeKey, _deltaTicket;
	int _delta;

	public void Prune( HashSet<string> visible )
	{
		_visible = visible;
		foreach ( var ticket in _sent.Keys )
		{
			if ( visible.Contains( ticket ) ) continue;
			var slot = _sent[ticket].Slot;
			_packet.Append( '-' ).Append( (char)(256 + slot) );
			_free.Add( slot );
			_removed.Add( ticket );
			if ( ticket == _resumeTicket ) _resumeTicket = null;
		}
		foreach ( var key in _removed ) _sent.Remove( key );
		_removed.Clear();
	}

	public void Forget( string ticket, int slot, string key )
	{
		// The time limit can stop an update with rows already written here that nobody has been sent yet.
		if ( _packet.Length > 0 && slot >= 0 )
		{
			var packet = Strip( _packet.ToString(), slot, key );
			_packet.Clear();
			_packet.Append( packet );
		}
		// The next look at this row compares everything again, so a half-sent delta must not resume.
		if ( ticket == _deltaTicket ) { _delta = 0; _deltaTicket = null; }
		if ( ticket == _resumeTicket ) _resumeTicket = null;
		if ( key == "" ) { _sent.Remove( ticket ); return; }
		if ( !_sent.ContainsKey( ticket ) ) return;
		var sent = _sent[ticket];
		sent.Values.Remove( key );
		sent.Gates.Remove( key );
		sent.Source = null;
		var index = SBPublicRow.Index( key );
		if ( index >= 0 ) sent.Numbers[index] = 0;
	}

	/// <summary>Cuts one withdrawn field, or a whole subject when the key is empty, out of an encoded packet.</summary>
	public static string Strip( string packet, int slot, string key )
	{
		var result = new StringBuilder();
		var address = 256 + slot * SBPublicRow.Fast;
		var number = SBPublicRow.Index( key );
		var owner = -1;
		var i = 0;
		while ( i < packet.Length )
		{
			var from = i;
			var tag = packet[i++];
			var cut = false;
			if ( tag >= 256 )
			{
				i++;
				cut = key == "" ? tag >= address && tag < address + SBPublicRow.Fast : number >= 0 && tag == address + number;
			}
			else if ( tag == '=' || tag == '-' ) cut = packet[i++] == 256 + slot && key == "";
			else if ( tag == '>' || tag == '+' )
			{
				owner = packet[i++] - 256;
				if ( tag == '+' ) i += 36;
				cut = key == "" && owner == slot;
			}
			else
			{
				var size = tag == ':' ? packet[i++] - 32 : 0;
				var length = packet[i++] - 33;
				if ( owner == slot ) cut = key == "" || (tag == ':' ? packet.Substring( i, size ) : SBPublicRow.Common[tag - 65]) == key;
				i += size + Math.Max( 0, length );
			}
			if ( !cut ) result.Append( packet.Substring( from, i - from ) );
		}
		return result.ToString();
	}

	// Redact only what this recipient lost. The surviving cohort's baseline is unchanged.
	public void Redact( Action<string> send, SBPublicAccess next )
	{
		foreach ( var ticket in _sent.Keys )
		{
			if ( next.Hidden.Contains( ticket ) ) { send( Withdraw( ticket, "" ) ); continue; }
			var sent = _sent[ticket];
			foreach ( var key in sent.Gates.Keys )
				if ( !next.Allows( sent.Gates[key] ) ) send( Withdraw( ticket, key ) );
		}
	}

	public bool Revoke()
	{
		foreach ( var sent in _sent.Values )
		{
			_header = false;
			sent.Source = null;
			foreach ( var key in sent.Gates.Keys )
			{
				if ( Allowed is not null && Allowed( sent.Gates[key] ) ) continue;
				if ( !Append( sent, key, null ) ) return false;
				_removed.Add( key );
			}
			foreach ( var key in _removed ) { sent.Values.Remove( key ); sent.Gates.Remove( key ); }
			_removed.Clear();
		}
		return true;
	}

	bool Append( SBPublicSent sent, string key, string value )
	{
		var length = value is null ? -1 : value.Length;
		if ( _packet.Length + 5 + key.Length + Math.Max( 0, length ) > Limit ) return false;
		if ( !_header ) _packet.Append( '>' ).Append( (char)(256 + sent.Slot) );
		_header = true;
		var token = 0;
		for ( int i = 0; i < SBPublicRow.Common.Length; i++ )
			if ( SBPublicRow.Common[i] == key ) { token = i + 1; break; }
		if ( token == 0 ) _packet.Append( ':' ).Append( (char)(32 + key.Length) ).Append( (char)(33 + length) ).Append( key );
		else _packet.Append( (char)(64 + token) ).Append( (char)(33 + length) );
		if ( length > 0 ) _packet.Append( value );
		return true;
	}

	public bool Project( string ticket, SBPublicRow row, bool coldOnly = false )
	{
		if ( _visible is null || !_visible.Contains( ticket ) ) return true;
		_header = false;
		SBPublicSent sent;
		if ( !_sent.ContainsKey( ticket ) )
		{
			if ( _packet.Length + 38 > Limit || _sent.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) return false;
			var slot = row.Slot >= 0 ? row.Slot : _free.Count > 0 ? _free[_free.Count - 1] : _next++;
			if ( _free.Count > 0 ) _free.RemoveAt( _free.Count - 1 );
			sent = new SBPublicSent { Slot = slot };
			_sent[ticket] = sent;
			_packet.Append( '+' ).Append( (char)(256 + slot) ).Append( ticket );
			_header = true;
		}
		else sent = _sent[ticket];
		// On a stable schema the shared sampler already compared every value. No need to
		// rescan all keys (or re-evaluate their grants) in each audience.
		if ( coldOnly && row.Stable && sent.Source == row && sent.Revision + 1 == row.Revision )
		{
			_deltaTicket = ticket;
			while ( _delta < row.Delta.Count )
			{
				var key = row.Delta[_delta];
				if ( sent.Values.ContainsKey( key ) )
				{
					var value = row.Values[key];
					if ( !Append( sent, key, value ) ) return false;
					sent.Values[key] = value;
				}
				_delta++;
			}
			_delta = 0;
			_deltaTicket = null;
			sent.Revision = row.Revision;
			return true;
		}
		var cold = sent.Source != row || sent.Revision != row.Revision;
		var old = sent.Values;
		if ( cold && old.Count > 0 )
		{
			var complete = true;
			foreach ( var key in old.Keys )
			{
				if ( row.Values.ContainsKey( key ) && (!row.Gates.ContainsKey( key ) || Allowed is not null && Allowed( row.Gates[key] )) ) continue;
				if ( (row.Values.ContainsKey( key ) || !row.Has( key )) && !Append( sent, key, null ) ) { complete = false; break; }
				_removed.Add( key );
			}
			foreach ( var key in _removed ) { old.Remove( key ); sent.Gates.Remove( key ); }
			_removed.Clear();
			if ( !complete ) return false;
		}
		var previous = sent.Numbers;
		var numbers = row.Numbers;
		var offset = 256 + sent.Slot * SBPublicRow.Fast;
		if ( _packet.Length + SBPublicRow.Fast * 2 > Limit ) return false;
		var used = coldOnly ? 0 : Math.Max( row.Used, sent.Used );
		sent.Used = row.Used;
		for ( int i = 0; i < used; i++ )
		{
			var value = numbers[i];
			if ( previous[i] == value || Access is not null && !Access.Keys.Number( i ) ) continue;
			_packet.Append( (char)(offset + i) ).Append( (char)(32 + value) );
			previous[i] = value;
		}
		if ( !cold ) return true;
		// A busy first field must not starve later fields in a multi-packet row.
		var resume = ticket == _resumeTicket && row.Values.ContainsKey( _resumeKey ) ? _resumeKey : null;
		var partial = resume is not null;
		_resumeTicket = null;
		_resumeKey = null;
		foreach ( var key in row.Values.Keys )
		{
			if ( resume is not null && key != resume ) continue;
			resume = null;
			if ( Access is not null && !Access.Keys.Has( key ) ) continue;
			var gate = row.Gate( key );
			if ( gate != "" && (Allowed is null || !Allowed( gate )) ) continue;
			var value = row.Values[key];
			if ( !old.ContainsKey( key ) || old[key] != value )
			{
				if ( !Append( sent, key, value ) )
				{
					_resumeTicket = ticket;
					_resumeKey = key;
					return false;
				}
				old[key] = value;
			}
			if ( gate != "" ) sent.Gates[key] = gate;
			else if ( sent.Gates.Count > 0 ) sent.Gates.Remove( key );
		}
		// A newer sample may have changed the skipped prefix while this tail was in flight.
		sent.Source = partial ? null : row;
		sent.Revision = row.Revision;
		if ( Access is not null && !coldOnly ) _packet.Append( '=' ).Append( (char)(256 + sent.Slot) );
		return true;
	}

	public string Packet()
	{
		if ( _packet.Length == 0 ) return null;
		var packet = _packet.ToString();
		_packet.Clear();
		return packet;
	}
}
