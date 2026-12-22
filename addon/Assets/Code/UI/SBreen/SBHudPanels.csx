/// <summary>Only game-owned, passive UI underneath a scene ScreenPanel. No access to the engine root,
/// user preferences, menu layers, or admin components. Match new panels twice per second.</summary>
public sealed class SBHudPanels
{
	SBHub _hub;
	HashSet<string> _areas = new HashSet<string>();
	HashSet<string> _requested = new HashSet<string>();
	HashSet<string> _found = new HashSet<string>();
	HashSet<string> _warned = new HashSet<string>();
	List<SBHudLease> _leases = new List<SBHudLease>();
	HashSet<Sandbox.UI.Panel> _masked = new HashSet<Sandbox.UI.Panel>();
	Sandbox.UI.Panel _outline;
	double _until;
	double _next;
	double _grace;
	int _budget;
	int _plates;

	public void Frame( SBHub hub, SuperuserGameAdapter adapter )
	{
		_hub = hub;
		if ( _outline is not null && RealTime.NowDouble >= _until ) ClearHighlight();
		_requested.Clear();
		if ( !hub.Gui.Suspended ) hub.Gui.Replacements( _requested );
		if ( _requested.Count == 0 && _areas.Count == 0 ) return;
		var changed = !_areas.SetEquals( _requested );
		if ( changed || RealTime.NowDouble >= _next )
		{
			_next = RealTime.NowDouble + 0.5;
			if ( changed ) { _grace = RealTime.NowDouble + 2.0; _warned.Clear(); }
			var prior = _areas;
			_areas = _requested;
			_requested = prior;
			_found.Clear();
			for ( int i = _leases.Count - 1; i >= 0; i-- )
			{
				var lease = _leases[i];
				if ( _areas.Contains( lease.Area ) && lease.Target.IsValid() && !lease.Target.IsDeleting && (lease.Native || Match( lease.Target, lease.Area ) && Safe( lease.Target )) )
				{
					_found.Add( lease.Area );
					continue;
				}
				lease.Release();
				_masked.Remove( lease.Target );
				if ( lease.Area == "nameplates" ) _plates--;
				_leases.RemoveAt( i );
			}
			if ( _areas.Count == 0 ) return;
			Inspect( hub.Scene, adapter, null, null );
			foreach ( var area in _areas )
			{
				// There may be no remote players, and thus no native nameplate component to mask.
				if ( _found.Contains( area ) || area == "chat" || area == "nameplates" ) continue;
				if ( adapter.IsValid() && (area == "vitals" || area == "ammo" || area == "inventory" || area == "hints") ) continue;
				Missing( area );
			}
		}
		foreach ( var lease in _leases ) lease.Apply();
	}

	public void Missing( string area )
	{
		if ( RealTime.NowDouble < _grace || !_areas.Contains( area ) || !_warned.Add( area ) ) return;
		var module = _hub.Gui.ReplacementOwner( area );
		if ( string.IsNullOrEmpty( module ) ) return;
		Log.Warning( "sBreen " + module + ": HUD panel not found or not safe to replace in this game: " + area );
		_hub.Menus.Ask( module + ":" + area, -3, Guid.Empty, null );
	}

	// Diagnostics carry no client-provided text. Report only known, currently granted declarations.
	SBWindowLimit _reports = new SBWindowLimit( 8, 10 );
	public void Report( SuperuserHostState state, Connection caller, string declaration )
	{
		var at = declaration.IndexOf( ':' );
		if ( at <= 0 || at > 48 || !state.SpendRequest( caller ) || !_reports.Allow( RealTime.NowDouble ) ) return;
		var id = declaration.Substring( 0, at );
		var area = declaration.Substring( at + 1 );
		foreach ( var script in state.Modules.Scripts.Active )
		{
			if ( script.Program.Id != id || script.Gui is null || !script.Gui.Allowed( caller ) || !script.Program.Gui.Replaces.Contains( area ) ) continue;
			state.Modules.Scripts.Print( id, "A client reported: HUD panel not found or not safe to replace in this game: " + area );
			return;
		}
	}

	static bool Match( Sandbox.UI.Panel panel, string area )
	{
		if ( !area.StartsWith( "panel:" ) ) return false;
		var token = area.Substring( 6 );
		return panel.ElementName == token.ToLowerInvariant() || panel.HasClass( token );
	}

	static bool Restricted( Sandbox.UI.Panel panel ) => panel.HasFocus || panel.HasMouseCapture || panel.HasActive || panel is Sandbox.UI.Popup
		|| panel is Sandbox.UI.TextEntry || panel is Sandbox.UI.Button || SBHudSelector.Sensitive( panel.ElementName ) || SBHudSelector.Sensitive( panel.Classes );

	static bool Safe( Sandbox.UI.Panel panel )
	{
		if ( Restricted( panel ) || panel.ComputedStyle.PointerEvents == PointerEvents.All ) return false;
		var seen = 0;
		foreach ( var child in panel.Descendants ) if ( ++seen > 96 || Restricted( child ) || child.ComputedStyle.PointerEvents == PointerEvents.All ) return false;
		return true;
	}

	public void Inspect( Scene scene, SuperuserGameAdapter adapter, SBMenuInventory inventory, string highlight )
	{
		_budget = 1536;
		var count = 0;
		foreach ( var component in scene.GetAllComponents<PanelComponent>() )
		{
			if ( ++count > 256 || _budget <= 0 || highlight is not null && _outline is not null ) break;
			var root = component.Panel;
			if ( !component.Active || !root.IsValid() || root.IsDeleting || root.ElementName is null || SBHudSelector.Sensitive( root.ElementName )
				|| component.GameObject.Name.StartsWith( "Superuser" ) || (component.GameObject.Flags & GameObjectFlags.Hidden) != (GameObjectFlags)0
				|| component.Components.GetInAncestorsOrSelf<ScreenPanel>() is null && (!adapter.IsValid() || adapter.ScriptHudArea( root.ElementName ) == "") ) continue;
			Visit( root, adapter, inventory, highlight, 0 );
		}
	}

	void Visit( Sandbox.UI.Panel panel, SuperuserGameAdapter adapter, SBMenuInventory inventory, string highlight, int depth )
	{
		if ( --_budget < 0 || depth > 10 || panel.IsDeleting || panel.ElementName is null ) return;
		var native = adapter.IsValid() ? adapter.ScriptHudArea( panel.ElementName ) : "";
		if ( native == "" && Restricted( panel ) ) return;
		if ( inventory is not null )
		{
			if ( native != "" ) inventory.Add( native );
			else if ( panel.IsVisible && Safe( panel ) )
			{
				if ( SBHudSelector.Token( panel.ElementName ) ) inventory.Add( "panel:" + panel.ElementName );
				if ( !string.IsNullOrEmpty( panel.Classes ) ) foreach ( var cls in panel.Classes.Split( ' ' ) ) if ( SBHudSelector.Token( cls ) ) inventory.Add( "panel:" + cls );
			}
		}
		else if ( highlight is not null )
		{
			if ( highlight == native || Match( panel, highlight ) && Safe( panel ) ) { Mark( panel ); return; }
		}
		else foreach ( var area in _areas )
		{
			if ( area != native && (!Match( panel, area ) || !Safe( panel )) ) continue;
			_found.Add( area );
			Lease( panel, area, area == native );
			return;
		}
		foreach ( var child in panel.Children )
		{
			if ( _budget <= 0 || highlight is not null && _outline is not null ) return;
			Visit( child, adapter, inventory, highlight, depth + 1 );
		}
	}

	void Lease( Sandbox.UI.Panel panel, string area, bool native )
	{
		if ( area == "nameplates" ? _plates >= SuperuserArgumentParser.MaximumOnlinePlayers : _leases.Count - _plates >= 128 ) return;
		if ( !_masked.Add( panel ) ) return;
		if ( area == "nameplates" ) _plates++;
		var lease = new SBHudLease { Target = panel, Area = area, Native = native };
		_leases.Add( lease );
		lease.Apply();
	}

	public void LeaseNameplate( Sandbox.UI.Panel panel )
	{
		if ( _areas.Contains( "nameplates" ) && panel.IsValid() && !panel.IsDeleting ) Lease( panel, "nameplates", true );
	}

	void Mark( Sandbox.UI.Panel panel )
	{
		_outline = panel.AddChild( new Sandbox.UI.Panel() );
		_outline.Style.Position = PositionMode.Absolute;
		_outline.Style.PointerEvents = PointerEvents.None;
		_outline.Style.Width = Length.Percent( 100 );
		_outline.Style.Height = Length.Percent( 100 );
		_outline.Style.Set( "border", "3px solid #39e5ad" );
		_outline.Style.Set( "background-color", "#39e5ad33" );
		_until = RealTime.NowDouble + 2.0;
	}

	public bool Highlight( Scene scene, string name )
	{
		ClearHighlight();
		if ( string.IsNullOrEmpty( name ) ) return false;
		Inspect( scene, SuperuserHost.Find( scene )?.Adapter, null, name );
		return _outline is not null;
	}

	void ClearHighlight()
	{
		if ( _outline.IsValid() ) _outline.Delete( true );
		_outline = null;
	}

	public void Clear()
	{
		ClearHighlight();
		foreach ( var lease in _leases ) lease.Release();
		_leases.Clear();
		_masked.Clear();
		_plates = 0;
		_areas.Clear();
		_warned.Clear();
	}
}
