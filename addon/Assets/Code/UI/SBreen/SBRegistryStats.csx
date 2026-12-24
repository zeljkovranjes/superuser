public sealed class SBRegistryStats : Sandbox.UI.Panel
{
	SBRegistrySeries _series;
	Sandbox.UI.Label _summary;
	Sandbox.UI.Panel _chart;
	Sandbox.UI.Panel _labels;
	SuperuserButton _period;
	int _first;
	int _day = -1;

	public static void Add( Sandbox.UI.Panel parent, JsonObject result )
	{
		var stats = parent.AddChild<SBRegistryStats>();
		stats.StyleSheet.Load( "/Code/UI/SBreen/SBRegistryStats.scss" );
		stats.AddClass( "sb-stats" );
		stats._series = new SBRegistrySeries( result );
		stats.Build();
	}

	void Metric( string label, string value, string note )
	{
		var row = AddChild<Sandbox.UI.Panel>( "stat-line" );
		SBRegistryRow.Plain( row, "stat-label", label );
		SBRegistryRow.Plain( row, "stat-note", note );
		SBRegistryRow.Plain( row, "stat-value", value );
	}

	void Build()
	{
		var s = _series;
		SuperuserSectionHeader.Add( this, "Audience" );
		Metric( "Unique visitors", s.Visitors.ToString(), "Lifetime" );
		Metric( "Subscribers", s.Subscribers.ToString(), s.UniqueSubscribers + " lifetime unique" );
 		Metric( "Subscriber retention", s.UniqueSubscribers == 0 ? "—" : Math.Round( 100.0 * s.Subscribers / s.UniqueSubscribers ) + "%", "Still subscribed today" );
		Metric( "Favorites", s.Favorites.ToString(), s.UniqueFavorites + " lifetime unique" );
		Metric( "Total ratings", (s.Up + s.Down).ToString(), "" );
		Metric( "Positive ratings", s.Up.ToString(), s.Percentage( true ) );
		Metric( "Negative ratings", s.Down.ToString(), s.Percentage( false ) );
		if ( s.Dates.Count == 0 ) { SuperuserEmptyState.Add( this, "No daily activity yet." ); return; }
		_labels = AddChild<Sandbox.UI.Panel>( "stat-range" );
		SuperuserSectionHeader.Add( _labels, "Daily activity (UTC)" );
		if ( s.Dates.Count > 30 )
		{
			System.Action switchPeriod = () => Draw( _first == 0 ? 30 : 90 );
			_period = SuperuserFilterChip.Add( _labels, "90 days", "", switchPeriod );
		}
		_chart = AddChild<Sandbox.UI.Panel>( "stat-plots" );
		Draw( 30 );
	}

	void Draw( int count )
	{
		var s = _series;
		_first = Math.Max( 0, s.Dates.Count - count );
		_day = -1;
		_chart.DeleteChildren( true );
		if ( _period is not null ) SuperuserFilterChip.SetActive( _period, count == 90 );
		_summary = SBRegistryRow.Plain( _chart, "stat-date", "" );
		Plot( "Cumulative subscribers", "total", s.Cumulative );
		SuperuserSectionHeader.Add( _chart, "Views and ratings over time" );
		Plot( "New visitors", "visits", s.Visits );
		Plot( "Total ratings", "ratings", s.Ratings );
		Plot( "Positive ratings", "positive", s.Positive );
		Plot( "New subscribers", "subscribers", s.New );
 		if ( s.Retained.Count > 0 ) Plot( "Of those, still subscribed", "positive", s.Retained );
		var axis = _chart.AddChild<Sandbox.UI.Panel>( "stat-axis" );
		SBRegistryRow.Plain( axis, "", s.Dates[_first] );
		SBRegistryRow.Plain( axis, "", s.Dates[(_first + s.Dates.Count - 1) / 2] );
		SBRegistryRow.Plain( axis, "", s.Dates[s.Dates.Count - 1] );
		Select( s.Dates.Count - 1 );
	}

	List<Sandbox.UI.Label> _values = new List<Sandbox.UI.Label>();
	List<Sandbox.UI.Panel> _plots = new List<Sandbox.UI.Panel>();

	void Plot( string name, string tone, List<int> values )
	{
		if ( tone == "total" ) { _values.Clear(); _plots.Clear(); }
		var max = 1;
		for ( int i = _first; i < values.Count; i++ ) max = Math.Max( max, values[i] );
		var head = _chart.AddChild<Sandbox.UI.Panel>( "stat-line" );
		SBRegistryRow.Plain( head, "stat-label", name );
		SBRegistryRow.Plain( head, "stat-note", "0 to " + max );
		_values.Add( SBRegistryRow.Plain( head, "stat-value", "" ) );
		var plot = _chart.AddChild<Sandbox.UI.Panel>( "stat-plot" );
		plot.AddClass( tone );
		_plots.Add( plot );
		for ( int i = _first; i < values.Count; i++ )
		{
			var bar = plot.AddChild<Sandbox.UI.Panel>( "stat-bar" );
			bar.Style.Height = Sandbox.UI.Length.Percent( 100f * values[i] / max );
		}
	}

	void Select( int day )
	{
		if ( day == _day ) return;
		var s = _series;
		_summary.Text = s.Dates[day];
		_values[0].Text = s.Cumulative[day].ToString();
		_values[1].Text = s.Visits[day].ToString();
		_values[2].Text = s.Ratings[day].ToString();
		_values[3].Text = s.Positive[day].ToString();
		_values[4].Text = s.New[day].ToString();
 		if ( s.Retained.Count > 0 ) _values[5].Text = s.Retained[day].ToString();
		foreach ( var plot in _plots )
		{
			if ( _day >= _first ) plot.GetChild( _day - _first, false ).RemoveClass( "highlight" );
			plot.GetChild( day - _first, false ).AddClass( "highlight" );
		}
		_day = day;
	}

	protected override void OnMouseMove( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseMove( e );
		if ( _chart is null || !_chart.HasHovered || _chart.Box.Rect.Width <= 0 ) return;
		var ratio = _chart.MousePosition.x / (_chart.Box.Rect.Width * ScaleFromScreen);
		var count = _series.Dates.Count;
		Select( Math.Clamp( _first + (int)(ratio * (count - _first)), _first, count - 1 ) );
	}
}
