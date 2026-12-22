/// <summary>
/// How the menu marks everything that comes from an external Workshop addon. Drawn by Superuser from what the host
/// says, never by the addon, and the same everywhere. It names the source; it is no protection against hostile code.
/// </summary>
public static class SuperuserAddonMark
{
	public const string Source = "external";
	public const string Explained = "External addon: full code from the Steam Workshop. It isn't sandboxed, and the Superuser registry didn't review it.";
	public const string Undeclared = "This addon doesn't name the permissions it adds, so an update can add more without asking you again.";
	const string WorkshopPage = "https://steamcommunity.com/sharedfiles/filedetails/?id=";

	public static bool Is( SuperuserMenuModule module ) => module is not null && module.External;
	public static bool Has( SuperuserMenuData data, string id ) => id != "" && Is( SuperuserModulesRules.Find( data, id ) );

	/// <summary>The badge, where there is room for words.</summary>
	public static SuperuserChip Badge( Sandbox.UI.Panel parent )
	{
		var badge = StatusBadge.Add( parent, SuperuserLocale.Text( "External addon" ), "warn" );
		badge.AddClass( "external-mark" );
		Explain( badge );
		return badge;
	}

	/// <summary>The icon, in narrow lists.</summary>
	public static Sandbox.UI.Label Icon( Sandbox.UI.Panel parent )
	{
		var icon = SuperuserIcons.Add( parent, "globe" );
		icon.AddClass( "external-icon" );
		Explain( icon );
		return icon;
	}

	const int MaximumNamed = 32;

	/// <summary>A title in a list that only takes text. The mark comes first and the title is cut, so a long one can't push anything out.</summary>
	public static string Named( SuperuserMenuModule module, string title )
	{
		if ( !Is( module ) ) return title;
		return SuperuserLocale.Format( "External: {0}", title.Length > MaximumNamed ? title.Substring( 0, MaximumNamed ).Trim() + "…" : title );
	}

	static void Explain( Sandbox.UI.Panel panel )
	{
		panel.Tooltip = SuperuserLocale.Text( Explained );
		panel.TooltipClass = "superuser-tooltip";
	}

	/// <summary>"Workshop item 123" as the engine reports it, or that it is unknown.</summary>
	public static string Package( string package ) => package == "" ? SuperuserLocale.Text( "Package unknown" ) : SuperuserLocale.Format( "Workshop ID {0}", package );

	public static void OpenPage( string package )
	{
		if ( package != "" ) Game.Overlay.OpenUrl( WorkshopPage + package );
	}
}
