/// <summary>Tracks are shared by width, direction and occupied parts. A grouped continuation keeps its text edge.</summary>
public sealed class SBChatColumns
{
	public int[] Left = new int[6];
	public int[] Width = new int[6];
	public int[] Band = new int[6];
	public int Count;
	public int Available;
	public int Gap;
	public bool Reverse;
	int _row;
	int _cursor;
	int _start;
	int _end;
	int _first;
	bool _even;
	int[] _sequence = new int[6];

	// A stacked header can collapse its absent fields. Inline text and the avatar gutter
	// always use the same edges across every visible row, including grouped continuations.
	public static int Mask( int own, int visible, bool stacked ) => stacked ? own | (visible & 1) : visible;

	public bool Pinned;
	int _align;
	public SBChatColumns( SBChatLayout layout, int width, bool reverse, int mask = -1 )
	{
		var design = layout.Surface;
		Reverse = reverse;
		Available = Math.Max( width, 1 );
		Gap = design.Number( "gap", 4, 0, 16 );
		var active = design.Get( "avatarSide" );
		_even = design.Get( "distribute" ) == "true";
		var stack = design.Get( "flow" ) == "Stacked";
		var align = design.Get( "align" );
		_align = align == "Centre" && !reverse ? 1 : align == "Right" ? 2 : 0;
		var visible = design.Get( SBChatSurface.Key( SBChatSurface.Avatar ) + "when" );
		var icon = active != "Hidden" && visible != "Never" && (layout.Avatar || visible != "Default");
		var count = 0;
		for ( int i = 0; i <= SBChatSurface.Body; i++ )
		{
			var part = design.Parts[i];
			if ( mask >= 0 ? (mask & (1 << part)) == 0 : !design.Show( part, true, reverse, false, false, part == SBChatSurface.Name || part == SBChatSurface.Body || part == SBChatSurface.Avatar && icon ) ) continue;
			var style = design.Style( part );
			var size = style.Size == 0 ? part == SBChatSurface.Time ? 12 : (int)layout.Size : Math.Max( 8, style.Size );
			var pad = Math.Max( 0, style.Padding ) + Math.Max( 0, style.Border );
			var space = Math.Max( 0, style.Space );
			var desired = 5 * size;
			if ( part == SBChatSurface.Avatar ) desired = design.Number( "avatarSize", 22, 12, 64 );
			if ( part == SBChatSurface.Time ) desired = (design.Get( "clock" ) == "Seconds" ? 9 : 7) * size;
			if ( part == SBChatSurface.Tag || part == SBChatSurface.Channel || part == SBChatSurface.Time )
			{
				var field = part == SBChatSurface.Tag ? "tagWidth" : part == SBChatSurface.Time ? "timeWidth" : "channelWidth";
				var fixedWidth = design.Number( field, 0, 0, 300 );
				if ( fixedWidth > 0 ) desired = fixedWidth;
			}
			if ( part == SBChatSurface.Name )
			{
				var fixedWidth = design.Number( "nameWidth", 0, 0, 300 );
				desired = fixedWidth == 0 ? 7 * size : fixedWidth;
			}
			if ( part == SBChatSurface.Body ) desired = Math.Max( 84, size * 6 );
			Width[part] = Math.Min( Available, desired + pad * 2 + space );
			if ( part != SBChatSurface.Avatar || active == "In order" ) _sequence[count++] = part;
		}
		_end = Available;
		icon = Width[0] > 0;
		if ( icon && active == "Above" ) { Band[0] = _row++; Left[0] = (reverse ? 2 - _align : _align) * (Available - Width[0]) / 2; }
		if ( icon && (active == "Left" || active == "Right") )
		{
			if ( Width[0] + Gap + 72 > Available ) { Band[0] = _row++; Left[0] = active == "Left" ? 0 : Available - Width[0]; }
			else
			{
				Pinned = true;
				Band[0] = stack && count > 1 && _sequence[0] == SBChatSurface.Body ? _row + 1 : _row;
				if ( (active == "Left") != reverse ) _start = Width[0] + Gap;
				else { _end -= Width[0] + Gap; Left[0] = Available - Width[0]; }
			}
		}
		_cursor = _start;
		for ( int i = 0; i < count; i++ )
		{
			var part = _sequence[i];
			Width[part] = Math.Min( Width[part], _end - _start );
			if ( _cursor != _start && (_cursor + Gap + Width[part] > _end || stack && (part == SBChatSurface.Body || _sequence[i - 1] == SBChatSurface.Body)) ) Finish( i );
			if ( _cursor != _start ) _cursor += Gap;
			Band[part] = _row;
			Left[part] = _cursor;
			_cursor += Width[part];
		}
		if ( count > _first ) Finish( count );
		Count = Math.Max( _row, icon ? Band[0] + 1 : 0 );
	}

	void Finish( int end )
	{
		var extra = _end - _cursor;
		var used = 0;
		var body = false;
		for ( int i = _first; i < end; i++ ) if ( _sequence[i] == SBChatSurface.Body ) body = true;
		for ( int i = _first; i < end; i++ )
		{
			var part = _sequence[i];
			if ( !body && _even && end > _first + 1 ) Left[part] += extra * (i - _first) / (end - _first - 1);
			else if ( !body ) Left[part] += extra * _align / 2;
			else
			{
				Left[part] += used;
				if ( part == SBChatSurface.Body ) { Width[part] += extra; used = extra; }
			}
		}
		if ( Reverse ) for ( int i = _first; i < end; i++ )
		{
			var part = _sequence[i];
			Left[part] = _end + _start - Left[part] - Width[part];
		}
		_first = end;
		_row++;
		_cursor = _start;
	}
}
