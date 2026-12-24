/// <summary>Generic intensity-shaded zone map driven by one host ui.query, which can also fill the numbers around it. Fixed shapes only; zero raw HTML.</summary>
public sealed class SBZoneMap : Sandbox.UI.Panel
{
	const float DetailWidth = 328f;
	SBQueryPace _pace = new SBQueryPace();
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
	Sandbox.UI.Panel _filterBar;
	Sandbox.UI.Panel _numbers;
	Sandbox.UI.Panel _status;
	Sandbox.UI.Panel _strip;
	SuperuserButton _emptyAction;
	string _emptyTab = "";
	bool _answered;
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

		_filterBar = AddChild<Sandbox.UI.Panel>( "zm-filter hidden" );
		_filterLabel = SuperuserText.Clip( _filterBar.AddChild( new Sandbox.UI.Label( "", "zm-filter-pill" ) ) );
		_filterLabel.Tokenize = false;
		System.Action clear = () => { if ( _bind != "" ) _page.SetPanelValue( _bind, "" ); };
		_clearBtn = _filterBar.AddChild( new SuperuserButton( "Show All", "ghost", clear ) );
		_numbers = AddChild<Sandbox.UI.Panel>( "zm-numbers hidden" );
		_status = AddChild<Sandbox.UI.Panel>( "zm-status hidden" );
		_header = AddChild<Sandbox.UI.Panel>( "zm-head hidden" );
		_header.AddChild( new Sandbox.UI.Label( node.Arg( "title", -1, "" ), "zm-title" ) ).Tokenize = false;

		_body = AddChild<Sandbox.UI.Panel>( "zm-body hidden" );
		_canvas = _body.AddChild<Sandbox.UI.Panel>( "zm-canvas zm-" + _shape );
		BuildShape();
		_list = _body.AddChild<Sandbox.UI.Panel>( "zm-list" );
		_strip = AddChild<Sandbox.UI.Panel>( "zm-numbers zm-strip hidden" );

		_empty = SuperuserEmptyState.Add( this, preview ? "Host data is available on the installed page." : node.Arg( "empty", -1, "No data available yet." ) );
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
		var tab = node.Arg( "emptyTab", -1, "" ).Split( ':' );
		if ( !preview && tab.Length == 2 )
		{
			_emptyTab = tab[1];
			System.Action other = OpenTab;
			_emptyAction = SuperuserEmptyState.Action( this, tab[0], other );
			_emptyAction.AddClass( "hidden" );
		}

		if ( _bind != "" )
		{
			System.Action<string, string> watch = ( key, value ) =>
			{
				if ( key != _bind || _filter == (value ?? "") ) return;
				_filter = value ?? "";
				UpdateFilterBar();
				_pace.Hurry( RealTime.Now );
			};
			_page.WatchPanelValue( watch );
		}
	}

	void UpdateFilterBar()
	{
		_filterBar.SetClass( "hidden", _filter == "" );
		if ( _filter == "" ) return;
		var friendly = _page.PanelLabel( _bind );
		_filterLabel.Text = friendly != "" ? "Only " + friendly : (_filter.Contains( ':' ) || _filter.Contains( '/' ) ? "Filtered view" : "Only " + _filter);
	}

	void OpenTab()
	{
		for ( var panel = Parent; panel is not null; panel = panel.Parent )
			if ( panel is SBPageTabs tabs ) { tabs.SelectTab( _emptyTab ); return; }
	}

	static string Read( JsonObject item, string key ) => item[key]?.GetValue<string>() ?? "";

	static void Metric( SuperuserMetricStrip strip, string title, string text, string tip )
	{
		var value = new Sandbox.UI.Label( text );
		value.Tokenize = false;
		var cell = strip.AddMetric( title, value );
		cell.Tooltip = tip == "" ? title + ": " + text : tip;
		cell.TooltipClass = "superuser-tooltip";
	}

	// Items with a tone are status lines, the others are numbers. Metrics follow below the map.
	bool ShowNumbers( JsonObject reply )
	{
		_numbers.DeleteChildren( true );
		_status.DeleteChildren( true );
		_strip.DeleteChildren( true );
		SuperuserMetricStrip strip = null;
		if ( reply["rows"] is JsonArray items )
			foreach ( var entry in items )
			{
				if ( entry is not JsonObject item ) continue;
				var tone = Read( item, "tone" );
				if ( tone == "" )
				{
					strip ??= _numbers.AddChild( new SuperuserMetricStrip() );
					Metric( strip, Read( item, "label" ), Read( item, "badge" ), Read( item, "detail" ) );
					continue;
				}
				var line = _status.AddChild<Sandbox.UI.Panel>( "zm-status-line" );
				SuperuserStatusBadge.Add( line, Read( item, "label" ), SBPageActions.Tone( tone ) );
				line.AddChild( new Sandbox.UI.Label( Read( item, "detail" ), "zm-status-text" ) ).Tokenize = false;
			}
		SuperuserMetricStrip below = null;
		foreach ( var pair in Json.Deserialize<Dictionary<string, string>>( reply["metrics"].ToJsonString() ) )
		{
			below ??= _strip.AddChild( new SuperuserMetricStrip() );
			Metric( below, pair.Key, pair.Value, "" );
		}
		_numbers.SetClass( "hidden", strip is null );
		_status.SetClass( "hidden", _status.ChildrenCount == 0 );
		_strip.SetClass( "hidden", below is null );
		return strip is not null || below is not null || _status.ChildrenCount > 0;
	}

	void ShowEmpty( string text, bool settled )
	{
		_header.AddClass( "hidden" );
		_body.AddClass( "hidden" );
		_numbers.AddClass( "hidden" );
		_status.AddClass( "hidden" );
		_strip.AddClass( "hidden" );
		_empty.Loading( false );
		_empty.Text = text;
		_empty.RemoveClass( "hidden" );
		_emptyAction?.SetClass( "hidden", !settled || _filter != "" );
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
		var error = reply["error"]?.GetValue<string>() ?? "";
		var snapshot = error == "" ? reply.ToJsonString() : null;
		var changed = snapshot != _snapshot;
		_pace.Answered( changed || error != "" );
		if ( !Current() ) return;
		if ( error != "" )
		{
			// A busy moment is no reason to take away data that is already there.
			if ( error == SBHub.Throttled && _snapshot is not null ) return;
			_snapshot = null;
			ShowEmpty( error, false );
			return;
		}
		if ( !changed ) return;
		_snapshot = snapshot;

		var first = !_answered;
		_answered = true;
		var zones = reply["zones"] as JsonArray;
		var hasZones = zones is not null && zones.Count > 0;
		if ( !ShowNumbers( reply ) && !hasZones )
		{
			ShowEmpty( _node.Arg( "empty", -1, "No data available yet." ), true );
			if ( first && _emptyTab != "" ) OpenTab();
			return;
		}
		_empty.Loading( false );
		_empty.AddClass( "hidden" );
		_emptyAction?.AddClass( "hidden" );
		_body.SetClass( "hidden", !hasZones );
		_header.SetClass( "hidden", !hasZones || _node.Arg( "title", -1, "" ) == "" );
		if ( !hasZones ) return;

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
			var tip = Read( z, "tip" );
			var color = HeatColor( intensity );

			if ( _regions.TryGetValue( id, out var region ) )
			{
				region.Style.BackgroundColor = color;
				region.Tooltip = (detail == "" ? label : label + " — " + detail) + (tip == "" ? "" : ". " + tip);
				region.TooltipClass = "superuser-tooltip";
				if ( id == "other" && intensity > 0f ) region.RemoveClass( "hidden" );
			}

			var row = _list.AddChild<Sandbox.UI.Panel>( "zm-row" );
			row.Tooltip = tip;
			row.TooltipClass = "superuser-tooltip";
			row.SetClass( "quiet", intensity <= 0f );
			SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( label, "zm-label" ) ) ).Tokenize = false;
			var bar = row.AddChild<Sandbox.UI.Panel>( "zm-bar" );
			var fill = bar.AddChild<Sandbox.UI.Panel>( "zm-bar-fill" );
			fill.Style.Width = Sandbox.UI.Length.Percent( Math.Clamp( intensity * 100f, 0f, 100f ) );
			fill.Style.BackgroundColor = color;
			var share = intensity > 0f && intensity < 0.005f ? "<1%" : MathF.Round( intensity * 100f ) + "%";
			row.AddChild( new Sandbox.UI.Label( share, "zm-share" ) ).Tokenize = false;
			row.AddChild( new Sandbox.UI.Label( detail, "zm-detail" ) ).Tokenize = false;
		}
	}

	public override void Tick()
	{
		base.Tick();
		// The lines never wrap: in a narrow window the detail column goes first, then the bar gets shorter.
		if ( IsVisible ) _list.SetClass( "tight", _list.Box.Rect.Width * ScaleFromScreen < DetailWidth );
		if ( _preview || !IsVisible || !_pace.Due( RealTime.Now ) || !Current() ) return;
		var hub = SBHub.Find();
		if ( hub is null ) return;
		_pace.Sent( RealTime.Now );
		var subject = (_page.Target ?? "") + (_filter == "" ? "" : "\u001f" + _filter);
		System.Action<JsonObject> done = Receive;
		hub.Records.RequestSnapshot( hub, _node.Module, _key, done, subject );
	}
}
