/// <summary>
/// The "commands" list (<see cref="SuperuserMenuQuery.List"/>) answered from the catalog a feed already holds
/// (<see cref="SuperuserMenuData.Commands"/>: only what this player may run), so no feed asks the host for it:
/// Superuser's own first, then each module's under its title (modules in title order, commands in catalog order),
/// matched on name, aliases and description (any case). Items are <see cref="SuperuserCommandDescriptor"/>s.
/// </summary>
public static class SuperuserMenuCommandPages
{
	/// <summary>The list's name.</summary>
	public const string List = "commands";

	// The host's catalog is the authority. Also honour an access update that arrived before the new catalog.
	public static bool Allowed( SuperuserMenuData data, SuperuserCommandDescriptor command )
	{
		return data.IsAdmin() && (data.Has( command.Permission ) || data.CommandInfo( command.Name ).Open);
	}

	/// <summary>Feeds: fills <paramref name="page"/> (items, counts, state) for its query; the caller calls <see cref="SuperuserMenuData.Answered"/>.</summary>
	public static void Fill( SuperuserMenuData data, SuperuserMenuPage page )
	{
		if ( data is null || page is null ) return;
		var matches = Ordered( data, page.Query.Search );
		var size = SuperuserMenuPage.PageSize;
		page.Count = matches.Count;
		page.Pages = SuperuserTableView.PageCount( matches.Count, size );
		page.Items.Clear();
		var first = Math.Min( page.Query.Page, page.Pages - 1 ) * size;
		for ( int i = first; i < matches.Count && i < first + size; i++ ) page.Items.Add( matches[i] );
		page.State = "ok";
		page.Problem = "";
	}

	/// <summary>Cache once per catalog rather than copying the alias list for each keypress.</summary>
	public static string SearchText( SuperuserCommandDescriptor command )
	{
		return (command.Name + "\n" + string.Join( "\n", command.Aliases ) + "\n" + command.Description).ToLowerInvariant();
	}

	/// <summary>The title of the group <paramref name="command"/> is listed under ("Superuser" for Superuser's own).</summary>
	public static string GroupTitle( SuperuserMenuData data, string command )
	{
		var module = data.CommandInfo( command ).Module ?? "";
		if ( module == "" ) return "Superuser";
		var modules = data.Modules();
		for ( int i = 0; i < modules.Count; i++ )
			if ( modules[i].Id == module ) return SuperuserAddonMark.Named( modules[i], modules[i].Title != "" ? modules[i].Title : module );
		return module;
	}

	// The directory applies its client-side pins, history and category filters before the table paginates.
	public static List<SuperuserCommandDescriptor> Ordered( SuperuserMenuData data, string search )
	{
		var query = (search ?? "").Trim().ToLowerInvariant();
		var commands = data.Commands();
		var groups = Groups( data );
		var matches = new List<SuperuserCommandDescriptor>();
		for ( int g = 0; g < groups.Count; g++ )
		{
			for ( int i = 0; i < commands.Count && i < SuperuserDispatcher.MaximumCommands; i++ )
			{
				var command = commands[i];
				if ( (data.CommandInfo( command.Name ).Module ?? "") != groups[g] ) continue;
				if ( !Allowed( data, command ) || (query != "" && !SearchText( command ).Contains( query )) ) continue;
				matches.Add( command );
			}
		}
		return matches;
	}

	// The module ids that own a command: "" (Superuser) first, then by title
	static List<string> Groups( SuperuserMenuData data )
	{
		var groups = new List<string>();
		var titles = new List<string>();
		var commands = data.Commands();
		for ( int i = 0; i < commands.Count && i < SuperuserDispatcher.MaximumCommands; i++ )
		{
			var module = data.CommandInfo( commands[i].Name ).Module ?? "";
			if ( groups.Contains( module ) ) continue;
			groups.Add( module );
			titles.Add( module == "" ? "" : GroupTitle( data, commands[i].Name ) );
		}
		// Insertion sort by title ("" first): a handful of modules, no recursion
		for ( int i = 1; i < groups.Count; i++ )
		{
			for ( int j = i; j > 0 && string.CompareOrdinal( titles[j - 1], titles[j] ) > 0; j-- )
			{
				var group = groups[j];
				groups[j] = groups[j - 1];
				groups[j - 1] = group;
				var title = titles[j];
				titles[j] = titles[j - 1];
				titles[j - 1] = title;
			}
		}
		return groups;
	}
}
