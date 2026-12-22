/// <summary>One cache per authorized program. Discard old plans together, never mix link revisions.</summary>
public sealed class SBGuiTemplates
{
	readonly SBProgram _program;
	readonly SBDesignSession _session;
	readonly bool _wait;
	readonly List<SBGuiPlan> _plans = new List<SBGuiPlan>();
	int _publication;
	double _last = -1;
	public int Builds, Slices;
	public int Version => _session?.Published ?? 0;
	public bool Waiting => _wait && Version < 0;

	public SBGuiTemplates( SBProgram program, SBDesignSession session, bool wait = false )
	{
		_program = program;
		_session = session;
		_wait = wait;
	}

	public bool Has( string surface ) => _program.Gui.Templates.Contains( surface );

	public SBFollowOptions Uniform( SBGuiSurface surface )
	{
		if ( _publication != Version ) return null;
		for ( int i = 0; i < _plans.Count; i++ )
		{
			var plan = _plans[i];
			if ( plan.Surface == surface && plan.Design == _session?.Active && plan.Ready && plan.Routes.Count == 0 ) return plan.Follow;
		}
		return null;
	}

	public SBGuiPlan Resolve( SBGuiRun run, SBDesign design, double now )
	{
		if ( _publication != Version )
		{
			_publication = Version;
			_plans.Clear();
		}
		SBGuiPlan plan = null;
		for ( int i = 0; i < _plans.Count; i++ )
		{
			var candidate = _plans[i];
			if ( candidate.Design == design && candidate.Surface == run.Surface ) { plan = candidate; break; }
		}
		if ( plan is null )
		{
			plan = new SBGuiPlan { Surface = run.Surface, Design = design };
			_plans.Add( plan );
		}
		if ( plan.Ready || plan.Error is not null ) return plan;
		// The other visible subjects reuse this build; they must not each spend another slice this frame.
		if ( _last == now ) return null;
		_last = now;
		Slices++;
		try
		{
			if ( !plan.Build( run, DateTime.UtcNow.Ticks + 9000L ) ) return null;
		}
		catch ( Exception error )
		{
			// Discard the partial tree. A broken link must not break the default or the editor.
			plan.Error = SBChatText.Clean( error.Message, 220 );
			return plan;
		}
		Builds++;
		return plan;
	}
}
