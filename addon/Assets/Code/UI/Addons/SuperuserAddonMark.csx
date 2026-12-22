/// <summary>
/// How the menu marks everything that comes from an external Workshop addon. Drawn by Superuser from what the host
/// says, never by the addon, and the same everywhere. It names the source; it is no protection against hostile code.
/// </summary>
public static class SuperuserAddonMark
{
	public const string Source = "external";
	public const string Explained = "From the Steam Workshop: full code. It isn't sandboxed, and the Superuser registry didn't review it.";
	public const string ExplainedUnknown = "Full code from an unknown source. It isn't sandboxed, and the Superuser registry didn't review it.";
	public const string Undeclared = "This addon doesn't name the permissions it adds, so an update can add more without asking you again.";
	const string WorkshopPage = "https://steamcommunity.com/sharedfiles/filedetails/?id=";

	public static bool Is( SuperuserMenuModule module ) => module is not null && module.External;

	/// <summary>The external addon with this ID; null for anything else.</summary>
	public static SuperuserMenuModule Of( SuperuserMenuData data, string id )
	{
		var module = data is null || id == "" ? null : SuperuserModulesRules.Find( data, id );
		return Is( module ) ? module : null;
	}

	/// <summary>The mark: Steam's logo for a Workshop item, a globe when nobody can tell where the code comes from.</summary>
	public static Sandbox.UI.Label Icon( Sandbox.UI.Panel parent, string package )
	{
		var icon = SuperuserIcons.Add( parent, "" );
		icon.AddClass( "external-icon" );
		icon.TooltipClass = "superuser-tooltip";
		Set( icon, package );
		return icon;
	}

	/// <summary>Marks <paramref name="module"/> on a reused icon, or hides it for a module that isn't an external addon.</summary>
	public static void Show( Sandbox.UI.Label icon, SuperuserMenuModule module )
	{
		icon.SetClass( "hidden", !Is( module ) );
		if ( Is( module ) ) Set( icon, module.Workshop );
	}

	/// <summary>The mark with words next to it, on a line of its own.</summary>
	public static void Line( Sandbox.UI.Panel parent, string package, string words )
	{
		var line = parent.AddChild<Sandbox.UI.Panel>( "external-source" );
		Icon( line, package );
		SuperuserText.Clip( line.AddChild( new Sandbox.UI.Label( words, "external-package" ) ) );
	}

	public static string Explain( string package ) => SuperuserLocale.Text( package == "" ? ExplainedUnknown : Explained );

	static void Set( Sandbox.UI.Label icon, string package )
	{
		SuperuserIcons.Set( icon, package == "" ? "globe" : "steam" );
		icon.Tooltip = Explain( package );
	}

	const int MaximumNamed = 32;

	/// <summary>A title in a list that only takes text. The mark comes first and the title is cut, so a long one can't push anything out.</summary>
	public static string Named( SuperuserMenuModule module, string title ) => Is( module ) ? NamedFrom( module.Workshop, title ) : title;

	public static string NamedFrom( string package, string title )
	{
		var name = title.Length > MaximumNamed ? title.Substring( 0, MaximumNamed ).Trim() + "…" : title;
		return SuperuserLocale.Format( package == "" ? "Unknown source: {0}" : "Workshop: {0}", name );
	}

	/// <summary>"Workshop item 123" as the engine reports it, or that it is unknown.</summary>
	public static string Package( string package ) => package == "" ? SuperuserLocale.Text( "Package unknown" ) : SuperuserLocale.Format( "Workshop ID {0}", package );

	public static void OpenPage( string package )
	{
		if ( package != "" ) Game.Overlay.OpenUrl( WorkshopPage + package );
	}
}
