/// <summary>Stretches a paged list's rows by a few pixels, so the last one ends at the same gap above the pager in a window of
/// any height.</summary>
public sealed class SuperuserRowFill
{
	const float MostStretch = 1.4f;
	float _width;
	float _row;
	float _available;
	int _most;
	int _children;

	/// <summary>How many whole rows fit, 0 before the first layout.</summary>
	public int Fits { get; private set; }

	/// <summary>Call every tick with the room for rows in screen pixels and the rows a page can have.</summary>
	public void Tick( Sandbox.UI.Panel body, float available, int most )
	{
		var width = body.Box.Rect.Width;
		if ( width <= 0f || available <= 0f ) return;
		if ( width != _width )
		{
			// The style sheets give rows another height in a narrow window: let them, then measure.
			_width = width;
			_row = 0f;
			_available = 0f;
			foreach ( var row in body.Children ) if ( row.HasClass( "table-row" ) ) row.Style.Height = null;
			return;
		}
		if ( _row == 0f )
		{
			foreach ( var row in body.Children )
			{
				if ( !row.HasClass( "table-row" ) || !row.IsVisible || row.Box.Rect.Height < 1f ) continue;
				_row = row.Box.Rect.Height;
				break;
			}
			if ( _row == 0f ) return;
		}
		if ( available == _available && most == _most && body.ChildrenCount == _children ) return;
		_available = available;
		_most = most;
		_children = body.ChildrenCount;
		Fits = Math.Max( 1, (int)(available / _row + 0.01f) );
		var count = Math.Min( Fits, most );
		var height = MathF.Floor( available / count );
		var spare = (int)(available - height * count);
		if ( height > _row * MostStretch )
		{
			height = MathF.Floor( _row * MostStretch );
			spare = 0;
		}
		var slot = 0;
		foreach ( var row in body.Children )
		{
			if ( !row.HasClass( "table-row" ) ) continue;
			row.Style.Height = Sandbox.UI.Length.Pixels( (slot < spare ? height + 1f : height) * body.ScaleFromScreen );
			slot++;
		}
	}
}
