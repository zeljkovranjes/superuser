/// <summary>
/// One request of the protocol, as the sync makes it and the link sends it: <see cref="Op"/> (session/init,
/// session/claim, records/push, records/pull) and its parameters, without the nonce, time and signature the link adds.
/// The answer comes back in <see cref="Answer"/> ("" when nothing came). Told apart by <see cref="Id"/>: scripts can't
/// compare script objects.
/// </summary>
public sealed class SuperuserRemoteRequest
{
	public int Id { get; set; }
	public string Op { get; set; } = "";
	public string Query { get; set; } = "";
	/// <summary>init, claim, push or pull: how the answer is read.</summary>
	public string Kind { get; set; } = "";
	/// <summary>A push piece's index, else -1.</summary>
	public int Piece { get; set; } = -1;
	/// <summary>The change number it carries, else 0.</summary>
	public long U { get; set; }
	public string Answer { get; set; } = "";
	/// <summary>When its sender made it (the sender's clock), for one that needs to know.</summary>
	public double Started { get; set; }
	/// <summary>Host-observed time from starting the request to receiving the response, excluding the send queue.</summary>
	public int LatencyMs { get; set; } = -1;
}
