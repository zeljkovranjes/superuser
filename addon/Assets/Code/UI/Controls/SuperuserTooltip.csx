/// <summary>
/// The hover text of one Superuser screen, in the theme's style: the <c>Tooltip</c> of the control under the mouse, and
/// the whole text of any label its box cuts short with an ellipsis (first, when there are both). It stands to the right
/// of a narrow control, else below it (above without room), whole on the screen. The engine's own tooltip is a sibling
/// of the component's panel, where none of our styles reach, so it stays hidden (<see cref="Suppress"/>).
/// The final caret is available only if the renderer laid out the end of the text.
/// </summary>
public sealed class SuperuserTooltip : Sandbox.UI.Panel
{
	const float DelaySeconds = 0.2f;
	// Going from one tip to the next this soon shows the next one at once: reading down a list takes no waiting
	const float WarmSeconds = 0.3f;
	// UI units
	const float Gap = 8f;
	const float NarrowControl = 160f;
	// How deep under the hovered panel a label that takes no pointer (a card's name) is still looked for
	const int LabelDepth = 5;
	const int MostVisits = 64;
	const int MostPieces = 32;

	List<Sandbox.UI.Panel> _walk = new List<Sandbox.UI.Panel>();
	List<int> _walkDepth = new List<int>();
	Sandbox.UI.Label _text;

	// What the tip stands beside and says, when it is due, and what a press silenced until the mouse moves on
	Sandbox.UI.Panel _anchor;
	Sandbox.UI.Panel _pressed;
	string _own;
	string _full;
	float _dueAt;
	float _seenAt = -1f;
	bool _placed;

	/// <summary>Hides the engine's tooltip on one of Superuser's own screens.</summary>
	public static void Suppress( Sandbox.UI.Panel panel )
	{
		var screen = panel.FindRootPanel();
		if ( screen is null || screen.HasClass( "superuser-screen" ) ) return;
		screen.AddClass( "superuser-screen" );
		screen.StyleSheet.Parse( ".superuser-screen > .tooltip { display: none; }" );
	}

	/// <summary>Gives <paramref name="root"/>, a Superuser root on a screen, its hover text.</summary>
	public static void Attach( Sandbox.UI.Panel root )
	{
		Suppress( root );
		root.AddChild( new SuperuserTooltip() );
	}

	public SuperuserTooltip()
	{
		AddClass( "superuser-tip" );
		_text = AddChild( new Sandbox.UI.Label( "" ) );
		_text.Tokenize = false;
	}

	public override void Tick()
	{
		base.Tick();
		var hovered = DeepestHovered();
		if ( hovered is null || IsLeaving( hovered ) )
		{
			_pressed = null;
			Hide();
			return;
		}

		var label = LabelAt( hovered );
		var owner = OwnerOf( hovered );
		Sandbox.UI.Panel anchor = label is null ? owner : label;
		if ( hovered.HasActive ) _pressed = anchor;
		else if ( _pressed != anchor ) _pressed = null;
		if ( anchor is null || anchor == _pressed )
		{
			Hide();
			return;
		}

		var own = owner is null ? "" : owner.Tooltip;
		var full = label is null ? "" : FullText( label );
		if ( anchor != _anchor || own != _own || full != _full )
		{
			var now = RealTime.Now;
			if ( anchor != _anchor ) _dueAt = now - _seenAt < WarmSeconds ? now : now + DelaySeconds;
			_anchor = anchor;
			_own = own;
			_full = full;
			_text.Text = full == "" || own.Contains( full ) ? own : own == "" ? full : full + "\n" + own;
			// Unseen until it is laid out at the new text's size
			_placed = false;
			SetClass( "placed", false );
		}
		if ( RealTime.Now < _dueAt ) return;
		_seenAt = RealTime.Now;
		SetClass( "shown", true );
		Place();
	}

	void Hide()
	{
		if ( _anchor is null ) return;
		_anchor = null;
		_placed = false;
		SetClass( "shown", false );
		SetClass( "placed", false );
	}

	// Shown only once laid out at its real size, the frame after its text came
	void Place()
	{
		var size = Box.Rect.Size;
		var screen = Parent.Box.Rect;
		if ( size.x <= 1f || screen.Width <= 1f ) return;
		var anchor = _anchor.Box.Rect;
		var gap = Gap * ScaleToScreen;
		float x;
		float y;
		if ( anchor.Width <= NarrowControl * ScaleToScreen )
		{
			x = anchor.Right + gap;
			if ( x + size.x > screen.Right - gap ) x = anchor.Left - gap - size.x;
			y = anchor.Top + (anchor.Height - size.y) * 0.5f;
		}
		else
		{
			x = anchor.Left;
			y = anchor.Bottom + gap;
			if ( y + size.y > screen.Bottom - gap ) y = anchor.Top - gap - size.y;
		}
		x = MathF.Max( screen.Left + gap, MathF.Min( x, screen.Right - gap - size.x ) );
		y = MathF.Max( screen.Top + gap, MathF.Min( y, screen.Bottom - gap - size.y ) );
		Style.Left = Sandbox.UI.Length.Pixels( (x - screen.Left) * ScaleFromScreen );
		Style.Top = Sandbox.UI.Length.Pixels( (y - screen.Top) * ScaleFromScreen );
		if ( _placed ) SetClass( "placed", true );
		_placed = true;
	}

	Sandbox.UI.Panel DeepestHovered()
	{
		var at = Parent;
		var deeper = true;
		for ( int level = 0; deeper && level < SuperuserUiLimits.MostDepth; level++ )
		{
			deeper = false;
			for ( int i = at.ChildrenCount - 1; i >= 0; i-- )
			{
				var child = at.GetChild( i, false );
				if ( child is null || child == this || !child.HasHovered ) continue;
				at = child;
				deeper = true;
				break;
			}
		}
		return at == Parent ? null : at;
	}

	// A popup playing its exit takes its tip with it
	bool IsLeaving( Sandbox.UI.Panel panel )
	{
		var at = panel;
		for ( int level = 0; at is not null && at != Parent && level < SuperuserUiLimits.MostDepth; level++ )
		{
			if ( !at.IsVisible || at.HasClass( "closing" ) ) return true;
			at = at.Parent;
		}
		return false;
	}

	Sandbox.UI.Panel OwnerOf( Sandbox.UI.Panel hovered )
	{
		var at = hovered;
		for ( int level = 0; at is not null && at != Parent && level < SuperuserUiLimits.MostDepth; level++ )
		{
			var tip = at.Tooltip;
			if ( !string.IsNullOrWhiteSpace( tip ) )
			{
				// Clipped captions are recovered separately, even without an explicit tip.
				if ( at is Sandbox.UI.Label label && label.Text == tip ) return null;
				if ( at is SuperuserButton button && button.Caption?.Text == tip && !button.HasClass( "disabled" ) ) return null;
				return at;
			}
			at = at.Parent;
		}
		return null;
	}

	// The label under the mouse that would end in an ellipsis: the hovered one, one inside the hovered panel that takes no
	// pointer itself, or one beside it (a title bar's name lies under the grip that drags the window)
	Sandbox.UI.Label LabelAt( Sandbox.UI.Panel hovered )
	{
		// A row receives the pointer over the space above and below a single-line cell.
		if ( hovered is SuperuserTableRowView )
		{
			var x = Mouse.Position.x;
			for ( int i = 0; i < hovered.ChildrenCount; i++ )
			{
				var cell = hovered.GetChild( i, false );
				if ( !cell.IsVisible || !cell.HasClass( "table-cell" ) || x < cell.Box.Rect.Left || x >= cell.Box.Rect.Right ) continue;
				hovered = cell;
				break;
			}
		}
		if ( hovered.HasClass( "superuser-avatar" ) && hovered.Parent.HasClass( "player-cell" ) ) hovered = hovered.Parent;
		if ( hovered.HasClass( "player-cell" ) && hovered.GetChild( 1, false ) is Sandbox.UI.Label name && name.IsVisible && Ellipsized( name ) ) return name;
		if ( hovered is Sandbox.UI.Label piece && piece.Parent.HasClass( "superuser-clip-joined" ) ) hovered = piece.Parent;
		if ( hovered.HasClass( "superuser-clip-joined" ) || (hovered.HasClass( "table-cell" ) && hovered.ChildrenCount == 1) )
		{
			for ( int i = 0; i < hovered.ChildrenCount; i++ )
			{
				var child = hovered.GetChild( i, false );
				if ( child is Sandbox.UI.Label part && part.IsVisible && Ellipsized( part ) ) return part;
			}
		}
		if ( hovered is Sandbox.UI.Label own ) return Ellipsized( own ) ? own : null;
		var found = LabelUnder( hovered, LabelDepth );
		var parent = hovered.Parent;
		return found is null && parent != Parent ? LabelUnder( parent, 1 ) : found;
	}

	Sandbox.UI.Label LabelUnder( Sandbox.UI.Panel panel, int depth )
	{
		var mouse = Mouse.Position;
		_walk.Clear();
		_walkDepth.Clear();
		_walk.Add( panel );
		_walkDepth.Add( depth );
		for ( int visit = 0; visit < MostVisits && _walk.Count > 0; visit++ )
		{
			var last = _walk.Count - 1;
			var at = _walk[last];
			var left = _walkDepth[last];
			_walk.RemoveAt( last );
			_walkDepth.RemoveAt( last );
			for ( int i = at.ChildrenCount - 1; i >= 0; i-- )
			{
				var child = at.GetChild( i, false );
				if ( child is null || !child.IsVisible || !child.IsInside( mouse ) ) continue;
				if ( child is Sandbox.UI.Label label )
				{
					if ( Ellipsized( label ) ) return label;
				}
				else if ( left > 1 )
				{
					_walk.Add( child );
					_walkDepth.Add( left - 1 );
				}
			}
		}
		return null;
	}

	static bool Ellipsized( Sandbox.UI.Label label )
	{
		var style = label.ComputedStyle;
		return style is not null && style.TextOverflow == Sandbox.UI.TextOverflow.Ellipsis
			&& !string.IsNullOrWhiteSpace( label.Text ) && label.GetCaretRect( label.TextLength ).Height == 0f;
	}

	// A label's text, or its whole row's when one text is shown in pieces (superuser-clip-joined)
	string FullText( Sandbox.UI.Label label )
	{
		var row = label.Parent;
		if ( !row.HasClass( "superuser-clip-joined" ) ) return label.Text;
		if ( label == _anchor && MatchesPieces( row ) ) return _full;
		var whole = "";
		for ( int i = 0; i < row.ChildrenCount && i < MostPieces; i++ )
			if ( row.GetChild( i, false ) is Sandbox.UI.Label piece && piece.IsVisible ) whole += piece.Text;
		return whole;
	}

	// A pooled cell can change its command while keeping the same clipped arguments.
	// Match in place so a stationary hover allocates nothing.
	bool MatchesPieces( Sandbox.UI.Panel row )
	{
		var offset = 0;
		for ( int i = 0; i < row.ChildrenCount && i < MostPieces; i++ )
		{
			if ( row.GetChild( i, false ) is not Sandbox.UI.Label piece || !piece.IsVisible ) continue;
			var text = piece.Text;
			if ( string.CompareOrdinal( _full, offset, text, 0, text.Length ) != 0 ) return false;
			offset += text.Length;
		}
		return offset == _full.Length;
	}
}
