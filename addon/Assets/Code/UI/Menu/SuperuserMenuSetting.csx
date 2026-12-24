/// <summary>
/// One setting the admin may see (for the palette and the Settings section), shown with <see cref="SuperuserMenuSettingRow"/>
/// and changed by the command <c>set &lt;key&gt; &lt;value&gt;</c>. Plain data, kept in <see cref="SuperuserMenuData"/> by its feed.
/// </summary>
public sealed class SuperuserMenuSetting
{
	/// <summary>Its key ("moderation.equal_rank", "sandbox.allow.pvp").</summary>
	public string Key { get; set; } = "";
	public string Title { get; set; } = "";

	/// <summary>One sentence: what it does.</summary>
	public string Description { get; set; } = "";

	/// <summary>Its group on the settings page ("Moderation", or a game's settings group).</summary>
	public string Group { get; set; } = "";

	/// <summary>The section that shows it ("settings", or a module's id).</summary>
	public string Section { get; set; } = "settings";

	/// <summary>The registering module, even when it puts a control in the shared Settings section.</summary>
	public string Module { get; set; } = "";
	public string Editor { get; set; } = "";
	public string Catalog { get; set; } = "";
	public string ListUI { get; set; } = "";
	public string Placeholder { get; set; } = "";
	public bool AllowManualId { get; set; }
	public bool Inverted { get; set; }
	public bool Document { get; set; }
	public bool RankRule { get; set; }

	/// <summary>The ranks this rule never reaches, comma-separated (<see cref="SuperuserDupePolicy.Excluded"/>).</summary>
	public string Excluded { get; set; } = "";
	public JsonObject Picker { get; set; }
	public string PickerLayout { get; set; } = "";
	public string OnAdd { get; set; } = "";
	public string OnRemove { get; set; } = "";
	public string OnReset { get; set; } = "";
	public string OnToggle { get; set; } = "";
	public string OnClear { get; set; } = "";

	/// <summary>Shared, host-supplied choices for registered_tools rule lists. Null for a plain input.</summary>
	public List<SuperuserSuggestion> Autocomplete { get; set; }

	/// <summary>
	/// "bool" (Value "true"/"false"), "number" or "integer" (between <see cref="Min"/> and <see cref="Max"/>; an integer
	/// is whole), "choice" (one of <see cref="Choices"/>), "list" (items comma-separated, any of <see cref="Choices"/> if it has them) or "text".
	/// </summary>
	public string Kind { get; set; } = "text";

	public bool HasDefault { get; set; }
	public float Step { get; set; }
	public float Min { get; set; }
	public float Max { get; set; } = 100f;
	public List<string> Choices { get; set; } = new List<string>();

	/// <summary>What to call each of <see cref="Choices"/>; empty when they are words already.</summary>
	public List<string> Labels { get; set; } = new List<string>();

	/// <summary>Its value as text, and its default.</summary>
	public string Value { get; set; } = "";
	public string Default { get; set; } = "";

	Dictionary<string, string> _overrides;

	public void SetOverride( string rank, string value )
	{
		_overrides ??= new Dictionary<string, string>();
		_overrides[rank] = value;
	}

	/// <summary>Null inherits the server value. An empty string is a real override, e.g. no blocked tools.</summary>
	public string Override( string rank ) => _overrides is not null && _overrides.ContainsKey( rank ) ? _overrides[rank] : null;
}
