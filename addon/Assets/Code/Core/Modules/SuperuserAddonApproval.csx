/// <summary>One owner's decision about an external addon, and exactly what it was given for.</summary>
public sealed class SuperuserAddonApproval
{
	public string Id = "";
	public bool Enabled;

	/// <summary>The Workshop ID it came from; "" when Superuser couldn't tell.</summary>
	public string Package = "";

	/// <summary>The permissions it declared (<see cref="SuperuserAddonRules.Declared"/>), comma separated and sorted.</summary>
	public string Declared = "";
}
