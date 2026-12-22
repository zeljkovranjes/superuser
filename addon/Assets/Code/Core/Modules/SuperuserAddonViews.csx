/// <summary>Every piece of UI the running external addons registered, and the rows the menu gets of them.</summary>
public sealed class SuperuserAddonViews
{
	public const int MaximumPerAddon = 24;
	public const int MaximumName = 32;
	public const int MaximumTitle = 48;

	List<SuperuserAddonView> _views = new List<SuperuserAddonView>();

	/// <summary>Rises with every change.</summary>
	public int Version { get; private set; }
	public List<SuperuserAddonView> All => _views;

	/// <summary>Null when added, else why not.</summary>
	public string Register( SuperuserAddonView view )
	{
		if ( !SuperuserKey.IsValid( view.Name ) || view.Name.Contains( "." ) || view.Name.Length > MaximumName )
			return $"The name '{view.Name}' must be one lowercase word of at most {MaximumName} characters.";
		if ( view.Kind != SuperuserAddonView.Hud && view.Kind != SuperuserAddonView.Settings && (string.IsNullOrWhiteSpace( view.Title ) || view.Title.Length > MaximumTitle) )
			return $"'{view.Name}' needs a title of at most {MaximumTitle} characters.";
		var count = 0;
		foreach ( var other in _views )
		{
			if ( other.Owner != view.Owner ) continue;
			if ( other.Name == view.Name ) return $"'{view.Name}' is registered twice.";
			if ( view.Kind == SuperuserAddonView.Settings && other.Kind == view.Kind ) return "An addon has one settings panel.";
			count++;
		}
		if ( count >= MaximumPerAddon ) return $"At most {MaximumPerAddon} pieces of UI for each addon.";
		_views.Add( view );
		Version++;
		return null;
	}

	public void Unregister( string owner )
	{
		var before = _views.Count;
		_views.RemoveAll( view => view.Owner == owner );
		if ( _views.Count != before ) Version++;
	}

	/// <summary>The rows for the menu, in the form sBreen views have. A HUD isn't one: players without the menu see it too.</summary>
	public List<SBViewWire> Rows()
	{
		var rows = new List<SBViewWire>();
		foreach ( var view in _views )
		{
			if ( view.Kind == SuperuserAddonView.Hud ) continue;
			if ( view.Kind == SuperuserAddonView.Action )
			{
				var action = Row( view, "ui.playerAction", view.Id );
				action.Spec.Args["label"] = view.Title;
				action.Spec.Args["icon"] = view.Icon;
				action.UseCommand( view.Command );
				rows.Add( action );
				continue;
			}
			var panel = Row( view, SBViewWire.External, view.Id + "-p" );
			panel.Spec.Args["panel"] = view.Panel;
			if ( view.Kind == SuperuserAddonView.Settings )
			{
				panel.Id = view.Id;
				panel.Spec.Args["surface"] = SuperuserAddonView.Settings;
				rows.Add( panel );
				continue;
			}
			var root = Row( view, view.Kind == SuperuserAddonView.Page ? "ui.page" : view.Kind == SuperuserAddonView.Profile ? "ui.profileTab" : "ui.home", view.Id );
			root.Spec.Args["title"] = view.Title;
			if ( view.Icon != "" ) root.Spec.Args["icon"] = view.Icon;
			root.Children = new List<SBViewWire> { panel };
			rows.Add( root );
		}
		return rows;
	}

	static SBViewWire Row( SuperuserAddonView view, string kind, string id )
	{
		var row = new SBViewWire { Module = view.Owner, Id = id, Spec = new SBView { Kind = kind } };
		if ( view.Permission != "" ) row.Spec.Args["perm"] = view.Permission;
		return row;
	}

	/// <summary>The HUD panels one player's machine shows: "id|name|class" lines, "" for none.</summary>
	public string Hud( Func<string, bool> has )
	{
		var lines = new List<string>();
		foreach ( var view in _views )
			if ( view.Kind == SuperuserAddonView.Hud && (view.Permission == "" || has( view.Permission )) ) lines.Add( view.Owner + "|" + view.Name + "|" + view.Panel );
		return string.Join( "\n", lines );
	}
}
