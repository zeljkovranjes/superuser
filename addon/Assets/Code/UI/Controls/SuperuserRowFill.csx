/// <summary>Stretches a paged list's rows by a few pixels, so the last one ends at the same gap above the pager in a window of
/// any height.</summary>
public sealed class SuperuserRowFill
{
	const float MostStretch = 1.4f;
	float _scale;
	bool _compact;
	float _row;
	float _available;
	int _most;
	int _children;
	bool _even;

	/// <summary>How many whole rows fit, 0 before the first layout.</summary>
	public int Fits { get; private set; }

	/// <summary>Call every tick with the room for rows in screen pixels and the rows a page can have. <paramref name="even"/>
	/// keeps all rows exactly alike, at the cost of a few pixels under the last one.</summary>
	public void Tick( Sandbox.UI.Panel body, float available, int most, bool even )
	{
		if ( body.Box.Rect.Width <= 0f || available <= 0f ) return;
		var children = body.ChildrenCount;
		// A narrow page has a style of its own, where rows can have another height.
		var compact = false;
		for ( var panel = body.Parent; panel is not null && !compact; panel = panel.Parent ) compact = panel.HasClass( "compact" );
		if ( body.ScaleToScreen != _scale || compact != _compact )
		{
			// Let the style sheet set the height again, then measure it.
			_scale = body.ScaleToScreen;
			_compact = compact;
			_row = 0f;
			_available = 0f;
			for ( int i = 0; i < children; i++ )
			{
				var row = body.GetChild( i, false );
				if ( row.HasClass( "table-row" ) ) row.Style.Height = null;
			}
			return;
		}
		for ( int i = 0; _row == 0f && i < children; i++ )
		{
			var row = body.GetChild( i, false );
			if ( row.HasClass( "table-row" ) && row.IsVisible && row.Box.Rect.Height >= 1f ) _row = row.Box.Rect.Height;
		}
		if ( _row == 0f || available == _available && most == _most && children == _children && even == _even ) return;
		_available = available;
		_most = most;
		_children = children;
		_even = even;
		Fits = Math.Max( 1, (int)(available / _row + 0.01f) );
		var count = Math.Min( Fits, most );
		var height = MathF.Floor( available / count );
		var spare = even ? 0 : (int)(available - height * count);
		if ( height > _row * MostStretch || height < _row )
		{
			height = height < _row ? _row : MathF.Floor( _row * MostStretch );
			spare = 0;
		}
		var slot = 0;
		for ( int i = 0; i < children; i++ )
		{
			var row = body.GetChild( i, false );
			if ( !row.HasClass( "table-row" ) ) continue;
			row.Style.Height = Sandbox.UI.Length.Pixels( (slot < spare ? height + 1f : height) * body.ScaleFromScreen );
			slot++;
		}
	}
}
