/// <summary>One in-flight, privately addressed read per picker. Closing or changing the query drops stale chunks.</summary>
public sealed class SBAssetClient
{
	Guid _ticket;
	SBHub _hub;
	int _next;
	int _count;
	float _timeout;
	StringBuilder _buffer;
	string _reply;
	public bool Pending => _hub is not null;

	public void Cancel()
	{
		if ( _hub is not null ) _hub.Browsers.Remove( _ticket );
		_hub = null;
		_buffer = null;
		_reply = null;
	}

	public void Send( string key, string query, string mode, string batch, bool manual )
	{
		_hub = SBHub.Find();
		if ( _hub is null ) throw new Exception( "Waiting for the host." );
		_ticket = Guid.NewGuid();
		_next = 0;
		_timeout = RealTime.Now + 8f;
		_buffer = new StringBuilder();
		_hub.Browsers[_ticket] = this;
		_hub.BrowseAssets( _ticket, key, query, mode, batch, manual );
	}

	public void Receive( int index, int count, string text )
	{
		if ( index != _next || count < 1 || count > SBHub.MaxParts || text is null || text.Length > SBHub.Chunk ) return;
		if ( index == 0 ) _count = count;
		if ( count != _count ) return;
		_buffer.Append( text );
		if ( ++_next != count ) return;
		_reply = _buffer.ToString();
		_hub.Browsers.Remove( _ticket );
	}

	public string Take()
	{
		if ( _reply is null && RealTime.Now > _timeout ) throw new Exception( "The picker request timed out." );
		var text = _reply;
		if ( text is not null ) Cancel();
		return text;
	}
}
