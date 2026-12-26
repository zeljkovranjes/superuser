/// <summary>A second Ownable in front of the object's own: Sandbox's access check reads the first one it finds.</summary>
public sealed class SuperuserPropProtectionLoan
{
	public SuperuserPropProtectionProp Record { get; set; }
	public GameObject Target { get; set; }
	public Ownable Front { get; set; }

	/// <summary>Who has access through it for now; null while the host keeps the object closed.</summary>
	public Connection Holder { get; set; }
	public float Until { get; set; }
}
