/// <summary>Generic intensity-shaded zone map driven by a host ui.query. Fixed shapes only; zero raw HTML.</summary>
public sealed class SBZoneMap : Sandbox.UI.Panel
{
	const float MinRefresh = 1.0f;
	const float PollInterval = 2.0f;
	SBPage _page;
	SBViewWire _source;
	SBViewWire _node;
	bool _preview;
	string _key = "";
	string _shape = "figure";
	string _bind = "";
	string _filter = "";
	SuperuserMenuRoot _root;
	Sandbox.UI.Panel _header;
	Sandbox.UI.Label _filterLabel;
	SuperuserButton _clearBtn;
	Sandbox.UI.Panel _body;
	Sandbox.UI.Panel _canvas;
	Sandbox.UI.Panel _list;
	SuperuserStatusMark _empty;
	Dictionary<string, Sandbox.UI.Panel> _regions = new Dictionary<string, Sandbox.UI.Panel>();
	bool _pending;
	float _nextRefresh;
	float _lastRequest;
	string _snapshot;

	public void Build( SBPage page, SBViewWire source, SBViewWire node, bool preview )
	{
		_page = page;
		_source = source;
		_node = node;
		_preview = preview;
		_key = node.Arg( "key", 0, "" );
		_shape = node.Arg( "shape", 1, "figure" );
		_bind = node.Arg( "bind", -1, "" );
		StyleSheet.Load( "/Code/UI/SBreen/SBZoneMap.scss" );
		AddClass( "sb-zone-map sb-stack" );

		var title = node.Arg( "title", -1, "" );
		_header = AddChild<Sandbox.UI.Panel>( "zm-head" );
		if ( title != "" ) _header.AddChild( new Sandbox.UI.Label( title, "zm-title" ) ).Tokenize = false;
		var filterBar = _header.AddChild<Sandbox.UI.Panel>( "zm-filter hidden" );
		_filterLabel = filterBar.AddChild( new Sandbox.UI.Label( "", "zm-filter-pill" ) );
		_filterLabel.Tokenize = false;
		System.Action clear = () => { if ( _bind != "" ) _page.SetPanelValue( _bind, "" ); };
		_clearBtn = filterBar.AddChild( new SuperuserButton( "Show All", "ghost", clear ) );
		if ( title == "" && _bind == "" ) _header.AddClass( "hidden" );

		_body = AddChild<Sandbox.UI.Panel>( "zm-body hidden" );
		_canvas = _body.AddChild<Sandbox.UI.Panel>( "zm-canvas zm-" + _shape );
		BuildShape();
		_list = _body.AddChild<Sandbox.UI.Panel>( "zm-list" );

		_empty = EmptyState.Add( this, preview ? "Host data is available on the installed page." : node.Arg( "empty", -1, "No data available yet." ) );
		var icon = node.Arg( "emptyIcon", -1, "" );
		if ( SuperuserIcons.Glyph( icon ) != "" )
		{
			var glyph = SuperuserIcons.Add( _empty, icon );
			glyph.AddClass( "zm-empty-icon" );
			_empty.SetChildIndex( glyph, 0 );
		}
		else if ( icon != "" && SBParser.IsId( icon ) )
		{
			var glyph = _empty.AddChild( new Sandbox.UI.Label( icon, "zm-empty-icon zm-material-icon" ) );
			glyph.Tokenize = false;
			_empty.SetChildIndex( glyph, 0 );
		}
		var hint = node.Arg( "emptyHint", -1, "" );
		if ( hint != "" ) _empty.AddChild( new Sandbox.UI.Label( hint, "zm-empty-hint" ) ).Tokenize = false;
		_empty.Loading( !preview );

		if ( _bind != "" )
		{
			System.Action<string, string> watch = ( key, value ) =>
			{
				if ( key != _bind || _filter == (value ?? "") ) return;
				_filter = value ?? "";
				UpdateFilterBar();
				_nextRefresh = Math.Max( _lastRequest + MinRefresh, RealTime.Now );
			};
			_page.WatchPanelValue( watch );
		}
	}

	void UpdateFilterBar()
	{
		var bar = _filterLabel?.Parent;
		if ( bar is null ) return;
		bar.SetClass( "hidden", _filter == "" );
		if ( _filter != "" )
		{
			var friendly = _bind != "" ? _page.PanelLabel( _bind ) : "";
			_filterLabel.Text = friendly != "" ? "Filter: " + friendly : (_filter.Contains( ':' ) || _filter.Contains( '/' ) ? "Filtered view" : "Filter: " + _filter);
		}
		_header.SetClass( "hidden", _node.Arg( "title", -1, "" ) == "" && _filter == "" );
	}

	void BuildShape()
	{
		_regions.Clear();
		if ( _shape == "figure" )
		{
			var fig = _canvas.AddChild<Sandbox.UI.Panel>( "zm-figure" );
			AddRegion( fig, "head", "zm-part zm-head-part" );
			AddRegion( fig, "neck", "zm-part zm-neck-part" );
			var upper = fig.AddChild<Sandbox.UI.Panel>( "zm-upper" );
			AddRegion( upper, "left_arm", "zm-part zm-arm-part zm-left-arm" );
			var torso = upper.AddChild<Sandbox.UI.Panel>( "zm-torso" );
			AddRegion( torso, "chest", "zm-part zm-chest-part" );
			AddRegion( torso, "stomach", "zm-part zm-stomach-part" );
			AddRegion( upper, "right_arm", "zm-part zm-arm-part zm-right-arm" );
			var legs = fig.AddChild<Sandbox.UI.Panel>( "zm-legs" );
			AddRegion( legs, "left_leg", "zm-part zm-leg-part" );
			AddRegion( legs, "right_leg", "zm-part zm-leg-part" );
			var other = AddRegion( fig, "other", "zm-part zm-other-part hidden" );
			other.AddChild( new Sandbox.UI.Label( "Other", "zm-other-label" ) ).Tokenize = false;
			return;
		}
		if ( _shape == "radial" )
		{
			var outer = AddRegion( _canvas, "outer", "zm-part zm-ring zm-ring-outer" );
			var mid = AddRegion( outer, "middle", "zm-part zm-ring zm-ring-mid" );
			AddRegion( mid, "center", "zm-part zm-ring zm-ring-center" );
			return;
		}
		var grid = _canvas.AddChild<Sandbox.UI.Panel>( "zm-grid" );
		for ( int i = 0; i < 9; i++ ) AddRegion( grid, "cell_" + i, "zm-part zm-cell" );
	}

	Sandbox.UI.Panel AddRegion( Sandbox.UI.Panel parent, string id, string classes )
	{
		var panel = parent.AddChild<Sandbox.UI.Panel>( classes );
		_regions[id] = panel;
		return panel;
	}

	static Color HeatColor( float t )
	{
		t = Math.Clamp( t, 0f, 1f );
		// Cool dark recessed -> subtle amber -> vibrant red, aligned with _tokens.scss.
		var low = new Color( 0.145f, 0.155f, 0.180f, 0.92f );
		var mid = new Color( 0.880f, 0.620f, 0.190f, 0.94f );
		var high = new Color( 0.880f, 0.250f, 0.270f, 0.96f );
		if ( t <= 0.001f ) return low;
		if ( t < 0.45f ) return Color.Lerp( low, mid, t / 0.45f );
		return Color.Lerp( mid, high, (t - 0.45f) / 0.55f );
	}

	bool Current()
	{
		if ( !IsValid || IsDeleting || Parent is null || _preview ) return false;
		_root ??= SuperuserMenuSections.Root( this );
		return _root is not null && _root.IsOpen && _root.Data.Has( _node.Arg( "perm", -1, "" ) ) && SBPageActions.Current( _root.Data, _source );
	}

	void Receive( JsonObject reply )
	{
		_pending = false;
		if ( !Current() ) return;
		var error = reply["error"]?.GetValue<string>() ?? "";
		if ( error != "" )
		{
			_body.AddClass( "hidden" );
			_empty.Loading( false );
			_empty.Text = error;
			_empty.RemoveClass( "hidden" );
			return;
		}
		var snapshot = reply.ToJsonString();
		if ( snapshot == _snapshot ) return;
		_snapshot = snapshot;

		var zones = reply["zones"] as JsonArray;
		var hasData = zones is not null && zones.Count > 0;
		_body.SetClass( "hidden", !hasData );
		_empty.Loading( false );
		_empty.SetClass( "hidden", hasData );
		if ( !hasData )
		{
			_empty.Text = _node.Arg( "empty", -1, "No data available yet." );
			return;
		}

		// Reset all regions to baseline cool dark before painting received zones.
		foreach ( var pair in _regions )
		{
			pair.Value.Style.BackgroundColor = HeatColor( 0f );
			pair.Value.Tooltip = pair.Key;
			if ( pair.Key == "other" ) pair.Value.AddClass( "hidden" );
		}
		_list.DeleteChildren( true );
		foreach ( var entry in zones )
		{
			if ( entry is not JsonObject z ) continue;
			var id = z["id"]?.GetValue<string>() ?? "";
			var label = z["label"]?.GetValue<string>() ?? id;
			var intensity = (float)Math.Clamp( z["intensity"]?.GetValue<double>() ?? 0.0, 0.0, 1.0 );
			var detail = z["detail"]?.GetValue<string>() ?? "";
			var color = HeatColor( intensity );

			if ( _regions.TryGetValue( id, out var region ) )
			{
				region.Style.BackgroundColor = color;
				region.Tooltip = detail == "" ? label : label + " — " + detail;
				if ( id == "other" && intensity > 0.001f ) region.RemoveClass( "hidden" );
			}

			var row = _list.AddChild<Sandbox.UI.Panel>( "zm-row" );
			var swatch = row.AddChild<Sandbox.UI.Panel>( "zm-swatch" );
			swatch.Style.BackgroundColor = color;
			var name = row.AddChild( new Sandbox.UI.Label( label, "zm-label" ) );
			name.Tokenize = false;
			var bar = row.AddChild<Sandbox.UI.Panel>( "zm-bar" );
			var fill = bar.AddChild<Sandbox.UI.Panel>( "zm-bar-fill" );
			fill.Style.Width = Sandbox.UI.Length.Percent( Math.Clamp( intensity * 100f, 0f, 100f ) );
			fill.Style.BackgroundColor = color;
			var value = row.AddChild( new Sandbox.UI.Label( detail, "zm-detail" ) );
			value.Tokenize = false;
		}
	}

	public override void Tick()
	{
		base.Tick();
		if ( _preview || !IsVisible || _pending || RealTime.Now < _nextRefresh ) return;
		_nextRefresh = RealTime.Now + PollInterval;
		if ( !Current() ) return;
		var hub = SBHub.Find();
		if ( hub is null ) return;
		_pending = true;
		_lastRequest = RealTime.Now;
		var subject = (_page.Target ?? "") + (_filter == "" ? "" : "\u001f" + _filter);
		System.Action<JsonObject> done = Receive;
		hub.Records.RequestSnapshot( hub, _node.Module, _key, done, subject );
	}
}
