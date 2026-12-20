/// <summary>Both elevations share one world-space scale. Keep the scale fixed for the whole drag.</summary>
public sealed class SBShapeRange : Sandbox.UI.Panel
{
	SBShapeTools _tools;
	Sandbox.UI.Panel _fill, _low, _high;
	float _min, _span;
	bool _held, _raising;

	public SBShapeRange( SBShapeTools tools )
	{
		_tools = tools;
		AddClass( "shape-range" );
		AddChild<Sandbox.UI.Panel>( "range-rail" );
		_fill = AddChild<Sandbox.UI.Panel>( "range-fill" );
		_low = AddChild<Sandbox.UI.Panel>( "range-thumb" );
		_high = AddChild<Sandbox.UI.Panel>( "range-thumb" );
	}

	float Percent( float z ) => 100f - 100f * (z - _min) / _span;

	public void UpdateLevels()
	{
		var draft = _tools.Draft;
		if ( !_held )
		{
			// Frame the selected height, not the skybox. Recenter only after release,
			// so both handles stay reachable even for a one-unit slice of a tall map.
			var height = draft.Ceiling - draft.Floor;
			_min = draft.Floor - height * 0.5f;
			_span = height * 2f;
		}
		var top = Percent( draft.Ceiling );
		var bottom = Percent( draft.Floor );
		_high.Style.Top = Sandbox.UI.Length.Percent( top );
		_low.Style.Top = Sandbox.UI.Length.Percent( bottom );
		_fill.Style.Top = Sandbox.UI.Length.Percent( top );
		_fill.Style.Height = Sandbox.UI.Length.Percent( bottom - top );
	}

	float Pointer => Math.Clamp( MousePosition.y / MathF.Max( Box.Rect.Height, 1f ), 0f, 1f );
	public override bool WantsDrag => true;

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		_held = true;
		_raising = Pointer * 100f <= Percent( (_tools.Draft.Floor + _tools.Draft.Ceiling) * 0.5f );
		_tools.Grab( _raising ? SBShapeDraft.Upper : SBShapeDraft.Lower );
		Adjust();
	}

	void Adjust()
	{
		var z = SBShapeDraft.Snap( _min + (1f - Pointer) * _span, Math.Max( 1, _tools.Grid ) );
		var d = _tools.Draft;
		if ( _raising ) _tools.SetLevels( d.Floor, MathF.Max( z, d.Floor + 1f ) );
		else _tools.SetLevels( MathF.Min( z, d.Ceiling - 1f ), d.Ceiling );
	}

	protected override void OnMouseMove( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseMove( e );
		if ( _held ) Adjust();
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( !_held || e.MouseButton != MouseButtons.Left ) return;
		_held = false;
		_tools.Release();
		UpdateLevels();
	}
}
