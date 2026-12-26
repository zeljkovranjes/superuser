/// <summary>The table's own focus target. Text fields keep their native cursor and clipboard behavior.</summary>
public sealed class SuperuserLogsList : Sandbox.UI.Panel
{
	SuperuserLogsSection _logs;

	public SuperuserLogsList( SuperuserLogsSection logs )
	{
		_logs = logs;
		AcceptsFocus = true;
		AddClass( "logs-tables" );
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		Focus();
	}

	public override string GetClipboardValue( bool cut ) => _logs.Clipboard();

	// A focused list otherwise consumes the first Escape just to lose focus.
	protected override void OnEscape( Sandbox.UI.PanelEvent e )
	{
		e.StopPropagation();
		SuperuserEscape.Take();
		SuperuserMenuSections.Root( this ).Back();
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		if ( HasFocus && _logs.Key( e.Button.ToLowerInvariant(), e.HasCtrl ) )
		{
			e.StopPropagation = true;
			return;
		}
		base.OnButtonTyped( e );
	}
}

/// <summary>Player columns can trade space with Details, never with the time, action or outcome.</summary>
public sealed class SuperuserLogsGrip : Sandbox.UI.Panel
{
	SuperuserTable _table;
	int _left;
	float _start;
	float _a;
	float _b;
	float _last;
	bool _dragging;

	public SuperuserLogsGrip( SuperuserTable table, int column )
	{
		_table = table;
		_left = column;
		AcceptsFocus = true;
		AddClass( "logs-grip" );
		AddChild<Sandbox.UI.Panel>( "grip-line" );
		Tooltip = SuperuserLocale.Text( "Drag to resize. Double-click to reset." );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		Focus();
		_start = Mouse.Position.x;
		_a = _table.HeaderCell( _left ).Box.Rect.Width * ScaleFromScreen;
		_b = _table.HeaderCell( SuperuserLogsRows.DetailsColumn ).Box.Rect.Width * ScaleFromScreen;
		_last = 0f;
		_dragging = true;
		AddClass( "dragging" );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !_dragging ) return;
		if ( !HasFocus ) { Stop(); return; }
		Resize( (Mouse.Position.x - _start) * ScaleFromScreen );
	}

	void Resize( float delta )
	{
		var left = MathF.Min( _a, _left == SuperuserLogsRows.ActorColumn ? 150f : 100f ) - _a;
		var right = _b - MathF.Min( _b, 160f );
		var shift = Math.Clamp( MathF.Round( delta ), left, right );
		if ( _last == shift ) return;
		_last = shift;
		Width( _table, _left, _a + shift );
	}

	public static void Width( SuperuserTable table, int index, float pixels )
	{
		Size( table.HeaderCell( index ), pixels );
		foreach ( var child in table.ScrollBody.Children )
			if ( child is SuperuserTableRowView ) Size( child.GetChild( index, false ), pixels );
	}

	static void Size( Sandbox.UI.Panel cell, float pixels )
	{
		if ( pixels <= 0f ) cell.Style.FlexBasis = null;
		else cell.Style.FlexBasis = Sandbox.UI.Length.Pixels( pixels );
	}

	void Stop()
	{
		_dragging = false;
		RemoveClass( "dragging" );
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( !_dragging || e.MouseButton != MouseButtons.Left ) return;
		Resize( (Mouse.Position.x - _start) * ScaleFromScreen );
		Stop();
		e.StopPropagation();
	}

	protected override void OnDoubleClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnDoubleClick( e );
		Stop();
		Width( _table, SuperuserLogsRows.ActorColumn, 0f );
		Width( _table, SuperuserLogsRows.TargetColumn, 0f );
		e.StopPropagation();
	}
}
