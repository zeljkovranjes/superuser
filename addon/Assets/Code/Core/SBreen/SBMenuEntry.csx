/// <summary>One literal declaration. Commands and authorization stay on the host; clients receive only presentation and a slot.</summary>
public sealed class SBMenuEntry
{
	public string Kind;
	public string Label;
	public string Group = "";
	public string Id = "";
	public string Icon = "";
	public string Perm = "";
	public SBHandler Command;
}
