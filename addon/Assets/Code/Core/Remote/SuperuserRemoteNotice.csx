/// <summary>
/// Something the sync wants told, for the host to pass on: <see cref="Kind"/> "info" or "warn" (one log line, and staff
/// hear a warning) or "audit" (an audit entry for <see cref="Action"/>, with <see cref="Outcome"/>). Never holds the key.
/// </summary>
public sealed class SuperuserRemoteNotice
{
	public string Kind { get; set; } = "";
	public string Action { get; set; } = "";
	public string Outcome { get; set; } = "";
	public string Text { get; set; } = "";
}
