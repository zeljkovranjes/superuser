public sealed class SBSetting
{
	public string Name;
	public string Type;
	public string Catalog = "";
	public string ListUI = "";
	public SBPickerSpec Picker;
	public string Placeholder = "";
	public bool AllowManualId = true;
	public string OnAdd = "";
	public string OnRemove = "";
	public string OnReset = "";
	public string OnToggle = "";
	public string OnClear = "";
	public string Default;
	public string Label;
	public string Description = "";
	public bool Advanced;
	public bool Document;
	public bool Inverted;
	public string Group = "";
	public string Choices = "";
	public double Min;
	public double Max;

	// The VM still reads a string. Compilation and registration must agree on the stored list and its limits.
	public SuperuserSettingDefinition Definition( string id )
	{
		var kind = Type == "string" ? "text" : Type == "int" ? "integer" : Type == "enum" ? "choice" : Type;
		var key = id + "." + Name;
		if ( ListUI != "" || Catalog != "" ) kind = "list";
		var definition = new SuperuserSettingDefinition( id, key, kind, Default, Min, Max, Choices,
			Group, "settings", string.IsNullOrEmpty( Label ) ? Name : Label, Description, Advanced, Catalog, ListUI, Document );
		definition.Placeholder = Placeholder;
		definition.Inverted = Inverted;
		definition.Picker = Picker;
		definition.AllowManualId = AllowManualId;
		definition.OnAdd = OnAdd;
		definition.OnRemove = OnRemove;
		definition.OnReset = OnReset;
		definition.OnToggle = OnToggle;
		definition.OnClear = OnClear;
		return definition;
	}
}
