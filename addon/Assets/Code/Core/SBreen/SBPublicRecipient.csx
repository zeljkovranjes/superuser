/// <summary>Only bound leases participate in fan-out. A late member never consumes an unrelated partial delta.</summary>
public sealed class SBPublicRecipient
{
	public Guid Version;
	public SBPublicChannel Channel;
	public Action<string> Send;
	public bool Waiting;
	public int Seen;

	public void Leave( bool notify )
	{
		var channel = Channel;
		if ( channel is null ) return;
		Channel = null;
		if ( Waiting ) channel.Waiting--;
		channel.Detach( this );
		if ( notify ) Send( "~" );
	}

	public void Join( SBPublicChannel group, Guid version )
	{
		if ( Channel == group && Version == version ) return;
		if ( Channel is not null && Version == version ) Channel.Redact( this, group.Access );
		Leave( false );
		Version = version;
		Channel = group;
		Waiting = true;
		group.Members.Add( this );
		group.Waiting++;
	}
}
