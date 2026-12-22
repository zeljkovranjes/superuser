public sealed class SBHandler
{
	public string Name;
	public string QualifiedName;
	public string Picker;
	public string Perm = "";
	public string PropAction = "";
	public string Gate = "";
	public string SessionAction = "";
	public bool OpensLogs;
	public List<string> ReviewOperations = new List<string>();
	public bool ReviewAction => ReviewOperations.Count != 0;
	public bool SendsPrivate;
	public bool WritesStyle;
	public bool WritesStats;
	public string ObservationAction = "";
	public string Description = "";
	public int Priority;
	public bool Immunity;
	public bool Bulk;
	public string BulkAction = "";
	public List<SBArg> Args = new List<SBArg>();
	public List<SBNode> Body;
	public SBToken Site;
}
