/// <summary>Size to the actual host (a pop-out or a nested cell can be narrower than the menu).</summary>
public sealed class SBPageColumns : Sandbox.UI.Panel
{
	int _columns;
	int _shown;
	float _ratio;
	float _gap;

	public SBPageColumns( SBViewWire view )
	{
		AddClass( "sb-columns" );
		var split = view.Kind == "ui.splitPane";
		_ratio = split ? view.Number( "ratio", 0, 0.5f, 0.2f, 0.8f ) : 0f;
		_columns = split ? 2 : (int)view.Number( "cols", 0, 2f, 1f, 6f );
		_gap = split ? 12f : view.Number( "gap", 1, 8f, 0f, 24f );
	}

	public override void Tick()
	{
		base.Tick();
		var width = Box.Rect.Width * ScaleFromScreen;
		if ( width <= 0f ) return;
		var columns = _ratio > 0f ? (width < 460f ? 1 : 2) : Math.Clamp( (int)(width / 142f), 1, _columns );
		if ( columns == _shown ) return;
		_shown = columns;
		for ( int i = 0; i < ChildrenCount; i++ )
		{
			var cell = GetChild( i, false );
			var index = i % columns;
			var share = _ratio > 0f && columns == 2 ? (index == 0 ? _ratio : 1f - _ratio) : 1f / columns;
			cell.Style.Width = Sandbox.UI.Length.Percent( 100f * share );
			cell.Style.PaddingLeft = Sandbox.UI.Length.Pixels( _gap * index / columns );
			cell.Style.PaddingRight = Sandbox.UI.Length.Pixels( _gap * (columns - 1 - index) / columns );
			cell.Style.PaddingTop = Sandbox.UI.Length.Pixels( i >= columns ? _gap : 0f );
		}
	}
}
