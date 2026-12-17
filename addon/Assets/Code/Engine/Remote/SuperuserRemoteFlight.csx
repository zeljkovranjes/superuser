/// <summary>One request on the link: its texture while the answer downloads, then the answer's pixels and bytes while they are read over frames.</summary>
public sealed class SuperuserRemoteFlight
{
	public SuperuserRemoteRequest Request { get; set; }
	public Texture Texture { get; set; }
	public double Started { get; set; }
	public Color32[] Pixels { get; set; }
	public byte[] Data { get; set; }
	public int Copied { get; set; }
	public int Frames { get; set; }
	public long ReadTicks { get; set; }
}
