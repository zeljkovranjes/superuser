/// <summary>Direct links into the menu's existing editors and module pages. No independent queries or commands.</summary>
public sealed class SuperuserHomeUtilities : Sandbox.UI.Panel
{
	const int Preview = 8;
	Sandbox.UI.Panel _quick;
	Sandbox.UI.Panel _grid;
	Sandbox.UI.Panel _modules;
	Sandbox.UI.Panel _badges;
	SuperuserButton _more;
	Dictionary<string, SuperuserButton> _actions = new Dictionary<string, SuperuserButton>();
	Dictionary<string, SuperuserMenuSlot> _tabs = new Dictionary<string, SuperuserMenuSlot>();
	List<SuperuserModuleLink> _links = new List<SuperuserModuleLink>();
	int _version = -1;
	int _total;
	bool _expanded;

	public SuperuserHomeUtilities()
	{
		AddClass( "home-utilities" );
		_quick = AddChild<Sandbox.UI.Panel>( "home-utility-group" );
		SuperuserSectionHeader.Add( _quick, SuperuserLocale.Text( "Quick actions" ) );
		_grid = _quick.AddChild<Sandbox.UI.Panel>( "home-action-grid" );
		_modules = AddChild<Sandbox.UI.Panel>( "home-utility-group" );
		var heading = SuperuserSectionHeader.Add( _modules, SuperuserLocale.Text( "Modules" ) );
		System.Action toggle = Toggle;
		_more = heading.AddChild( new SuperuserButton( "", "ghost", toggle ) );
		_more.AddClass( "home-modules-more" );
		_badges = _modules.AddChild<Sandbox.UI.Panel>( "home-module-links" );
	}

	public void Refresh( SuperuserMenuData data )
	{
		if ( _version == data.Version() ) return;
		var root = SuperuserMenuSections.Root( this );
		if ( root is null ) return;
		_version = data.Version();
		// The root refreshes slot permissions before updating sections. Recheck the live grant on press too.
		var commands = Slot( root, "commands" );
		var server = Slot( root, "server" );
		Quick( data, data.Has( SuperuserPermissions.ScriptMap ) ? server : null, "", "Change map", "globe" );
		Quick( data, data.Has( SuperuserPermissions.ServerAnnounce ) ? server : null, "", "Announce", "wireless" );
		Quick( data, Slot( root, "players" ), "", "Players", "person" );
		Quick( data, Slot( root, "reports" ), "", "Reports", "flag" );
		Quick( data, commands, "cleanup", "Cleanup", "delete" );
		_quick.SetClass( "hidden", _actions.Count == 0 );
		ShowModules( root, data );
		SetClass( "hidden", _actions.Count == 0 && _total == 0 );
	}

	static SuperuserMenuSlot Slot( SuperuserMenuRoot root, string id )
	{
		foreach ( var slot in root.Slots )
			if ( slot.Id == id && slot.Allowed && !slot.Broken ) return slot;
		return null;
	}

	// The commands page itself is open to all staff; the host sends only this viewer's permitted forms.
	static bool MayOpen( SuperuserMenuData data, string command )
	{
		if ( command == "" ) return true;
		if ( data.CommandInfo( command ).Module != "playercommands" ) return false;
		var owner = SuperuserModulesRules.Find( data, "playercommands" );
		if ( owner is null || !owner.Running ) return false;
		var commands = data.Commands();
		for ( int i = 0; i < commands.Count && i < SuperuserDispatcher.MaximumCommands; i++ )
			if ( commands[i].Name == command ) return data.Has( commands[i].Permission );
		return false;
	}

	void Quick( SuperuserMenuData data, SuperuserMenuSlot slot, string command, string caption, string icon )
	{
		var shown = _actions.ContainsKey( caption );
		var allowed = slot is not null && MayOpen( data, command );
		if ( shown == allowed ) return;
		if ( !allowed )
		{
			_actions[caption].Delete( true );
			_actions.Remove( caption );
			return;
		}
		System.Action open = () =>
		{
			var root = SuperuserMenuSections.Root( this );
			if ( root is null || !slot.Allowed || slot.Broken ) return;
			if ( !SuperuserMenuDiscovery.Allowed( slot, root.Data ) || !MayOpen( root.Data, command ) ) return;
			root.Go( slot.Id, command );
			// Go with no key keeps an open profile. The Players shortcut should always reveal the list.
			if ( slot.Id == "players" ) SuperuserMenuDiscovery.Open( slot, "" );
		};
		var text = SuperuserLocale.Text( caption );
		var button = _grid.AddChild( new SuperuserButton( text, "ghost", open ) );
		button.Tooltip = text;
		button.LeadingIcon( icon );
		_actions[caption] = button;
	}

	void Toggle()
	{
		_expanded = !_expanded;
		_version = -1;
		Refresh( SuperuserMenuSections.Data( this ) );
	}

	void ShowModules( SuperuserMenuRoot root, SuperuserMenuData data )
	{
		// Match the rail: prefer a running module's own allowed section, otherwise require Modules access.
		_tabs.Clear();
		foreach ( var slot in root.Slots )
		{
			if ( !slot.Allowed || slot.Broken ) continue;
			var id = slot.Section.Module();
			if ( !string.IsNullOrEmpty( id ) && !_tabs.ContainsKey( id ) ) _tabs[id] = slot;
		}
		var details = Slot( root, "modules" );
		var modules = data.Modules();
		var count = 0;
		if ( details is not null )
		{
			count = Group( modules, details, "failed", count );
			count = Group( modules, details, "off", count );
		}
		count = Group( modules, details, "running", count );
		var shown = _expanded ? count : Math.Min( count, Preview );
		for ( int i = _links.Count - 1; i >= shown; i-- )
		{
			_links[i].Button.Delete( true );
			_links.RemoveAt( i );
		}
		if ( count <= Preview ) _expanded = false;
		_more.SetClass( "hidden", count <= Preview );
		if ( count > Preview && (count != _total || _more.HasClass( "expanded" ) != _expanded) )
		{
			_more.SetClass( "expanded", _expanded );
			_more.Text = _expanded ? SuperuserLocale.Text( "Show less" ) : SuperuserLocale.Format( "and {0} more", (count - Preview).ToString(), null, null );
		}
		_total = count;
		_modules.SetClass( "hidden", count == 0 );
	}

	// Count only reachable destinations, and allocate badges only for the visible part of the snapshot.
	int Group( List<SuperuserMenuModule> modules, SuperuserMenuSlot details, string state, int count )
	{
		for ( int i = 0; i < modules.Count && i < SuperuserModulesRules.MostModules; i++ )
		{
			var module = modules[i];
			if ( SuperuserModulesRules.State( module ) != state ) continue;
			var destination = module.Running && _tabs.ContainsKey( module.Id ) ? _tabs[module.Id] : details;
			if ( destination is null ) continue;
			if ( _expanded || count < Preview )
			{
				if ( count == _links.Count ) _links.Add( new SuperuserModuleLink( _badges ) );
				_links[count].Show( module, destination );
			}
			count++;
		}
		return count;
	}
}
