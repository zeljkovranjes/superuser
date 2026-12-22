/// <summary>One piece of UI an external addon registered on the host. Players' machines make the panel themselves, by its class name.</summary>
public sealed class SuperuserAddonView
{
	public const string Page = "page";
	public const string Profile = "profile";
	public const string Home = "home";
	public const string Settings = "settings";
	public const string Hud = "hud";
	public const string Action = "action";

	public string Owner = "";
	public string Kind = "";
	public string Name = "";
	public string Title = "";
	public string Icon = "";

	/// <summary>Who sees it: a permission, or "" for any staff member (a HUD: every player).</summary>
	public string Permission = "";

	/// <summary>The class derived from SuperuserPanel; "" for an action.</summary>
	public string Panel = "";

	/// <summary>An action's own command: its first argument is the player.</summary>
	public string Command = "";

	/// <summary>The same after a restart, so an open page stays open. The form the menu's view reader accepts.</summary>
	public string Id => "sb." + Owner + ".v" + Name;
}
