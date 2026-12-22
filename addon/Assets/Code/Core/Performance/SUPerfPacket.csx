/// <summary>Encoded rows with lasting numbers. A table starts at 0; a rolling list drops its oldest numbers.</summary>
public sealed class SUPerfLog
{
	public int First;
	public List<string> Items = new List<string>();
	public int Next => First + Items.Count;
}

/// <summary>One finished page: whole values and rows, already encoded, shared by every viewer of the same view.</summary>
public sealed class SUPerfPage
{
	public string Tab = "";
	public Dictionary<string, string> Values = new Dictionary<string, string>();
	public Dictionary<string, SUPerfLog> Logs = new Dictionary<string, SUPerfLog>();
}

/// <summary>What one viewer still lacks of a page, in messages small enough to send one a frame.</summary>
public sealed class SUPerfPacket
{
	public const int MaximumText = 6000;
	public bool Done;
	SUPerfPage _page;
	StringBuilder _opening;
	List<string> _keys = new List<string>();
	List<int> _from = new List<int>();
	int _key;

	/// <summary>A null <paramref name="previous"/> sends everything. <paramref name="reset"/> also tells a paused viewer to let go of what it shows.</summary>
	public SUPerfPacket( SUPerfPage page, SUPerfPage previous, bool reset, string access )
	{
		_page = page;
		_opening = new StringBuilder( ",\"begin\":true,\"access\":" + access );
		if ( previous is not null ) _opening.Append( ",\"delta\":true" );
		if ( reset ) _opening.Append( ",\"reset\":true" );
		var set = new StringBuilder();
		foreach ( var key in page.Values.Keys )
		{
			if ( previous is not null && previous.Values.ContainsKey( key ) && previous.Values[key] == page.Values[key] ) continue;
			set.Append( set.Length == 0 ? "" : "," ).Append( "\"" + key + "\"," ).Append( page.Values[key] );
		}
		_opening.Append( ",\"set\":[" ).Append( set.ToString() ).Append( "]" );
		if ( previous is not null )
		{
			var drop = new JsonArray();
			foreach ( var key in previous.Logs.Keys ) if ( !page.Logs.ContainsKey( key ) ) drop.Add( JsonValue.Create( key ) );
			if ( drop.Count > 0 ) _opening.Append( ",\"drop\":" ).Append( drop.ToJsonString() );
		}
		foreach ( var key in page.Logs.Keys )
		{
			var log = page.Logs[key];
			var from = log.First;
			if ( previous is not null && previous.Logs.ContainsKey( key ) )
			{
				var old = previous.Logs[key];
				if ( old.First <= from ) from += Common( old.Items, from - old.First, log.Items );
				if ( old.First == log.First && old.Next == log.Next && from == log.Next ) continue;
			}
			_keys.Add( key );
			_from.Add( from );
		}
	}

	// Lists are compared whole and then halved: a script loop over every row would cost more than sending some of them.
	static int Common( List<string> old, int skip, List<string> items )
	{
		var low = 0;
		var high = Math.Max( 0, Math.Min( old.Count - skip, items.Count ) );
		var size = high;
		while ( low < high )
		{
			if ( old.Skip( skip + low ).Take( size - low ).SequenceEqual( items.Skip( low ).Take( size - low ) ) ) low = size;
			else high = size - 1;
			size = (low + high + 1) / 2;
		}
		return low;
	}

	public string Next()
	{
		var text = new StringBuilder( "{\"tab\":\"" + _page.Tab + "\"" );
		if ( _opening is not null ) text.Append( _opening.ToString() );
		_opening = null;
		text.Append( ",\"rows\":[" );
		var first = true;
		while ( _key < _keys.Count && text.Length < MaximumText )
		{
			var log = _page.Logs[_keys[_key]];
			var at = _from[_key];
			text.Append( first ? "" : "," ).Append( "[" + JsonValue.Create( _keys[_key] ).ToJsonString() + "," + log.First + "," + at );
			first = false;
			while ( at < log.Next && text.Length < MaximumText ) text.Append( "," ).Append( log.Items[at++ - log.First] );
			text.Append( "]" );
			_from[_key] = at;
			if ( at == log.Next ) _key++;
		}
		Done = _key == _keys.Count;
		return text.Append( Done ? "],\"end\":true}" : "]}" ).ToString();
	}
}

/// <summary>Puts a viewer's messages back together. The page on screen is never changed: a paused one stays as it was.</summary>
public sealed class SUPerfInbox
{
	JsonObject _draft;
	/// <summary>The host sent a change to a page this machine no longer has.</summary>
	public bool Lost;

	/// <summary>The finished page, or null while more is on the way.</summary>
	public JsonObject Accept( JsonObject message, JsonObject current )
	{
		if ( message["begin"] is not null ) Open( message, current );
		if ( _draft is null ) return null;
		foreach ( var part in message["rows"] as JsonArray )
		{
			var key = part[0].ToString();
			var first = part[1].GetValue<int>();
			var at = part[2].GetValue<int>();
			var old = _draft[key] as JsonArray;
			var start = old is null ? first : _draft["first:" + key].GetValue<int>();
			if ( old is null || start > first || start + old.Count < at ) old = new JsonArray();
			else
			{
				while ( old.Count > 0 && start < first ) { old.RemoveAt( 0 ); start++; }
				while ( old.Count > at - first ) old.RemoveAt( old.Count - 1 );
			}
			for ( int i = 3; i < (part as JsonArray).Count; i++ ) old.Add( part[i].DeepClone() );
			_draft[key] = old;
			_draft["first:" + key] = JsonValue.Create( first );
		}
		if ( message["end"] is null ) return null;
		var done = _draft;
		_draft = null;
		return done;
	}

	void Open( JsonObject message, JsonObject current )
	{
		_draft = null;
		Lost = message["delta"] is not null && (current is null || current["tab"].ToString() != message["tab"].ToString());
		if ( Lost ) return;
		_draft = message["delta"] is null ? new JsonObject() : current.DeepClone() as JsonObject;
		_draft["tab"] = message["tab"].DeepClone();
		var set = message["set"] as JsonArray;
		for ( int i = 0; i + 1 < set.Count; i += 2 ) _draft[set[i].ToString()] = set[i + 1]?.DeepClone();
		if ( message["drop"] is JsonArray gone ) foreach ( var key in gone ) _draft.Remove( key.ToString() );
		var access = message["access"];
		_draft["actions"] = access["actions"].DeepClone();
		_draft["travel"] = access["travel"]?.DeepClone();
		_draft["offersLimited"] = access["offersLimited"]?.DeepClone();
		_draft["reset"] = message["reset"]?.DeepClone();
	}
}
