public sealed class SUPerfHud : Sandbox.UI.Panel
{
	public SuperuserMenuRoot Menu;
	public SuperuserHost Host;
	Sandbox.UI.Panel _top;
	Sandbox.UI.Panel _bottom;
	Sandbox.UI.Panel _extra;
	SUPerfChart _chart;
	int _revision = -1;
	bool _held;
	bool _placed;
	float _left;
	float _topAt;
	Vector2 _offset;
	public SUPerfHud()
	{
		StyleSheet.Load( "/Code/UI/Performance/SUPerf.scss" );
		AddClass( "perf-hud ui-card" );
		_top = AddChild<Sandbox.UI.Panel>( "perf-strip" );
		_bottom = AddChild<Sandbox.UI.Panel>( "perf-strip" );
		_chart = AddChild( new SUPerfChart { Mini = true } );
		_extra = AddChild<Sandbox.UI.Panel>( "perf-strip" );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( !Menu.IsOpen || e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		_offset = MousePosition;
		_held = true;
	}
	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( _held )
		{
			SuperuserUiMemory.SetNumber( "performance/hud-x", (int)_left );
			SuperuserUiMemory.SetNumber( "performance/hud-y", (int)_topAt );
		}
		_held = false;
	}

	public override void Tick()
	{
		base.Tick();
		if ( !Host.IsValid() || !Menu.IsValid() || !Host.PerfClient.Hud || !Menu.Data.Has( SuperuserPermissions.PerformanceView ) ) { Delete( true ); return; }
		Style.PointerEvents = Menu.IsOpen ? Sandbox.UI.PointerEvents.All : Sandbox.UI.PointerEvents.None;
		if ( !Menu.IsOpen ) _held = false;
		if ( Box.Rect.Width > 0 && (!_placed || _held) )
		{
			var maxX = MathF.Max( 0, Menu.Box.Rect.Width - Box.Rect.Width ) * ScaleFromScreen;
			var maxY = MathF.Max( 0, Menu.Box.Rect.Height - Box.Rect.Height ) * ScaleFromScreen;
			var at = (Menu.MousePosition - _offset) * ScaleFromScreen;
			_left = (_held ? at.x : SuperuserUiMemory.GetNumber( "performance/hud-x", (int)maxX - 28 )).Clamp( 0, maxX );
			_topAt = (_held ? at.y : SuperuserUiMemory.GetNumber( "performance/hud-y", 28 )).Clamp( 0, maxY );
			Style.Left = Sandbox.UI.Length.Pixels( _left );
			Style.Top = Sandbox.UI.Length.Pixels( _topAt );
			_placed = true;
		}
		var client = Host.PerfClient;
		var snapshot = client.Snapshot;
		// Another tab's page has no chart or gauges until the host learns that the HUD is open.
		if ( snapshot is null || snapshot["custom"] is null || _revision == client.Revision ) return;
		_revision = client.Revision;
		var latest = snapshot["now"];
		var fps = client.Local is null ? "—" : Math.Round( client.Local.At( 0, 1 ) ).ToString();
		_top.DeleteChildren( true );
		_bottom.DeleteChildren( true );
		SUPerfChart.Chip( _top, 0, "Tickrate", SUPerfSection.Value( latest, "ticks" ) );
		SUPerfChart.Chip( _top, 1, "Frame", SUPerfSection.Value( latest, "frameMs" ) + " ms" );
		SUPerfChart.Chip( _top, 0, "FPS", fps );
		SUPerfChart.Chip( _bottom, 6, "Budget", SUPerfSection.Value( snapshot["summary"][0], "budgetMs" ) + " ms" );
		SUPerfChart.Chip( _bottom, 0, "Physics", SUPerfSection.Value( latest, "stepMs" ) + " ms" );
		SUPerfChart.Chip( _bottom, 0, "Awake", SUPerfSection.Value( latest, "awake" ) );
		SUPerfChart.Chip( _bottom, 0, "Entities", SUPerfSection.Value( latest, "entities" ) );
		SUPerfSection.Gauges( snapshot, _extra, false );
		_chart.Plot( snapshot );
	}

	public override void OnDeleted()
	{
		if ( Host.IsValid() && Host.PerfClient.Hud )
		{
			Host.PerfClient.Hud = false;
			Host.PerfClient.Sync( Host );
		}
		base.OnDeleted();
	}
}
