/// <summary>Resolve only published templates and the layouts reachable by their first-level routes.</summary>
public sealed class SBPublicDemand
{
	readonly SBProgram _program;
	readonly SBDesignSession _session;
	readonly List<SBGuiPlan> _plans = new List<SBGuiPlan>();
	readonly Dictionary<string, SBDesign> _links;
	readonly SBDesign _active;
	readonly Dictionary<int, SBPublicKeys> _byMask = new Dictionary<int, SBPublicKeys>();
	int _index;
	SBGuiRun _caller;
	public int Generation;
	public bool Ready => _index == _plans.Count;
	public bool Dynamic;
	public int Surfaces;

	public SBPublicDemand( SBProgram program, int generation, SBDesign active, Dictionary<string, SBDesign> links )
	{
		_program = program;
		Generation = generation;
		_links = links;
		var caps = program.Capabilities;
		var templates = program.Gui.Templates;
		// A workbench's gui.value reads private preview state, not the public roster.
		Dynamic = templates is null || caps.Contains( "local.value" );
		if ( !Dynamic && (caps.Contains( "gui.value" ) || caps.Contains( "gui.format" )) )
			foreach ( var surface in program.Gui.Surfaces.Values )
				if ( surface.Layer == "nameplate" && !templates.Contains( surface.Id ) ) Dynamic = true;
		if ( Dynamic ) return;
		if ( program.Gui.Designs is not null ) _session = new SBDesignSession( program.Gui.Designs );
		_active = active ?? _session?.Active;
		foreach ( var surface in program.Gui.Surfaces.Values )
			if ( templates.Contains( surface.Id ) ) Add( surface, _active );
	}

	void Add( SBGuiSurface surface, SBDesign design )
	{
		foreach ( var plan in _plans ) if ( plan.Surface == surface && plan.Design == design ) return;
		_plans.Add( new SBGuiPlan { Surface = surface, Design = design } );
		Surfaces |= surface.Bit;
	}

	public bool Build( long deadline )
	{
		if ( Ready ) return true;
		var plan = _plans[_index];
		try
		{
			_caller ??= new SBGuiRun( _program, plan.Surface, new SBGuiState(), null ) { Designs = _session };
			if ( !plan.Build( _caller, deadline ) ) return false;
		}
		catch ( Exception error ) { plan.Error = SBChatText.Clean( error.Message, 220 ); }
		_caller = null;
		_index++;
		if ( plan.Error is null && plan.Design == _active && _session is not null )
			foreach ( var route in plan.Routes )
			{
				if ( _links is not null && _links.ContainsKey( route.Design ) ) Add( plan.Surface, _links[route.Design] );
				else if ( _program.Gui.Designs.Presets.ContainsKey( route.Design ) ) Add( plan.Surface, _program.Gui.Designs.Presets[route.Design] );
			}
		return Ready;
	}

	public SBPublicKeys For( int mask )
	{
		mask &= Surfaces;
		if ( _byMask.ContainsKey( mask ) ) return _byMask[mask];
		var keys = new SBPublicKeys();
		if ( Dynamic ) keys.All();
		else foreach ( var plan in _plans )
		{
			if ( plan.Error is not null || (mask & plan.Surface.Bit) == 0 ) continue;
			foreach ( var name in plan.Keys ) keys.Add( name );
			var follow = plan.Follow;
			if ( follow is null || follow.Spectating || plan.Surface.Layer != "nameplate" ) keys.Far = float.MaxValue;
			else keys.Far = Math.Max( keys.Far, follow.Far + Math.Abs( follow.X ) + Math.Abs( follow.Y ) + Math.Abs( follow.Z ) + 256f );
		}
		// Distinct surface masks can expose exactly the same slots.
		foreach ( var prior in _byMask.Values )
			if ( prior.Far == keys.Far && prior.Names.SetEquals( keys.Names ) ) { keys = prior; break; }
		_byMask[mask] = keys;
		return keys;
	}
}
