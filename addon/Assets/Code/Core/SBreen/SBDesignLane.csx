/// <summary>One (module, connection, lease). Private replies are ordered. A superseding publication
/// starts a fresh tagged transfer in place of any unfinished one, against the last complete manifest.</summary>
public sealed class SBDesignLane
{
	public Guid Player, Version;
	public Func<bool, bool> Allowed;
	public Action<SBDesignMessage> Send;
	public List<SBDesignMessage> Pending = new List<SBDesignMessage>();
	public bool Scheduled;
	public bool CanForget;
	HashSet<string> _known;

	public void Publish( SBDesignPublication publication )
	{
		var message = new SBDesignMessage { Parts = publication.Parts( _known ), Published = publication.Ids };
		for ( int i = 0; i < Pending.Count; i++ )
		{
			if ( Pending[i].Published is null ) continue;
			Pending[i] = message;
			return;
		}
		Pending.Add( message );
	}

	public void Revoke()
	{
		// Drop any earlier editor control message too, including a redundant close.
		for ( int i = Pending.Count - 1; i >= 0; i-- ) if ( Pending[i].Published is null ) Pending.RemoveAt( i );
	}

	public void Clear()
	{
		Pending.Clear();
		_known = null;
		Scheduled = false;
	}

	public void Step()
	{
		var message = Pending[0];
		if ( !Allowed( message.Private ) )
		{
			if ( message.Private && Allowed( false ) ) Revoke();
			else Clear();
			return;
		}
		Send( message );
		message.Index++;
		if ( message.Index != message.Parts.Count ) return;
		if ( message.Published is not null ) _known = message.Published;
		Pending.RemoveAt( 0 );
	}
}
