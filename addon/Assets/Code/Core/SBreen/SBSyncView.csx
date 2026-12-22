/// <summary>A single connection's cursor. Re-evaluate access when constructing each packet, including the
/// unsent tail of a snapshot. Revocation sends only a tombstone for a key this viewer already knew.</summary>
public sealed class SBSyncView
{
	public const int MaximumPlayers = SuperuserArgumentParser.MaximumOnlinePlayers;
	public const int PacketSize = 5600;
	public string Viewer;
	public Guid Ticket;
	public bool Staff;
	public bool Owner;
	public HashSet<string> Permissions = new HashSet<string>();
	public HashSet<string> Subjects = new HashSet<string>();
	public string Stamp;
	Dictionary<string, SBValue> _sent = new Dictionary<string, SBValue>();
	List<string> _queue = new List<string>();
	HashSet<string> _pending = new HashSet<string>();
	int _cursor;

	public void Enqueue( string key )
	{
		if ( _pending.Add( key ) ) _queue.Add( key );
	}

	bool Allowed( SBDataField field, string id )
	{
		if ( field is null || string.IsNullOrEmpty( field.Audience ) ) return false;
		if ( id != "" && !Subjects.Contains( id ) ) return false;
		if ( field.Audience == "everyone" ) return true;
		if ( field.Audience == "owner" ) return id == "" ? Owner : id == Viewer;
		if ( field.Audience == "staff" ) return Staff;
		return field.Audience.StartsWith( "perm:" ) && Permissions.Contains( field.Audience.Substring( 5 ) );
	}

	public void Refresh( SBSyncFeed feed )
	{
		_pending.Clear();
		_queue.Clear();
		_cursor = 0;
		// Revoke before introducing any newly visible values.
		foreach ( var key in _sent.Keys )
		{
			var split = key.IndexOf( '/' );
			var id = key.Substring( 0, split );
			if ( id != "~" && !Allowed( feed.Schema.Field( id == "" ? "server" : "player", key.Substring( split + 1 ) ), id ) ) Enqueue( key );
		}
		foreach ( var field in feed.Schema.Server.Values ) if ( Allowed( field, "" ) ) Enqueue( "/" + field.Name );
		foreach ( var id in Subjects )
			foreach ( var field in feed.Schema.Player.Values ) if ( Allowed( field, id ) ) Enqueue( id + "/" + field.Name );
		foreach ( var name in feed.Shared.Keys ) Enqueue( "~/" + name );
		if ( feed.Personal.ContainsKey( Viewer ) )
			foreach ( var name in feed.Personal[Viewer].Keys ) Enqueue( "~/" + name );
	}

	SBValue Project( SBSyncFeed feed, string key )
	{
		var split = key.IndexOf( '/' );
		var id = key.Substring( 0, split );
		var name = key.Substring( split + 1 );
		if ( id == "~" ) return feed.Transient( Viewer, name );
		var field = feed.Schema.Field( id == "" ? "server" : "player", name );
		if ( !Allowed( field, id ) ) return null;
		return (id == "" ? feed.Server : feed.Players).Get( id, field );
	}

	public string Packet( SBSyncFeed feed )
	{
		if ( _cursor >= _queue.Count ) return null;
		var packet = new StringBuilder();
		packet.Append( '[' );
		var count = 0;
		var stop = Math.Min( _queue.Count, _cursor + 128 );
		while ( _cursor < stop && count < 64 )
		{
			var key = _queue[_cursor];
			var value = Project( feed, key );
			var previous = _sent.ContainsKey( key ) ? _sent[key] : null;
			if ( value is null ? previous is not null : previous is null || previous.Kind != value.Kind || previous.Text != value.Text )
			{
				var row = new JsonArray();
				row.Add( JsonValue.Create( key ) );
				row.Add( JsonValue.Create( value is null ? "" : value.Kind ) );
				row.Add( JsonValue.Create( value is null ? "" : value.Text ) );
				var text = row.ToJsonString();
				if ( packet.Length + text.Length + 2 > PacketSize ) break;
				if ( count++ > 0 ) packet.Append( ',' );
				packet.Append( text );
				if ( value is null ) _sent.Remove( key );
				else _sent[key] = value;
			}
			_pending.Remove( key );
			_cursor++;
		}
		if ( _cursor == _queue.Count || _cursor >= 256 )
		{
			_queue.RemoveRange( 0, _cursor );
			_cursor = 0;
		}
		return count == 0 ? null : packet.Append( ']' ).ToString();
	}
}
