public sealed class SUPerfHud : Sandbox.UI.Panel
{
	public SuperuserMenuRoot Menu;
	public SuperuserHost Host;
	Sandbox.UI.Label _top;
	Sandbox.UI.Label _bottom;
	Sandbox.UI.Label _extra;
	SUPerfChart _chart;
	int _revision = -1;
	bool _held;
	Vector2 _offset;
	public SUPerfHud()
	{
		StyleSheet.Load( "/Code/UI/Performance/SUPerf.scss" );
		AddClass( "perf-hud" );
		_top = AddChild( new Sandbox.UI.Label( "Server performance", "perf-main" ) );
		_bottom = AddChild( new Sandbox.UI.Label( "Waiting for a sample" ) );
		_chart = AddChild( new SUPerfChart { Mini = true } );
		_extra = AddChild( new Sandbox.UI.Label( "" ) );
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
		_held = false;
	}

	public override void Tick()
	{
		base.Tick();
		if ( !Host.IsValid() || !Menu.IsValid() || !Host.PerfClient.Hud || !Menu.Data.Has( SuperuserPermissions.PerformanceView ) ) { Delete( true ); return; }
		Style.PointerEvents = Menu.IsOpen ? Sandbox.UI.PointerEvents.All : Sandbox.UI.PointerEvents.None;
		if ( !Menu.IsOpen ) _held = false;
		if ( _held )
		{
			var at = Menu.MousePosition - _offset;
			Style.Left = Sandbox.UI.Length.Pixels( at.x.Clamp( 0, MathF.Max( 0, Menu.Box.Rect.Width - Box.Rect.Width ) ) * ScaleFromScreen );
			Style.Top = Sandbox.UI.Length.Pixels( at.y.Clamp( 0, MathF.Max( 0, Menu.Box.Rect.Height - Box.Rect.Height ) ) * ScaleFromScreen );
		}
		var client = Host.PerfClient;
		var snapshot = client.Snapshot;
		if ( snapshot is null || _revision == client.Revision ) return;
		_revision = client.Revision;
		var latest = snapshot["now"];
		var fps = client.Local is null ? "—" : Math.Round( client.Local.At( 0, 1 ) ).ToString();
		_top.Text = "Tick " + SUPerfSection.Value( latest, "ticks" ) + "    Frame " + SUPerfSection.Value( latest, "frameMs" ) + " ms    FPS " + fps;
		_bottom.Text = "Phys " + SUPerfSection.Value( latest, "stepMs" ) + " ms    Awake " + latest["awake"] + "    Entities " + latest["entities"];
		_extra.Text = SUPerfSection.Gauges( snapshot, false );
		_extra.SetClass( "perf-hidden", _extra.Text == "" );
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
