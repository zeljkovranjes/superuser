public sealed class SBStatItem
{
	public string Id { get; set; } = "";
	public string Name { get; set; } = "";
	public string Category { get; set; } = "";
	public string Icon { get; set; } = "";
	public List<SBStatField> Fields { get; set; } = new List<SBStatField>();

	public SBStatField Field( string id )
	{
		foreach ( var field in Fields ) if ( field.Id == id ) return field;
		return null;
	}
}
