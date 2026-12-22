/// <summary>One destination, shared by the sidebar, tool browser and Ctrl+K. Detail-only modules live under Modules.</summary>
public sealed class SuperuserMenuTool
{
	public SuperuserMenuSlot Slot { get; private set; }
	public string Id { get; private set; }
	public string Title { get; private set; }
	public string Icon { get; private set; }
	public string Group { get; private set; }
	public string Module { get; private set; }
	public bool Detail { get; private set; }
	public bool Favorite { get; private set; }
	public Sandbox.UI.Panel Entry { get; set; }
	public int Rank { get; set; }
	public int Order { get; set; }
	public int Recent { get; set; } = -1;
	string _name;
	string _alias;
	int _alerts;
	Sandbox.UI.Label _counter;
	bool _external;

	public SuperuserMenuTool( SuperuserMenuSlot slot, SuperuserMenuModule package )
	{
		Slot = slot;
		Detail = package is not null;
		Module = Detail ? package.Id : slot.Section.Module() ?? "";
		Id = Detail ? "module:" + Module : slot.Id;
		Title = Detail ? package.Title : slot.Section.Title();
		if ( string.IsNullOrEmpty( Title ) ) Title = Detail ? Module : slot.Id;
		_name = Title.ToLowerInvariant();
		_alias = Id == "modules" ? SuperuserLocale.Text( "Manage modules" ).ToLowerInvariant() : _name;
		Icon = Detail ? "module" : slot.Section.Icon() ?? "";
		if ( Icon == "" ) Icon = "frame";
		Group = Detail ? "Modules" : Id == "modules" ? "Server" : slot.Section.RailGroup() ?? "";
		Favorite = SuperuserUiMemory.GetFlag( "rail/favorite/" + Id, false );
	}

	// Count only current, permission-filtered notices addressed to this destination, not historical flags.
	public void ShowAlerts( Dictionary<string, int> notices )
	{
		if ( Entry is null ) return;
		var count = Slot.Allowed && notices.ContainsKey( Id ) ? notices[Id] : 0;
		if ( count == _alerts ) return;
		_alerts = count;
		if ( _counter is null ) _counter = Entry.AddChild( new Sandbox.UI.Label( "", "rail-count" ) );
		_counter.SetClass( "hidden", count == 0 );
		_counter.Text = count > 0 ? count.ToString() : "";
	}

	/// <summary>Marks a page of an external addon. The page can be listed before the menu has heard which modules are external.</summary>
	public void ShowSource( SuperuserMenuData data )
	{
		if ( Entry is null || _external ) return;
		var module = SuperuserAddonMark.Of( data, Module );
		if ( module is null ) return;
		_external = true;
		foreach ( var child in Entry.Children.ToList() ) if ( child.HasClass( "rail-ext" ) ) child.Delete( true );
		SuperuserAddonMark.Icon( Entry, module.Workshop );
	}

	public void ToggleFavorite()
	{
		Favorite = !Favorite;
		SuperuserUiMemory.SetFlag( "rail/favorite/" + Id, Favorite );
	}

	// Lower is better. A section may have a different title, section id and package id.
	public int Match( string query )
	{
		if ( query == "" ) return 0;
		if ( _name == query || _alias == query || Slot.Id == query && !Detail || Module == query ) return 0;
		if ( _name.StartsWith( query ) || _alias.StartsWith( query ) || !Detail && Slot.Id.StartsWith( query ) || Module.StartsWith( query ) ) return 1;
		if ( _name.Contains( query ) || _alias.Contains( query ) || !Detail && Slot.Id.Contains( query ) || Module.Contains( query ) ) return 2;
		return -1;
	}

	public string Hint()
	{
		if ( Slot.PoppedOut ) return SuperuserLocale.Text( "In its own window: click to bring it to the front" );
		return SuperuserLocale.Text( Module != "" ? "Module" : Group != "" ? Group : "Section" );
	}
}
