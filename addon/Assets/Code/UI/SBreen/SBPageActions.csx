/// <summary>Module actions never supply a command line. The native runner owns confirmation, validation, target resolution and submission.</summary>
public static class SBPageActions
{
	public static string Tone( string value )
	{
		if ( value == "ok" || value == "success" || value == "green" ) return "ok";
		if ( value == "warn" || value == "warning" || value == "amber" ) return "warn";
		if ( value == "error" || value == "danger" || value == "red" ) return "error";
		if ( value == "info" || value == "blue" ) return "info";
		return "muted";
	}

	public static string Style( SBViewWire view )
	{
		var style = view.Arg( "style", view.Kind == "ui.playerAction" ? 3 : 2, "" );
		return style == "primary" || style == "ghost" ? style : style == "danger" ? "destructive" : "secondary";
	}

	public static string Icon( SBViewWire view )
	{
		var icon = view.Arg( "icon", view.Kind == "ui.contextAction" ? 3 : view.Kind == "ui.playerAction" ? 2 : 1, "" );
		return SuperuserIcons.Glyph( icon ) != "" ? icon : "module";
	}

	static bool Allowed( SuperuserMenuData data, SBViewWire view )
	{
		var perm = view.Arg( "perm", -1, "" );
		if ( !data.IsAdmin() || perm != "" && !data.Has( perm ) ) return false;
		foreach ( var module in data.Modules() )
			if ( module.Id == view.Module ) return module.Running;
		return false;
	}

	static SuperuserCommandDescriptor Resolve( SuperuserMenuData data, SBViewWire view ) => ResolveName( data, view, view.Command );

	public static SuperuserCommandDescriptor ResolveName( SuperuserMenuData data, SBViewWire view, string name )
	{
		if ( !Allowed( data, view ) || data.CommandInfo( name ).Module != view.Module ) return null;
		foreach ( var command in data.Commands() )
			if ( command.Name == name && SuperuserMenuCommandPages.Allowed( data, command ) ) return command;
		return null;
	}

	public static bool Current( SuperuserMenuData data, SBViewWire source )
	{
		foreach ( var view in data.Views )
			if ( view.Id == source.Id ) return view.Snapshot == source.Snapshot && Allowed( data, view );
		return false;
	}

	public static void Profile( Sandbox.UI.Panel from, SuperuserMenuData data, SuperuserMenuProfile head, Sandbox.UI.Panel badges, Sandbox.UI.Panel grid )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( head.Online && host is not null )
		{
			host.PlayerTags.Read( host.Ranks );
			// Prefixes defaults to the plain escaped rank title, already in the profile header.
			var source = host.PlayerTags.Source( head.SteamId, false );
			if ( source != "" && source != SBTextEffects.Escape( head.RankTitle ) && source != SBTextEffects.Escape( head.Prefix ) )
				host.PlayerTags.Decorate( badges, head.SteamId, false );
		}
		var labels = new SBLabels();
		foreach ( var view in data.Views )
		{
			if ( view.Kind == "ui.playerBadge" && badges.ChildrenCount < SuperuserMenuProfile.MaximumBadges && Allowed( data, view ) )
			{
				var text = SuperuserMenuProfile.BadgeText( view.Arg( "text", 0, "" ) );
				if ( text != "" )
				{
					var badge = SuperuserStatusBadge.Add( badges, text, Tone( view.Arg( "tone", 1, "" ) ) );
					badge.SetChildIndex( SuperuserIcons.Add( badge, "module" ), 0 );
					badge.Tooltip = view.Module + ": " + text;
				}
			}
			if ( !head.Online || view.Kind != "ui.playerAction" || !view.Targets.Contains( head.SteamId ) || Resolve( data, view ) is null ) continue;
			var button = grid.AddChild( new SuperuserButton( labels.Take( view.Label ), Style( view ), RowClick( from, view, head.SteamId ) ) );
			button.LeadingIcon( Icon( view ) );
			var addon = SuperuserAddonMark.Of( data, view.Module );
			if ( addon is not null ) SuperuserAddonMark.Icon( button, addon.Workshop );
		}
	}

	// Never replace the native menu. On a surface without one, wait for a permitted item before opening a popover.
	public static void Context( SuperuserContextMenu menu, Sandbox.UI.Panel from, string surface, string id )
	{
		var root = SuperuserMenuSections.Root( from );
		if ( root is null || !root.IsOpen || !SBViewWire.Native( surface ) || !root.Allowed( surface ) || string.IsNullOrEmpty( id ) ) return;
		SBLabels labels = null;
		foreach ( var view in root.Data.Views )
		{
			if ( view.Kind == "ui.playerAction" ? surface != "players" : view.Kind != "ui.contextAction" || view.Surface != surface ) continue;
			if ( (view.Targets is not null && !view.Targets.Contains( id )) || Resolve( root.Data, view ) is null ) continue;
			if ( labels is null )
			{
				labels = new SBLabels();
				if ( menu is null ) menu = SuperuserContextMenu.OpenAt( from, Mouse.Position );
				else foreach ( var child in menu.Descendants )
					if ( child is Sandbox.UI.Label item && child.HasClass( "item-label" ) ) labels.Reserve( item.Text );
				menu.AddHeading( SuperuserLocale.Text( "Modules" ) );
			}
			var row = menu.Add( Icon( view ), labels.Take( view.Label ) + "…", "/" + view.Command, true, "", RowClick( from, view, id ) );
			var addon = SuperuserAddonMark.Of( root.Data, view.Module );
			if ( addon is not null ) SuperuserAddonMark.Icon( row, addon.Workshop );
		}
		if ( labels is not null ) menu.AddChild( new SBPageGuard( root, null, menu, null ) );
	}

	static System.Action RowClick( Sandbox.UI.Panel from, SBViewWire view, string id )
	{
		System.Action click = () => { Open( from, view, view, id, null ); };
		return click;
	}

	public static void Open( Sandbox.UI.Panel from, SBViewWire source, SBViewWire view, string target, Dictionary<string, string> fields )
	{
		var root = SuperuserMenuSections.Root( from );
		if ( root is null || !root.IsOpen || !Current( root.Data, source ) ) return;
		var command = Resolve( root.Data, view );
		if ( command is null ) return;
		var values = new List<string>();
		var arguments = command.Arguments;
		if ( target != "" )
		{
			var surface = source.Kind == "ui.contextAction" ? source.Surface : "players";
			if ( !root.Allowed( surface ) || arguments.Count == 0 ) return;
			if ( arguments[0].Kind == SuperuserArgumentKind.Player && (view.Targets is null || !view.Targets.Contains( target ) || SuperuserLogActions.Online( root.Data, target ) is null) ) return;
			values.Add( target );
		}
		if ( fields is not null )
			for ( int i = values.Count; i < arguments.Count; i++ )
				values.Add( fields.ContainsKey( arguments[i].Name ) ? fields[arguments[i].Name] : "" );
		var preview = arguments.Count == 0 && view.Kind == "ui.button" && view.Arg( "quickPage", -1, "" ) == "true";
		var form = SuperuserCommandForm.Open( root, command, values, null, preview );
		if ( form is not null ) form.AddChild( new SBPageGuard( root, form, null, source ) );
	}
}
