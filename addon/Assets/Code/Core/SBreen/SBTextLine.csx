/// <summary>
/// Parses once, then resamples only animated glyphs in place. Opening order is paint order: an inner
/// fill wins without resetting outer movement or light. No state is shared across lines or senders.
/// </summary>
public sealed class SBTextLine
{
	public List<SBTextGlyph> Glyphs = new List<SBTextGlyph>();
	public bool Animated { get; private set; }
	List<SBTextSpan> _spans = new List<SBTextSpan>();
	double _rank, _base;
	int _limit;

	public SBTextLine( string source, string rankColor, string baseColor = null, bool combined = false )
	{
		_rank = SBTextEffects.ColorValue( rankColor, SuperuserPrefixColor.White );
		if ( _rank < 0 ) _rank = SuperuserPrefixColor.White;
		_base = string.IsNullOrEmpty( baseColor ) ? _rank : SBTextEffects.ColorValue( baseColor, _rank );
		if ( _base < 0 ) _base = _rank;
		_limit = combined ? 2 * SBTextEffects.MaximumGlyphs + 1 : SBTextEffects.MaximumGlyphs;
		source ??= "";
		if ( source.Length > SBTextEffects.MaximumSource ) source = source.Substring( 0, SBTextEffects.MaximumSource );
		var stack = new List<SBTextSpan>();
		int at = 0;
		while ( at < source.Length && Glyphs.Count < _limit )
		{
			var c = source[at];
			if ( (c == '[' || c == '^') && at + 1 < source.Length && c == source[at + 1] )
			{
				Letter( c.ToString(), at, 2 );
				at += 2;
				continue;
			}
			if ( c == '^' && at + 1 < source.Length && char.IsAsciiDigit( source[at + 1] ) )
			{
				if ( stack.Count > 0 && stack[stack.Count - 1].Caret ) Close( stack );
				if ( stack.Count < SBTextEffects.MaximumDepth )
				{
					Open( stack, new SBTextSpan { Name = "solid", Caret = true, Speed = 0, Ink = SBTextEffects.Code( source[at + 1] - '0' ) } );
					at += 2;
					continue;
				}
			}
			if ( c == '[' )
			{
				var end = source.IndexOf( ']', at + 1 );
				if ( end > at + 1 && end - at <= 192 && Tag( source.Substring( at + 1, end - at - 1 ).Trim(), stack ) )
				{
					at = end + 1;
					continue;
				}
			}
			// Keep the joiners inside emoji sequences but never accept a new line, bidi override or
			// isolated surrogate into a public label. Unknown and unfinished tags stay literal.
			if ( SBTextEffects.Hidden( c ) || c == 8205
				|| char.IsSurrogate( c ) && (at + 1 == source.Length || !char.IsSurrogatePair( c, source[at + 1] )) ) { at++; continue; }
			var length = SBTextEffects.GlyphLength( source, at );
			Letter( source.Substring( at, length ), at, length );
			at += length;
		}
		while ( stack.Count > 0 ) Close( stack );
		foreach ( var span in _spans )
		{
			span.Prepare( Glyphs );
			if ( span.Count > 0 && span.Speed > 0 ) Animated = true;
		}
		Draw( 0, true );
	}

	void Letter( string text, int start, int length )
	{
		Glyphs.Add( new SBTextGlyph { Original = text, SourceStart = start, SourceLength = length } );
	}

	void Open( List<SBTextSpan> stack, SBTextSpan span )
	{
		span.Start = Glyphs.Count;
		stack.Add( span );
		_spans.Add( span );
	}

	void Close( List<SBTextSpan> stack )
	{
		var span = stack[stack.Count - 1];
		span.Count = Glyphs.Count - span.Start;
		stack.RemoveAt( stack.Count - 1 );
	}

	bool Tag( string tag, List<SBTextSpan> stack )
	{
		if ( tag == "" || tag.Contains( "[" ) ) return false;
		if ( tag[0] == '/' )
		{
			if ( stack.Count > 0 && stack[stack.Count - 1].Caret ) Close( stack );
			if ( tag == "/" )
			{
				if ( stack.Count > 0 ) Close( stack );
				return true;
			}
			var match = SBTextEffects.Find( tag.Substring( 1 ) );
			if ( match is null ) return false;
			var target = match.Ink >= 0 || match.Name == "rank" ? "solid" : match.Name;
			for ( int i = stack.Count - 1; i >= 0; i-- )
			{
				if ( stack[i].Name != target ) continue;
				while ( stack.Count > i ) Close( stack );
				return true;
			}
			return false;
		}
		if ( stack.Count == SBTextEffects.MaximumDepth ) return false;
		var span = SBTextSpan.Parse( tag, _rank );
		if ( span is null ) return false;
		Open( stack, span );
		if ( span.Insert )
		{
			for ( int i = 0; i < 4 && Glyphs.Count < _limit; i++ ) Letter( span.Name == "dots" ? "." : "*", 0, 0 );
			Close( stack );
		}
		return true;
	}

	public bool Sample( double elapsed ) => Animated && Draw( elapsed, false );

	bool Draw( double elapsed, bool first )
	{
		var changed = first;
		foreach ( var span in _spans ) if ( span.Advance( elapsed ) ) changed = true;
		if ( !changed ) return false;
		foreach ( var glyph in Glyphs ) if ( first || glyph.Animated ) glyph.Reset( _base );
		foreach ( var span in _spans )
			if ( span.Count > 0 ) SBTextAnimation.Apply( span, Glyphs, first );
		return true;
	}
}
