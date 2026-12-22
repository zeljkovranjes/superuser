/// <summary>A request players' machines may send to an external addon, and its limits.</summary>
public sealed class SuperuserAddonRoute
{
	public string Name = "";
	public string Owner = "";

	/// <summary>"" lets every player send it.</summary>
	public string Permission = "";
	public int MaximumLength;
	public SuperuserRateLimiter Limiter;
}
