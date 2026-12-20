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

/// <summary>Each divider trades space between neighbours. Details takes spare width as the window resizes.</summary>
public sealed class SuperuserLogsGrip : Sandbox.UI.Panel
{
	SuperuserTable _table;
	int _left;
	int _right;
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

	public override bool WantsDrag => true;

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		Focus();
		_start = Mouse.Position.x;
		_a = _table.HeaderCell( _left ).Box.Rect.Width * ScaleFromScreen;
		_right = _left + 1;
		while ( _right < SuperuserLogsRows.OutcomeColumn && !_table.HeaderCell( _right ).IsVisible ) _right++;
		_b = _table.HeaderCell( _right ).Box.Rect.Width * ScaleFromScreen;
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

	static float Minimum( int column ) => column == 0 || column == SuperuserLogsRows.OutcomeColumn ? 74f : column == SuperuserLogsRows.TargetColumn ? 70f : 58f;

	void Resize( float delta )
	{
		var left = MathF.Min( _a, Minimum( _left ) ) - _a;
		var right = _b - MathF.Min( _b, Minimum( _right ) );
		var shift = Math.Clamp( MathF.Round( delta ), left, right );
		if ( _last == shift ) return;
		_last = shift;
		Width( _left, _a + shift );
		Width( _right, _b - shift );
	}

	void Width( int index, float pixels )
	{
		if ( index == SuperuserLogsRows.DetailsColumn ) return;
		Size( _table.HeaderCell( index ), pixels );
		foreach ( var child in _table.ScrollBody.Children )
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
		for ( int i = 0; i <= SuperuserLogsRows.OutcomeColumn; i++ ) Width( i, 0f );
		e.StopPropagation();
	}
}
