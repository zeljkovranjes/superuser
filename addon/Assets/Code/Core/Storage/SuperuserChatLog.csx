/// <summary>The host's recent public chat. Like audit days, chat stays off the remote mirror and host handoff.</summary>
public sealed class SuperuserChatLog
{
	public const int Limit = 200;
	SuperuserDocumentFile _file = new SuperuserDocumentFile( "chat", 1, "superuser/chat/recent" );
	long _sequence;
	bool _refreshBoth;
	public List<SuperuserMenuLogEntry> Lines { get; private set; } = new List<SuperuserMenuLogEntry>();
	public bool Dirty { get; private set; }

	public List<string> Open( SuperuserStore store, long now )
	{
		_file.Open( store, now );
		while ( _file.Document is not null )
		{
			try
			{
				Read( _file.Document.Data );
				break;
			}
			catch ( Exception e )
			{
				if ( !_file.Reject( store, e.Message, now ) ) break;
			}
		}
		var warnings = _file.TakeWarnings();
		if ( !_file.CanWrite ) warnings.Add( "Public chat will only be kept for this session: " + _file.Error );
		return warnings;
	}

	void Read( JsonObject data )
	{
		var sequence = SuperuserJson.Long( data, "sequence", "chat" );
		var items = SuperuserJson.Array( data, "messages", Limit, "chat" );
		if ( sequence < items.Count || sequence == long.MaxValue ) throw new Exception( "Invalid chat sequence." );
		var lines = new List<SuperuserMenuLogEntry>( Limit );
		for ( int i = 0; i < items.Count; i++ )
		{
			var item = SuperuserJson.Item( items, i, "chat" );
			var entry = new SuperuserMenuLogEntry();
			entry.Kind = "chat";
			entry.Id = (sequence - items.Count + i + 1).ToString();
			entry.AtTicks = SuperuserJson.Long( item, "at", "chat" );
			entry.ActorSteamId = SuperuserJson.Text( item, "actor", 20, "chat" );
			if ( entry.AtTicks <= 0 || entry.AtTicks > DateTime.MaxValue.Ticks || !SuperuserSteamId.IsValid( entry.ActorSteamId ) )
				throw new Exception( "Invalid public chat timestamp or player." );
			entry.ActorName = SuperuserJson.Text( item, "name", SuperuserAuditEntry.MaximumNameLength, "chat" );
			entry.Text = SuperuserJson.Text( item, "text", SuperuserAuditEntry.MaximumArgumentsLength, "chat" );
			lines.Add( entry );
		}
		// Arrival stays zero: restored rows are history, not new messages on a paused page.
		Lines = lines;
		_sequence = sequence;
	}

	public void Add( SuperuserMenuLogEntry entry )
	{
		if ( Lines.Count == Limit ) Lines.RemoveAt( 0 );
		_sequence++;
		entry.Id = _sequence.ToString();
		Lines.Add( entry );
		Dirty = _file.CanWrite;
	}

	/// <summary>Expire history in place: the activity log holds this same list. Never reuse a removed message's id.</summary>
	public bool Prune( long cutoffTicks )
	{
		var kept = 0;
		for ( var i = 0; i < Lines.Count; i++ )
		{
			if ( Lines[i].AtTicks < cutoffTicks ) continue;
			if ( kept != i ) Lines[kept] = Lines[i];
			kept++;
		}
		if ( kept == Lines.Count ) return false;
		Lines.RemoveRange( kept, Lines.Count - kept );
		Dirty = _file.CanWrite;
		_refreshBoth = Dirty;
		return true;
	}

	public string Flush( SuperuserStore store )
	{
		if ( !Dirty ) return null;
		var items = new JsonArray();
		foreach ( var entry in Lines )
		{
			var item = new JsonObject();
			item["at"] = JsonValue.Create( entry.AtTicks );
			item["actor"] = JsonValue.Create( entry.ActorSteamId );
			item["name"] = JsonValue.Create( entry.ActorName );
			item["text"] = JsonValue.Create( entry.Text );
			items.Add( item );
		}
		var data = new JsonObject();
		data["sequence"] = JsonValue.Create( _sequence );
		data["messages"] = items;
		var problem = _file.Save( store, data );
		if ( problem is not null ) return problem;
		// Replace the old recovery copy only after the clean one has verified, even on a quiet server.
		if ( _refreshBoth )
		{
			_refreshBoth = false;
			problem = _file.Save( store, data );
		}
		if ( problem is null ) Dirty = false;
		return problem;
	}
}
