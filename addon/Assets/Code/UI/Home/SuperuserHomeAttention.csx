/// <summary>The host already limits problems to this viewer. Keep one urgent action visible and the full queue on demand.</summary>
public sealed class SuperuserHomeAttention
{
	Sandbox.UI.Panel _origin;
	Sandbox.UI.Label _count;
	SuperuserAttentionStrip _strip;
	SuperuserModal _queue;
	SuperuserMenuProblem _first;
	List<SuperuserMenuProblem> _shown = new List<SuperuserMenuProblem>();

	public SuperuserHomeAttention( Sandbox.UI.Panel origin, SuperuserMetricStrip metrics )
	{
		_origin = origin;
		_count = new Sandbox.UI.Label( "0" );
		var cell = metrics.AddMetric( SuperuserLocale.Text( "Needs attention" ), _count );
		System.Action review = Review;
		cell.AddEventListener( "onclick", review );
		System.Action open = OpenFirst;
		_strip = origin.AddChild( new SuperuserAttentionStrip( open ) );
	}

	public void Refresh( SuperuserMenuData data )
	{
		var problems = data.Problems();
		var count = problems.Count;
		_count.Text = count.ToString();
		_count.Parent.SetClass( "attention", count > 0 );
		_count.Parent.SetClass( "interactive", count > 0 );
		_count.Parent.SetClass( "quiet", count == 0 );
		_first = count == 0 ? null : problems[0];
		for ( int i = 1; i < count && _first.Severity != "red"; i++ )
			if ( problems[i].Severity == "red" ) _first = problems[i];
		if ( _first is null )
		{
			_strip.Present( "", "", "", false );
			if ( _queue is not null ) _queue.Close();
			return;
		}
		var label = CanOpen( _first ) ? ( _first.Id == "reports.open" ? "Open reports" : "Open" ) : "Details";
		_strip.Present( SuperuserLocale.Text( _first.Title ), SuperuserLocale.Text( _first.Detail ), SuperuserLocale.Text( label ), _first.Severity == "red" );
		if ( _queue is not null ) Fill( problems );
	}

	string Destination( SuperuserMenuProblem problem ) => problem.Id == "reports.open" ? "reports" : problem.Section;

	bool CanOpen( SuperuserMenuProblem problem )
	{
		var target = Destination( problem );
		return !string.IsNullOrEmpty( target ) && SuperuserMenuSections.Root( _origin ).Allowed( target );
	}

	void OpenFirst()
	{
		if ( _first is null ) return;
		if ( CanOpen( _first ) ) Go( _first );
		else Review();
	}

	void Go( SuperuserMenuProblem problem )
	{
		if ( !CanOpen( problem ) ) return;
		if ( _queue is not null ) _queue.Close();
		SuperuserMenuSections.Go( _origin, Destination( problem ), problem.Id == "reports.open" ? "" : problem.Key );
	}

	void Review()
	{
		if ( _first is null || _queue is not null ) return;
		_queue = SuperuserModal.Open( _origin, "md", SuperuserLocale.Text( "Needs attention" ), "" );
		System.Action closed = () => { _queue = null; _shown.Clear(); };
		_queue.Layer.Closed = closed;
		Fill( SuperuserMenuSections.Data( _origin ).Problems() );
	}

	void Fill( List<SuperuserMenuProblem> problems )
	{
		if ( problems.Count == _shown.Count )
		{
			var same = true;
			for ( int i = 0; i < problems.Count; i++ ) if ( _shown[i] != problems[i] ) { same = false; break; }
			if ( same ) return;
		}
		_queue.Body.DeleteChildren( true );
		_shown.Clear();
		foreach ( var problem in problems )
		{
			_shown.Add( problem );
			var row = _queue.Body.AddChild<Sandbox.UI.Panel>( "home-problem" );
			var words = row.AddChild<Sandbox.UI.Panel>( "home-problem-words" );
			var title = SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( problem.Title ) ) ) );
			title.AddClass( "home-problem-title" );
			title.AddClass( problem.Severity == "red" ? "red" : "amber" );
			if ( !string.IsNullOrEmpty( problem.Detail ) ) words.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( problem.Detail ), "home-problem-detail" ) );
			if ( !CanOpen( problem ) ) continue;
			var item = problem;
			System.Action open = () => { Go( item ); };
			row.AddChild( new SuperuserButton( SuperuserLocale.Text( "Open" ), "secondary", open ) ).AddClass( "home-problem-open" );
		}
	}
}
