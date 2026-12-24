/// <summary>
/// The punishments of a <see cref="SUNetBook"/> that a list shows, in order of time. Working one out means looking at every
/// row, and there may be ten thousand, so the book keeps the few that are open and puts each change into them.
/// </summary>
public sealed class SUNetFilter
{
	/// <summary>ban, gag or warn; "" for all.</summary>
	public string Type { get; set; } = "";
	/// <summary>"global": counts everywhere, "local": on one server; "" for both.</summary>
	public string Scope { get; set; } = "";
	/// <summary>"permanent" or "temporary"; "" for both.</summary>
	public string Duration { get; set; } = "";
	/// <summary>In lower case; "" for everything.</summary>
	public string Search { get; set; } = "";
	/// <summary>Also what these servers made, whatever the search says.</summary>
	public HashSet<string> Origins { get; set; } = new HashSet<string>();
	/// <summary>Only bans and gags that count on this server, weren't lifted here and aren't in its own ledger; "" for the whole network.</summary>
	public string Here { get; set; } = "";
	public SuperuserModerationLedger Ledger { get; set; }
	public SUNetOutbox Outbox { get; set; }

	List<long> _order = new List<long>();
	List<SUNetPunishment> _rows = new List<SUNetPunishment>();
	string _id = "";
	long _at;

	public string Key => string.Join( "|", new string[] { Type, Scope, Duration, Here, Search } );
	public int Count => _rows.Count;

	/// <summary>When the first of them runs out, 0 for never. Then it has to be worked out again.</summary>
	public long Next { get; private set; }

	/// <summary>The newest is 0.</summary>
	public SUNetPunishment At( int index ) => _rows[_rows.Count - 1 - index];

	/// <summary>The oldest first (its own list: read it, never change it).</summary>
	public List<SUNetPunishment> Rows() => _rows;

	bool Matches( SUNetPunishment row )
	{
		var expires = row.Expires;
		if ( expires != 0 && (expires <= _at || Duration == "permanent") || expires == 0 && Duration == "temporary" ) return false;
		if ( Type != "" && row.Type != Type || Scope != "" && row.Everywhere != (Scope == "global") ) return false;
		if ( Search != "" && !row.Words.Contains( Search ) && (_id == "" || !row.Id.StartsWith( _id )) && !Origins.Contains( row.Origin ) ) return false;
		return Here == "" || row.Type != "warn" && row.Counts( Here ) && !Ledger.Contains( row.Id ) && !Outbox.Lifted( row.Id );
	}

	/// <summary>Takes what matches out of every row, which come in order.</summary>
	public void Fill( SUNetFilter all, long now )
	{
		_at = now;
		_id = Search.StartsWith( "#" ) ? Search.Substring( 1 ) : Search;
		foreach ( var row in all.Rows() )
			if ( Matches( row ) ) Insert( _rows.Count, row );
	}

	/// <summary>A new row, if it matches.</summary>
	public void Take( SUNetPunishment row )
	{
		if ( Matches( row ) ) Put( row );
	}

	/// <summary>A row in its place, whether it matches or not.</summary>
	public void Put( SUNetPunishment row ) => Insert( ~_order.BinarySearch( row.Order ), row );

	void Insert( int index, SUNetPunishment row )
	{
		_order.Insert( index, row.Order );
		_rows.Insert( index, row );
		if ( row.Expires != 0 && (Next == 0 || row.Expires < Next) ) Next = row.Expires;
	}

	public void Remove( SUNetPunishment row )
	{
		var index = _order.BinarySearch( row.Order );
		if ( index < 0 ) return;
		_order.RemoveAt( index );
		_rows.RemoveAt( index );
	}
}
