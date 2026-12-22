/// <summary>Only bound leases participate in fan-out. A late member never consumes an unrelated partial delta.</summary>
public sealed class SBPublicRecipient
{
	public Guid Version;
	public SBPublicChannel Channel;
	public Action<string> Send;
	public bool Waiting;
	public int Seen;
	// The viewer's own marks, sent before the first and settled after the last shared packet of an update.
	public string Marks = SBPublicMarks.None;
	string _shown = SBPublicMarks.None;
	bool _open;
	public bool Holds { get; private set; }

	public void Deliver( string packet )
	{
		Holds = true;
		Send( packet );
	}

	public void Open()
	{
		if ( _shown == Marks ) return;
		_shown = Marks;
		_open = true;
		Deliver( SBPublicMarks.Tag + Marks );
	}

	public bool Settle()
	{
		Open();
		if ( !_open ) return false;
		_open = false;
		Deliver( "*" );
		return true;
	}

	void Forget()
	{
		Holds = _open = false;
		_shown = SBPublicMarks.None;
	}

	public void Leave( bool notify )
	{
		var channel = Channel;
		if ( channel is null ) return;
		Channel = null;
		if ( Waiting ) channel.Waiting--;
		channel.Detach( this );
		if ( !notify ) return;
		Send( "~" );
		Forget();
	}

	public void Join( SBPublicChannel group, Guid version )
	{
		if ( Channel == group && Version == version ) return;
		if ( Version != version ) Forget();
		else if ( Channel is not null )
		{
			// A viewer still waiting holds the snapshot of an earlier group. This one never recorded what
			// that was, so it can't take back single values: start over rather than keep a revoked one.
			if ( !Waiting ) Channel.Redact( this, group.Access );
			else if ( Holds ) { Send( "~" ); Forget(); }
		}
		Leave( false );
		Version = version;
		Channel = group;
		Waiting = true;
		group.Members.Add( this );
		group.Waiting++;
	}
}
