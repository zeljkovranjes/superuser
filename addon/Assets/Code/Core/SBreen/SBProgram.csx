public sealed class SBProgram
{
	public string Id;
	public string Title;
	public string Version = "1.0.0";
	// First compatible runtime, independent of the server's current patch release.
	public const string Baseline = "0.1.0";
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
