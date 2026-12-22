/// <summary>
/// Addon API. A setting to register with Superuser.Setting: made by its kind, then described with <c>.Describe( … )</c>,
/// <c>.Group( … )</c>, <c>.Advanced()</c> and <c>.OnSharedPage()</c>.
/// </summary>
public sealed class SuperuserSettingDescriptor
{
	internal string Key = "";
	internal string Kind = "";
	internal string Title = "";
	internal string DefaultValue = "";
	internal double Minimum;
	internal double Maximum;
	internal string Choices = "";
	internal string Description = "";
	internal string Heading = "";
	internal bool IsAdvanced;
	internal bool IsShared;

	SuperuserSettingDescriptor( string kind, string key, string title, string defaultValue )
	{
		Kind = kind;
		Key = key ?? "";
		Title = title ?? "";
		DefaultValue = defaultValue ?? "";
	}

	/// <summary>A switch.</summary>
	public static SuperuserSettingDescriptor Boolean( string key, string title, bool defaultValue )
		=> new SuperuserSettingDescriptor( SuperuserSettingDefinition.Bool, key, title, defaultValue ? "true" : "false" );

	/// <summary>A whole number from <paramref name="minimum"/> to <paramref name="maximum"/>.</summary>
	public static SuperuserSettingDescriptor Integer( string key, string title, long defaultValue, long minimum, long maximum )
		=> new SuperuserSettingDescriptor( SuperuserSettingDefinition.Integer, key, title, SuperuserArgumentParser.Format( defaultValue ) ) { Minimum = minimum, Maximum = maximum };

	/// <summary>A number from <paramref name="minimum"/> to <paramref name="maximum"/>.</summary>
	public static SuperuserSettingDescriptor Number( string key, string title, double defaultValue, double minimum, double maximum )
		=> new SuperuserSettingDescriptor( SuperuserSettingDefinition.Number, key, title, SuperuserArgumentParser.Format( defaultValue ) ) { Minimum = minimum, Maximum = maximum };

	/// <summary>One of <paramref name="choices"/>, each a single word.</summary>
	public static SuperuserSettingDescriptor Choice( string key, string title, string defaultValue, List<string> choices )
		=> new SuperuserSettingDescriptor( SuperuserSettingDefinition.Choice, key, title, defaultValue ) { Choices = string.Join( ",", choices ) };

	/// <summary>Text of at most 256 characters.</summary>
	public static SuperuserSettingDescriptor Text( string key, string title, string defaultValue )
		=> new SuperuserSettingDescriptor( SuperuserSettingDefinition.Text, key, title, defaultValue );

	/// <summary>At most 64 items, comma separated.</summary>
	public static SuperuserSettingDescriptor List( string key, string title, string defaultValue )
		=> new SuperuserSettingDescriptor( SuperuserSettingDefinition.List, key, title, defaultValue );

	/// <summary>One or two sentences under the title.</summary>
	public SuperuserSettingDescriptor Describe( string text )
	{
		Description = text ?? "";
		return this;
	}

	/// <summary>The heading it is under.</summary>
	public SuperuserSettingDescriptor Group( string heading )
	{
		Heading = heading ?? "";
		return this;
	}

	/// <summary>Folded away until staff open it.</summary>
	public SuperuserSettingDescriptor Advanced()
	{
		IsAdvanced = true;
		return this;
	}

	/// <summary>Shown on the shared page instead of your addon's own section.</summary>
	public SuperuserSettingDescriptor OnSharedPage()
	{
		IsShared = true;
		return this;
	}
}
