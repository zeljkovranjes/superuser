/// <summary>One connection, one nonce, one operation; cancellation and expiry also consume the nonce.</summary>
public sealed class SBGuiTicket
{
	public Guid Nonce = Guid.NewGuid();
	public Guid Player;
	public double Until;
	public bool Used;

	public SBGuiTicket( Guid player, double now ) { Player = player; Until = now + 30; }
	public bool Take( Guid player, Guid nonce, double now )
	{
		if ( Used || player != Player || nonce != Nonce || nonce == Guid.Empty ) return false;
		Used = true;
		return now < Until;
	}
}
