/// <summary>
/// The menu's left rail: one 28px entry per section the admin may see (icon and name in mono capitals), the current
/// one on a lighter tone and full white, a hover lifting the whole entry; an entry whose section is in its own window
/// carries a small window mark (a click brings that window to the front). Below them, the palette's way in.
/// </summary>
public sealed class SuperuserMenuRail : Sandbox.UI.Panel
{
	System.Action<string> _pick;
	Sandbox.UI.Panel _entries;
	List<Sandbox.UI.Panel> _bands = new List<Sandbox.UI.Panel>();
	List<int> _bandStart = new List<int>();
	string _selected = "";

	public SuperuserMenuRail( System.Action<string> pick )
	{
		_pick = pick;
		AddClass( "menu-rail" );
		_entries = AddChild<Sandbox.UI.Panel>( "rail-entries superuser-scroll" );
		if ( SuperuserLocale.IsEnabled() ) AddChild( new SuperuserLocaleSwitcher() );
		var search = AddChild<Sandbox.UI.Panel>( "rail-entry rail-search" );
		SuperuserIcons.Add( search, "search" ).AddClass( "rail-icon" );
		SuperuserText.Clip( search.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Search" ) ) ) ).AddClass( "rail-name" );
		search.AddChild( new Sandbox.UI.Label( "Ctrl+K" ) ).AddClass( "rail-key" );
		System.Action palette = () =>
		{
			var root = SuperuserMenuSections.Root( this );
			if ( root is not null ) root.TogglePalette();
		};
		search.AddEventListener( "onclick", palette );
	}

	/// <summary>Makes an entry for each section, in order.</summary>
	public void Fill( List<SuperuserMenuSlot> slots )
	{
		_entries.DeleteChildren( true );
		_bands.Clear();
		_bandStart.Clear();
		_selected = "";
		var group = "";
		var parent = _entries;
		for ( int i = 0; i < slots.Count; i++ )
		{
			var next = slots[i].Section.RailGroup() ?? "";
			if ( next != group )
			{
				group = next;
				parent = group == "" ? _entries : AddBand( group, i );
			}
			slots[i].RailEntry = AddEntry( parent, slots[i] );
		}
	}

	Sandbox.UI.Panel AddBand( string name, int first )
	{
		var band = _entries.AddChild<Sandbox.UI.Panel>( "rail-band" );
		_bands.Add( band );
		_bandStart.Add( first );
		var key = "rail/" + name;
		band.SetClass( "folded", SuperuserUiMemory.GetFlag( key, false ) );
		var header = band.AddChild<Sandbox.UI.Panel>( "rail-group" );
		SuperuserText.Clip( header.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( name ) ) ) ).AddClass( "rail-caption" );
		SuperuserIcons.Add( header, "chevron-down" ).AddClass( "rail-chevron" );
		System.Action toggle = () =>
		{
			var folded = !band.HasClass( "folded" );
			band.SetClass( "folded", folded );
			SuperuserUiMemory.SetFlag( key, folded );
		};
		header.AddEventListener( "onclick", toggle );
		return band.AddChild<Sandbox.UI.Panel>( "rail-items" );
	}

	Sandbox.UI.Panel AddEntry( Sandbox.UI.Panel parent, SuperuserMenuSlot slot )
	{
		var entry = parent.AddChild<Sandbox.UI.Panel>( "rail-entry hidden" );
		var icon = slot.Section.Icon() ?? "";
		SuperuserIcons.Add( entry, icon != "" ? icon : "frame" ).AddClass( "rail-icon" );
		var title = slot.Id == "modules" ? SuperuserLocale.Text( "All modules" ) : slot.Section.Title() ?? slot.Id;
		SuperuserText.Clip( entry.AddChild( new Sandbox.UI.Label( title ) ) ).AddClass( "rail-name" );
		SuperuserIcons.Add( entry, "window-restore" ).AddClass( "rail-popped" );
		var id = slot.Id;
		System.Action click = () => { Pick( id ); };
		entry.AddEventListener( "onclick", click );
		return entry;
	}

	void Pick( string id )
	{
		var pick = _pick;
		if ( pick is not null ) pick( id );
	}

	/// <summary>Shows which entry is current, which sections may be seen and which are in their own windows.</summary>
	public void Mark( string current, List<SuperuserMenuSlot> slots )
	{
		for ( int i = 0; i < slots.Count; i++ )
		{
			var entry = slots[i].RailEntry;
			if ( entry is null ) continue;
			var popped = slots[i].PoppedOut;
			entry.SetClass( "hidden", !slots[i].Allowed );
			entry.SetClass( "current", !popped && slots[i].Id == current );
			entry.SetClass( "popped", popped );
			entry.Tooltip = popped ? SuperuserLocale.Text( "In its own window: click to bring it to the front" ) : "";
		}
		for ( int band = 0; band < _bands.Count; band++ )
		{
			var from = _bandStart[band];
			var until = band + 1 < _bandStart.Count ? _bandStart[band + 1] : slots.Count;
			var shown = false;
			var selected = false;
			for ( int i = from; i < until; i++ )
			{
				if ( !slots[i].Allowed || slots[i].RailEntry.Parent == _entries ) continue;
				shown = true;
				if ( slots[i].Id == current ) selected = true;
			}
			_bands[band].SetClass( "hidden", !shown );
			_bands[band].SetClass( "selected", selected );
			// Palette navigation can select a page inside a collapsed group.
			if ( selected && current != _selected ) _bands[band].RemoveClass( "folded" );
		}
		_selected = current;
	}
}
