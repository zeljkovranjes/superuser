/// <summary>Read-only module facts, contributions and links into the menu's authorized sections.</summary>
public static class SuperuserModulesParts
{
	public static SuperuserButton Link( Sandbox.UI.Panel parent, string text, string icon, System.Action click )
	{
		var link = parent.AddChild( new SuperuserButton( text, "ghost module-link", click ) );
		link.GetChild( 0, false ).AddClass( "no-clip-tip" );
		if ( icon != "" ) SuperuserIcons.Add( link, icon );
		return link;
	}

	static Sandbox.UI.Panel Part( Sandbox.UI.Panel parent, string title )
	{
		var part = parent.AddChild<Sandbox.UI.Panel>( "modules-part" );
		SuperuserSectionHeader.Add( part, SuperuserLocale.Text( title ) );
		return part;
	}

	static void Status( Sandbox.UI.Panel parent, SuperuserMenuModule module )
	{
		if ( module is null )
		{
			SuperuserStatusBadge.Add( parent, SuperuserLocale.Text( "Not installed" ), "error" );
			return;
		}
		var state = SuperuserModulesRules.State( module ) == "failed" ? SuperuserLocale.Text( "Failed" ) : SuperuserModulesRules.StateWords( module );
		SuperuserStatusBadge.Add( parent, state, SuperuserModulesRules.Tone( module ) );
	}

	public static void Overview( Sandbox.UI.Panel parent, SuperuserMenuModule module, SuperuserMenuPage page )
	{
		var heading = SuperuserSectionHeader.Add( parent, SuperuserLocale.Text( "Overview" ) );
		Status( heading, module );
		var description = module.Description != "" ? module.Description : "The author has not provided a description.";
		if ( module.External )
		{
			parent.AddChild( new Sandbox.UI.Label( SuperuserAddonMark.Explain( module.Workshop ), "module-external" ) );
			if ( module.Notice != "" ) parent.AddChild( new Sandbox.UI.Label( module.Notice, "module-external module-external-notice" ) );
		}
		parent.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( description ), "module-purpose" ) );
		var facts = parent.AddChild<Sandbox.UI.Panel>( "module-facts" );
		facts.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Author" ), "module-key" ) );
		var author = module.Author == "" ? SuperuserLocale.Text( "Unknown" ) : module.Author;
		SuperuserText.Clip( facts.AddChild( new Sandbox.UI.Label( author, "module-author no-clip-tip" ) ) );
		Package( facts, module );
		Problems( parent, module, page );
		Asks( parent, module );
		if ( module.Running ) Actions( parent, module.Id );
		if ( page.State == "pending" ) SuperuserEmptyState.Add( parent, "" ).Loading( true );
	}

	static void Package( Sandbox.UI.Panel facts, SuperuserMenuModule module )
	{
		if ( module.External )
		{
			Workshop( facts, module );
			return;
		}
		var known = !string.IsNullOrWhiteSpace( module.Package );
		var value = known ? module.Package : module.Id;
		var title = SuperuserLocale.Text( module.Source == "registry" ? "Registry version" : "Module ID" );
		var row = facts.AddChild<Sandbox.UI.Panel>( "module-package" );
		row.AddChild( new Sandbox.UI.Label( title, "module-key" ) );
		System.Action copy = () => { SuperuserPlayerMenu.Copy( row, title, value ); };
		Link( row, value, "copy", copy ).AddClass( "module-copy" );
	}

	// Updates come from the Workshop, so there is nothing of the registry here: only what it is and where it lives
	static void Workshop( Sandbox.UI.Panel facts, SuperuserMenuModule module )
	{
		var row = facts.AddChild<Sandbox.UI.Panel>( "module-package" );
		if ( module.Workshop == "" )
		{
			row.AddChild( new Sandbox.UI.Label( SuperuserAddonMark.Package( "" ), "module-key" ) );
			return;
		}
		var title = SuperuserLocale.Text( "Workshop ID" );
		row.AddChild( new Sandbox.UI.Label( title, "module-key" ) );
		System.Action copy = () => { SuperuserPlayerMenu.Copy( row, title, module.Workshop ); };
		Link( row, module.Workshop, "copy", copy ).AddClass( "module-copy" );
		System.Action page = () => SuperuserAddonMark.OpenPage( module.Workshop );
		Link( row, SuperuserLocale.Text( "Workshop page" ), "chevron-right", page );
	}

	static void Asks( Sandbox.UI.Panel parent, SuperuserMenuModule module )
	{
		if ( module.External && module.Declared == "" ) parent.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( SuperuserAddonMark.Undeclared ), "module-external" ) );
		if ( !module.External || module.Declared == "" || module.Running && SuperuserAddonRules.Powers( module.Id, module.Declared ).Count == 0 ) return;
		var part = Part( parent, "Permissions it asks for" );
		foreach ( var power in SuperuserAddonRules.Powers( module.Id, module.Declared ) ) part.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( power ), "module-external" ) );
		// While it runs, its own are listed as what it added
		foreach ( var key in SuperuserAddonRules.List( module.Declared ) )
			if ( !module.Running || !key.StartsWith( module.Id + "." ) ) SuperuserText.Clip( part.AddChild( new Sandbox.UI.Label( SuperuserAddonRules.Words( key ), "module-permission no-clip-tip" ) ) );
	}

	static void Problems( Sandbox.UI.Panel parent, SuperuserMenuModule module, SuperuserMenuPage page )
	{
		var failed = page.State == "failed";
		if ( module.Problem == "" && module.Errors.Count == 0 && !failed ) return;
		var note = !module.Enabled && module.Problem == "" && !failed;
		var box = parent.AddChild<Sandbox.UI.Panel>( "module-problems" );
		box.SetClass( "danger", !note );
		SuperuserSectionHeader.Add( box, SuperuserLocale.Text( note ? "Status" : "Error details" ) );
		if ( module.Problem != "" ) box.AddChild( new Sandbox.UI.Label( module.Problem, "module-error" ) );
		for ( int i = 0; i < module.Errors.Count && i < 16; i++ )
			if ( module.Errors[i] != module.Problem ) box.AddChild( new Sandbox.UI.Label( module.Errors[i], "module-error" ) );
		if ( failed ) box.AddChild( new Sandbox.UI.Label( page.Problem, "module-error" ) );
	}

	static void Actions( Sandbox.UI.Panel parent, string moduleId )
	{
		var root = SuperuserMenuSections.Root( parent );
		Sandbox.UI.Panel actions = null;
		foreach ( var slot in root.Slots )
		{
			if ( !slot.Allowed || slot.Broken || slot.Section.Module() != moduleId ) continue;
			if ( actions is null ) actions = parent.AddChild<Sandbox.UI.Panel>( "module-actions" );
			var title = SuperuserLocale.Format( "Open {0}", slot.Section.Title(), null, null );
			Open( actions, title, slot.Id, "" );
		}
	}

	static void Open( Sandbox.UI.Panel parent, string title, string section, string key )
	{
		System.Action go = () => { SuperuserMenuSections.Go( parent, section, key ); };
		Link( parent, title, "chevron-right", go );
	}

	static void Named( Sandbox.UI.Panel part, SuperuserMenuModule module, string id )
	{
		var row = part.AddChild<Sandbox.UI.Panel>( "module-dependency" );
		var name = module is null || module.Title == "" ? id : module.Title;
		SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( name, "no-clip-tip" ) ) );
		Status( row, module );
	}

	public static void Needs( Sandbox.UI.Panel parent, SuperuserMenuData data, SuperuserMenuModule module )
	{
		if ( module.Requires.Count > 0 )
		{
			var part = Part( parent, "Needs" );
			foreach ( var id in module.Requires ) Named( part, SuperuserModulesRules.Find( data, id ), id );
		}
		var dependents = SuperuserModulesRules.Dependents( data, module.Id, false );
		if ( dependents.Count == 0 ) return;
		var needed = Part( parent, "Needed by" );
		foreach ( var dependent in dependents ) Named( needed, dependent, dependent.Id );
	}

	/// <summary>The module page names every contribution. Only the permitted command registry supplies syntax and links.</summary>
	public static void Added( Sandbox.UI.Panel parent, SuperuserMenuData data, SuperuserMenuModule module, Dictionary<string, SuperuserCommandDescriptor> commands )
	{
		if ( module.Commands.Count > 0 )
		{
			foreach ( var command in data.Commands() )
				if ( data.CommandInfo( command.Name ).Module == module.Id && SuperuserMenuCommandPages.Allowed( data, command ) ) commands[command.Name] = command;
			var part = Part( parent, "Added commands" );
			var canOpen = SuperuserMenuSections.Root( parent ).Allowed( "commands" );
			foreach ( var name in module.Commands )
			{
				var row = part.AddChild<Sandbox.UI.Panel>( "module-signature" );
				if ( !canOpen || !commands.ContainsKey( name ) )
				{
					SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( name, "module-command no-clip-tip" ) ) );
					continue;
				}
				Command( row, module.Id, commands[name] );
			}
		}
		if ( module.Permissions.Count == 0 ) return;
		var permissions = Part( parent, "Added permissions" );
		foreach ( var key in module.Permissions )
			SuperuserText.Clip( permissions.AddChild( new Sandbox.UI.Label( key, "module-permission no-clip-tip" ) ) );
	}

	static void Command( Sandbox.UI.Panel row, string id, SuperuserCommandDescriptor command )
	{
		System.Action go = () =>
		{
			var root = SuperuserMenuSections.Root( row );
			if ( root is null || !root.Allowed( "commands" ) ) return;
			var data = root.Data;
			var module = SuperuserModulesRules.Find( data, id );
			if ( module is null || !module.Running || data.CommandInfo( command.Name ).Module != id ) return;
			// The Commands deep link opens its form without submitting, even for zero-argument commands.
			if ( data.Commands().Contains( command ) && SuperuserMenuCommandPages.Allowed( data, command ) ) root.Go( "commands", command.Name );
		};
		Link( row, command.Name, "chevron-right", go ).AddClass( "module-command" );
		foreach ( var argument in command.Arguments ) SuperuserCommandsSection.Argument( row, argument );
	}

	public static void Docs( Sandbox.UI.Panel parent, SuperuserMenuModule module )
	{
		var guide = SuperuserMenuSections.Root( parent ).Allowed( "docs" );
		if ( !guide && module.Website == "" ) return;
		var part = Part( parent, "Documentation" );
		if ( guide ) Open( part, SuperuserLocale.Text( "Read its guide" ), "docs", module.Id );
		if ( module.Website != "" ) part.AddChild( new Sandbox.UI.Label( module.Website, "module-website" ) );
	}
}
