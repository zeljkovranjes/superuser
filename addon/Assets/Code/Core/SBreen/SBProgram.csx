public sealed class SBProgram
{
	public string Id;
	public string Title;
	public string Version = "1.0.0";
	// First compatible runtime, independent of the server's current patch release.
	public const string Baseline = "0.1.0";
	// The runtime that introduced free-form panels, stored fields, module calls and local functions.
	public const string Platform = "0.1.17";
	public const string Profiler = "0.1.19";
	public const string LiveViews = "0.1.20";
	static int Rank( string version ) => version == LiveViews ? 3 : version == Profiler ? 2 : version == Platform ? 1 : 0;
	public void RequireBuild( string version )
	{
		if ( Rank( version ) > Rank( MinSuperuser ) ) MinSuperuser = version;
	}
	public string MinSuperuser = Baseline;
	public SBDataSchema Data = new SBDataSchema();
	public SBGuiDefinition Gui = new SBGuiDefinition();
	public string GuiSource = "";
	public List<SBMenuEntry> GameEntries = new List<SBMenuEntry>();
	public Dictionary<string, bool> Addons = new Dictionary<string, bool>();
	// Enabled host addons, separate from revision-pinned tool and weapon exports.
	public Dictionary<string, string> RequiredAddons = new Dictionary<string, string>();
	public bool NeedsAppearance;
	public string Description = "";
	public string Changelog = "";
	public string Author = "";
	public string Requires = "";
	public string Game = "";
	public List<string> Exports = new List<string>();
	public List<string> Promises = new List<string>();
	public Dictionary<string, List<string>> Needs = new Dictionary<string, List<string>>();

	public static void Include( List<string> list, string key )
	{
		var lo = 0;
		var hi = list.Count;
		while ( lo < hi )
		{
			var mid = (lo + hi) / 2;
			var cmp = string.CompareOrdinal( list[mid], key );
			if ( cmp == 0 ) return;
			if ( cmp < 0 ) lo = mid + 1;
			else hi = mid;
		}
		list.Insert( lo, key );
	}

	public void Need( string reference, string kind )
	{
		var id = reference.Split( '@' )[0];
		if ( !Needs.ContainsKey( id ) ) Needs[id] = new List<string>();
		Include( Needs[id], kind + ":" + reference.Substring( reference.IndexOf( '/' ) + 1 ) );
	}
	public List<string> Labels = new List<string>();
	public List<string> LabelImports = new List<string>();
	public string PlayerTag = "";
	public List<string> Slots = new List<string>();
	public List<string> SlotImports = new List<string>();
	public List<string> Hooks = new List<string>();
	public Dictionary<string, string> Imports = new Dictionary<string, string>();
	public bool Enabled = true;
	public bool Sidebar = true;
	public List<SBSetting> Settings = new List<SBSetting>();
	public List<SBHandler> Commands = new List<SBHandler>();
	public List<SBHandler> Events = new List<SBHandler>();
	public Dictionary<string, SBHandler> Pickers = new Dictionary<string, SBHandler>();
	public List<string> Capabilities = new List<string>();
	public HashSet<string> Grants = new HashSet<string>();
	public List<string> Permissions = new List<string>();
	public Dictionary<string, string> PermissionRanks;
	public string DiagnosticsPermission = "";
	public string LayoutPermission = "";
	public SBRecordSchema Collection;
	public SBStatConfig Stats;
	public string EditorSource = "";
	public string PreviewSource = "";
	public List<SBView> Ui = new List<SBView>();
}
