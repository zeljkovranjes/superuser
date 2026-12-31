/// <summary>The draft spans tabs, search and pages. Only values changed since the last snapshot go into a save.</summary>
public sealed class SBStatEditor : Sandbox.UI.Panel
{
	const int PageSize = 24;
	SBStatWorkspace _owner;
	SuperuserTextField _filter;
	Sandbox.UI.Panel _navigation;
	Sandbox.UI.Panel _fields;
	SuperuserPager _pager;
	SuperuserButton _invalid;
	List<SBStatInput> _inputs = new List<SBStatInput>();
	List<SBStatMetric> _metrics = new List<SBStatMetric>();
	Dictionary<string, double> _values = new Dictionary<string, double>();
	Dictionary<string, string> _sources = new Dictionary<string, string>();
	Dictionary<string, string> _groups = new Dictionary<string, string>();
	Dictionary<string, SuperuserSegmented> _tabs = new Dictionary<string, SuperuserSegmented>();
	HashSet<string> _errors = new HashSet<string>();
	string _group;
	string _query = "";
	int _across;
	float _width;
	public Dictionary<string, string> Patch { get; private set; } = new Dictionary<string, string>();
	public bool Dirty => Patch.Count > 0;
	public bool Valid => _errors.Count == 0;

	public SBStatEditor( SBStatWorkspace owner, SuperuserMetricStrip strip, SuperuserTextField filter )
	{
		_owner = owner;
		_filter = filter;
		AddClass( "stat-editor" );
		var config = owner.Config;
		foreach ( var label in config.Metrics.Keys ) _metrics.Add( new SBStatMetric( strip, label, config.Metrics[label] ) );
		foreach ( var label in config.Groups.Keys ) _groups[label] = "," + config.Groups[label] + ",";
		_groups[""] = "";
		_navigation = AddChild<Sandbox.UI.Panel>( "stat-navigation" );
		System.Action fix = FindError;
		_invalid = AddChild( new SuperuserButton( SuperuserLocale.Text( "Review invalid values" ), "destructive hidden", fix ) );
		_fields = AddChild<Sandbox.UI.Panel>( "stat-fields superuser-scroll" );
		_fields.CanDragScroll = false;
		_pager = AddChild( new SuperuserPager() );
		System.Action<int> turn = page => { Flush(); Populate( page ); };
		_pager.Changed = turn;
	}

	void Tabs( int across )
	{
		_across = across;
		_tabs.Clear();
		_navigation.DeleteChildren( true );
		SuperuserSegmented row = null;
		foreach ( var group in _groups.Keys )
		{
			if ( _tabs.Count % across == 0 )
			{
				var nav = _navigation.AddChild<Sandbox.UI.Panel>( "ui-nav" );
				row = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
				row.AddClass( "tabs rubber" );
				System.Action<string> pick = Tab;
				row.Changed = pick;
			}
			var label = group == "" ? SuperuserLocale.Text( "All / Custom Properties" ) : group;
			var cell = row.Add( ":" + group, label, "", "" );
			SBRegistryRow.SetPlain( cell.GetChild( 0, false ) as Sandbox.UI.Label, label );
			_tabs[group] = row;
		}
		if ( _group is not null ) _tabs[_group].Set( ":" + _group, false );
	}

	void Tab( string token )
	{
		Flush();
		_filter.Text = "";
		_query = "";
		Activate( token.Substring( 1 ) );
		Populate( 0 );
	}

	void Activate( string group )
	{
		if ( _tabs.Count > 0 )
		{
			if ( _group is not null && _tabs[_group] != _tabs[group] ) _tabs[_group].Set( "", false );
			_tabs[group].Set( ":" + group, false );
		}
		_group = group;
	}

	bool HasGroup( SBStatItem item, string group )
	{
		if ( group == "" ) return true;
		foreach ( var field in item.Fields ) if ( _groups[group].Contains( "," + field.Key + "," ) ) return true;
		return false;
	}

	public void Open( SBStatItem item )
	{
		Patch.Clear();
		_errors.Clear();
		_sources.Clear();
		_values.Clear();
		if ( item is null )
		{
			_query = "";
			_filter.Text = "";
			if ( _group is not null && _tabs.Count > 0 ) _tabs[_group].Set( "", false );
			_group = null;
		}
		else
		{
			foreach ( var field in item.Fields )
			{
				if ( field.Key == "" || _sources.ContainsKey( field.Key ) || field.Kind != "integer" && field.Kind != "number" ) continue;
				_sources[field.Key] = field.Id;
				_values[field.Key] = SuperuserArgumentParser.ReadNumber( _owner.Saved( item, field ) );
			}
			if ( _group is null || !HasGroup( item, _group ) )
				foreach ( var group in _groups.Keys ) if ( HasGroup( item, group ) ) { Activate( group ); break; }
		}
		_invalid.AddClass( "hidden" );
		_owner.DraftChanged( false, true );
		foreach ( var metric in _metrics ) metric.Update( _values );
		Populate( 0 );
	}

	void Populate( int page )
	{
		_inputs.Clear();
		_fields.DeleteChildren( true );
		_fields.ScrollOffset = Vector2.Zero;
		var item = _owner.Selected;
		var query = _query.Trim().ToLowerInvariant();
		var count = 0;
		if ( item is not null )
		{
			foreach ( var field in item.Fields )
			{
				if ( _group != "" && !_groups[_group].Contains( "," + field.Key + "," ) ) continue;
				if ( query != "" && !field.Label.ToLowerInvariant().Contains( query ) && !field.Id.ToLowerInvariant().Contains( query ) && !field.Key.ToLowerInvariant().Contains( query ) ) continue;
				if ( count++ / PageSize == page ) _inputs.Add( new SBStatInput( this, _fields, field, _owner.Saved( item, field ), _group == "" ) );
			}
		}
		_pager.Set( page, (count + PageSize - 1) / PageSize );
		if ( count == 0 ) SuperuserEmptyState.Add( _fields, SuperuserLocale.Text( item is null ? "Nothing here yet" : query == "" ? "No editable stats in this group" : "No matching stats" ) );
	}

	public void Change( SBStatField field, string saved, string value, bool valid )
	{
		var wasDirty = Dirty;
		var wasValid = Valid;
		if ( value == saved ) Patch.Remove( field.Id );
		else Patch[field.Id] = value;
		if ( valid ) _errors.Remove( field.Id );
		else _errors.Add( field.Id );
		if ( wasDirty != Dirty || wasValid != Valid )
		{
			_invalid.SetClass( "hidden", Valid );
			_owner.DraftChanged( Dirty, Valid );
		}
		if ( field.Kind == "number" || field.Kind == "integer" ) Preview( field, valid ? SuperuserArgumentParser.ReadNumber( value ) : double.NaN );
	}

	public void Preview( SBStatField field, double value )
	{
		if ( !_sources.ContainsKey( field.Key ) || _sources[field.Key] != field.Id || _values[field.Key] == value ) return;
		_values[field.Key] = value;
		foreach ( var metric in _metrics ) metric.Update( _values );
	}

	void FindError()
	{
		Flush();
		if ( Valid ) return;
		_filter.Text = "";
		_query = "";
		Activate( "" );
		var fields = _owner.Selected.Fields;
		for ( int i = 0; i < fields.Count; i++ )
			if ( _errors.Contains( fields[i].Id ) ) { Populate( i / PageSize ); break; }
	}

	public void Flush()
	{
		foreach ( var input in _inputs ) input.Flush();
	}

	public override void Tick()
	{
		base.Tick();
		if ( !IsVisible || _owner.Snapshot is null ) return;
		var width = Box.Rect.Width * ScaleFromScreen;
		if ( width > 0f && width != _width )
		{
			_width = width;
			var across = Math.Clamp( (int)(width / 132f), 1, _groups.Count );
			// Balance wrapped rows instead of leaving a single orphan tab.
			var rows = (_groups.Count + across - 1) / across;
			across = (_groups.Count + rows - 1) / rows;
			if ( across != _across ) Tabs( across );
		}
		Flush();
		if ( _filter.Text == _query ) return;
		_query = _filter.Text ?? "";
		if ( _query.Trim() != "" ) Activate( "" );
		Populate( 0 );
	}
}
