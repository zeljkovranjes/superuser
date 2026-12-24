/// <summary>A network rank given or removed on this (main) server, waiting to be sent.</summary>
public sealed class SUNetStaffChange
{
	public string Id { get; set; } = "";
	public SUNetStaff Staff { get; set; }
	public string Actor { get; set; } = "";
	public string ActorName { get; set; } = "";
}
