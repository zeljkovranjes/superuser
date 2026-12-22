/// <summary>One local client on one hub. Detached drafts are never serialized to the host,
/// attached to a public surface or restored before a new authorized editor list arrives.</summary>
public sealed class SBDesignDrafts
{
	List<SBDesignSession> _pending = new List<SBDesignSession>();
	Dictionary<string, SBDesignResume> _held = new Dictionary<string, SBDesignResume>();
	public void Schedule( SBDesignSession session ) => _pending.Add( session );
	public void Detach( SBDesignSession session ) => _pending.Remove( session );
	public void Hold( string module, SBDesignResume draft ) => _held[module] = draft;
	public SBDesignResume Take( string module )
	{
		if ( !_held.ContainsKey( module ) ) return null;
		var draft = _held[module];
		_held.Remove( module );
		return draft;
	}

	public void Tick()
	{
		if ( _pending.Count == 0 ) return;
		var session = _pending[0];
		_pending.RemoveAt( 0 );
		session.Advance();
		if ( session.Pending ) _pending.Add( session );
	}

	public void Clear() { _pending.Clear(); _held.Clear(); }
}
