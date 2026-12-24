/// <summary>
/// The complete native menu catalog. Installed scripts supply data for SBPageSection, never panel types or feeds.
/// </summary>
public static class SuperuserMenuDiscovery
{
	public static List<SuperuserMenuSlot> Sections( int most )
	{
		var sections = new List<SuperuserMenuSection>
		{
			new SuperuserHomeSection(), new SuperuserPlayersSection(), new SuperuserReportsSection(),
			new SuperuserBansSection(), new SuperuserCommandsSection(), new SuperuserSettingsSection(),
			new SuperuserRanksSection(), new SuperuserLogsSection(), new SuperuserStorageSection(),
			new SUPerfSection(), new SuperuserModulesSection(), new SUServerSection(), new SUNetSection()
		};
		var slots = new List<SuperuserMenuSlot>();
		foreach ( var section in sections )
		{
			if ( slots.Count >= most ) break;
			slots.Add( new SuperuserMenuSlot( section, section.Id(), section.Order() ) );
		}
		slots.Sort( ( a, b ) => Compare( a, b ) );
		return slots;
	}

	static int Compare( SuperuserMenuSlot a, SuperuserMenuSlot b )
	{
		if ( a.Order != b.Order ) return a.Order < b.Order ? -1 : 1;
		return string.CompareOrdinal( a.Id, b.Id );
	}

	public static SuperuserMenuFeed Feed() => new SuperuserMenuHostFeed();

	/// <summary>Whether the admin may see the section now: its permission, and its module running.</summary>
	public static bool Allowed( SuperuserMenuSlot slot, SuperuserMenuData data )
	{
		try
		{
			// Another server's menu: only the sections on the list, and before its answer arrives all of them, waiting
			if ( data.Remote is not null && !SUNetRemoteRules.Section( slot.Id ) ) return false;
			if ( data.Remote is not null && !data.IsAdmin() ) return true;
			if ( !HasAny( data, slot.Section.Permission() ?? "" ) ) return false;
			var module = slot.Section.Module() ?? "";
			if ( module == "" ) return true;
			var modules = data.Modules();
			for ( int i = 0; i < modules.Count; i++ )
				if ( modules[i].Id == module ) return modules[i].Running;
			return false;
		}
		catch ( System.Exception e )
		{
			Cut( slot, e );
			return false;
		}
	}

	// Match the host's whole permission list, including the last player actions.
	static bool HasAny( SuperuserMenuData data, string permission )
	{
		if ( !data.IsAdmin() ) return false;
		if ( permission == "" ) return true;
		var keys = permission.Split( '|' );
		foreach ( var key in keys )
		{
			var name = key.Trim();
			if ( name != "" && data.Has( name ) ) return true;
		}
		return false;
	}

	/// <summary>Builds the section's panel the first time; false when it is broken.</summary>
	public static bool Ensure( SuperuserMenuSlot slot )
	{
		if ( slot.Broken ) return slot.Body is not null;
		if ( slot.Body is not null ) return true;
		var body = new Sandbox.UI.Panel();
		body.AddClass( "menu-section" );
		body.AddClass( "section-" + slot.Id );
		slot.Body = body;
		try
		{
			slot.Section.Build( body );
			return true;
		}
		catch ( System.Exception e )
		{
			Cut( slot, e );
			return false;
		}
	}

	/// <summary>Tells the section "shown", "hidden" or "update".</summary>
	public static void Call( SuperuserMenuSlot slot, string what )
	{
		if ( slot.Broken ) return;
		try
		{
			if ( what == "update" ) slot.Section.Update();
			else if ( what == "shown" ) slot.Section.Shown();
			else slot.Section.Hidden();
		}
		catch ( System.Exception e )
		{
			Cut( slot, e );
		}
	}

	/// <summary>Dispatch to a running module without selecting, mounting or reparenting its section.</summary>
	public static void OpenOverlay( Sandbox.UI.Panel from, string id, string key )
	{
		var root = SuperuserMenuSections.Root( from );
		if ( root is null || string.IsNullOrEmpty( key ) ) return;
		foreach ( var slot in root.Slots )
		{
			if ( slot.Id != id ) continue;
			if ( slot.Broken || !slot.Allowed || !Allowed( slot, root.Data ) ) return;
			var open = slot.Section.Overlay;
			if ( open is null ) return;
			try
			{
				open( from, key );
			}
			catch ( System.Exception e )
			{
				Cut( slot, e );
			}
			return;
		}
	}

	public static void Open( SuperuserMenuSlot slot, string key )
	{
		if ( slot.Broken ) return;
		try
		{
			slot.Section.Open( key );
		}
		catch ( System.Exception e )
		{
			Cut( slot, e );
		}
	}

	public static bool Back( SuperuserMenuSlot slot )
	{
		if ( slot.Broken ) return false;
		try
		{
			return slot.Section.Back();
		}
		catch ( System.Exception e )
		{
			Cut( slot, e );
			return false;
		}
	}

	// A section that threw stops: its panel says so plainly, the rest of the menu goes on
	static void Cut( SuperuserMenuSlot slot, System.Exception e )
	{
		slot.Broken = true;
		if ( slot.Section is SBPageSection page ) page.Hidden();
		Log.Error( "Superuser menu: section '" + slot.Id + "' failed and was stopped: " + e.Message );
		var body = slot.Body;
		if ( body is null || !body.IsValid() ) return;
		body.DeleteChildren( true );
		var state = body.AddChild<Sandbox.UI.Panel>( "menu-state" );
		state.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "This section stopped working" ) ) ).AddClass( "menu-state-title" );
		state.AddChild( new Sandbox.UI.Label( "It hit an error (" + e.Message + "). The rest of the menu works; the console has the details." ) ).AddClass( "menu-state-text" );
	}
}
