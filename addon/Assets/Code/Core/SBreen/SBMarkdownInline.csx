/// <summary>Markdown to literal display runs. Never interpret generated text, including entities and image alt text, as input.</summary>
public sealed class SBMarkdownInline
{
	string _source;
	Dictionary<string, string> _references;
	List<SBMarkdownSpan> _pieces = new List<SBMarkdownSpan>();
	List<SBMarkdownInlineMark> _brackets = new List<SBMarkdownInlineMark>();
	List<SBMarkdownInlineMark> _marks = new List<SBMarkdownInlineMark>();
	List<SBMarkdownInlineMark> _open = new List<SBMarkdownInlineMark>();
	int _overflow;
	int _plain;

	public static List<SBMarkdownSpan> Read( string source, Dictionary<string, string> references )
	{
		if ( string.IsNullOrEmpty( source ) ) return new List<SBMarkdownSpan>();
		if ( source.Length > SBVm.MaximumText )
			return new List<SBMarkdownSpan> { new SBMarkdownSpan { Text = SBChatText.Clean( source, SBVm.MaximumText ) } };
		var reader = new SBMarkdownInline();
		reader._references = references;
		reader._source = source.Contains( '\r' ) ? source.Replace( "\r\n", "\n" ).Replace( '\r', '\n' ) : source;
		return reader.Scan();
	}

	List<SBMarkdownSpan> Scan()
	{
		var at = 0;
		while ( at < _source.Length )
		{
			var c = _source[at];
			var next = at;
			if ( c == '\n' || c == '\\' && at + 1 < _source.Length && _source[at + 1] == '\n' ) next = Line( at );
			else if ( c == '\\' && SBMarkdownInlineTarget.Escape( _source, at ) )
			{
				Flush( at );
				_pieces.Add( new SBMarkdownSpan { Text = _source.Substring( at + 1, 1 ) } );
				next = at + 2;
			}
			else if ( c == '`' ) next = Code( at );
			else if ( c == '*' || c == '_' || c == '~' ) next = Delimiter( at );
			else if ( c == '[' || c == '!' && at + 1 < _source.Length && _source[at + 1] == '[' ) next = Bracket( at );
			else if ( c == ']' ) next = FinishLabel( at );
			else if ( c == '<' ) next = Angle( at );
			else if ( c == 'h' || c == 'H' || c == 'w' || c == 'W' ) next = Bare( at );
			if ( next == at ) at++;
			else { at = next; _plain = at; }
		}
		Flush( at );
		Resolve( 0 );
		Compact();
		return _pieces;
	}

	void Flush( int end )
	{
		if ( end > _plain ) _pieces.Add( new SBMarkdownSpan { Text = SBHtmlEntities.Decode( _source.Substring( _plain, end - _plain ) ) } );
	}

	int Line( int at )
	{
		var slash = _source[at] == '\\';
		var end = at;
		if ( !slash ) while ( end > _plain && _source[end - 1] == ' ' ) end--;
		Flush( end );
		var hard = slash || at - end >= 2;
		_pieces.Add( new SBMarkdownSpan { Break = hard, Text = hard ? "" : " " } );
		at += slash ? 2 : 1;
		while ( at < _source.Length && (_source[at] == ' ' || _source[at] == '\t') ) at++;
		return at;
	}

	int RunEnd( int at )
	{
		var c = _source[at];
		while ( at < _source.Length && _source[at] == c ) at++;
		return at;
	}

	int Code( int at )
	{
		var start = RunEnd( at );
		var end = start;
		Flush( at );
		while ( end < _source.Length )
		{
			var stop = _source.IndexOf( '`', end );
			if ( stop < 0 ) break;
			end = RunEnd( stop );
			if ( end - stop != start - at ) continue;
			var text = _source.Substring( start, stop - start ).Replace( '\n', ' ' );
			if ( text.Length > 1 && text[0] == ' ' && text[text.Length - 1] == ' ' && text.Trim( ' ' ) != "" )
				text = text.Substring( 1, text.Length - 2 );
			_pieces.Add( new SBMarkdownSpan { Code = true, Text = text } );
			return end;
		}
		_pieces.Add( new SBMarkdownSpan { Text = _source.Substring( at, start - at ) } );
		return start;
	}

	int Bracket( int at )
	{
		var end = at + (_source[at] == '!' ? 2 : 1);
		Flush( at );
		var kind = _source.Substring( at, end - at );
		if ( _brackets.Count == 32 ) _overflow++;
		else _brackets.Add( new SBMarkdownInlineMark { Kind = kind, Label = end, Floor = _marks.Count, Piece = _pieces.Count, Open = true } );
		_pieces.Add( new SBMarkdownSpan { Text = kind } );
		return end;
	}

	SBMarkdownInlineTarget Reference( SBMarkdownInlineMark bracket, int at )
	{
		if ( _references is null || _references.Count == 0 ) return null;
		var start = bracket.Label;
		var end = at;
		var next = at + 1;
		if ( next < _source.Length && _source[next] == '[' )
		{
			var pos = next + 1;
			while ( pos < _source.Length && _source[pos] != ']' && _source[pos] != '[' )
				pos += SBMarkdownInlineTarget.Escape( _source, pos ) ? 2 : 1;
			if ( pos < _source.Length && _source[pos] == ']' )
			{
				if ( pos > next + 1 ) { start = next + 1; end = pos; }
				next = pos + 1;
			}
		}
		if ( end == start || end - start > 999 ) return null;
		var key = SBMarkdown.Label( _source.Substring( start, end - start ) );
		if ( !_references.ContainsKey( key ) ) return null;
		var raw = _references[key];
		if ( string.IsNullOrEmpty( raw ) || raw.Length > SBVm.MaximumText ) return null;
		return new SBMarkdownInlineTarget { Url = SBMarkdownInlineTarget.Decode( raw ), End = next };
	}

	int FinishLabel( int at )
	{
		if ( _overflow > 0 ) { _overflow--; return at; }
		if ( _brackets.Count == 0 ) return at;
		var bracket = _brackets[_brackets.Count - 1];
		_brackets.RemoveAt( _brackets.Count - 1 );
		if ( !bracket.Open ) return at;
		SBMarkdownInlineTarget target = null;
		if ( at + 1 < _source.Length && _source[at + 1] == '(' ) target = SBMarkdownInlineTarget.Direct( _source, at + 1 );
		target ??= Reference( bracket, at );
		if ( target is null ) return at;
		Flush( at );
		// Only a confirmed label isolates emphasis. In '*a [b*' the unmatched bracket is ordinary text.
		Resolve( bracket.Floor );
		var image = bracket.Kind == "![";
		var url = SBMarkdownInlineTarget.Safe( target.Url, image );
		if ( target.Title != "" ) target.Title = SBChatText.Clean( target.Title, SBVm.MaximumText );
		var first = bracket.Piece;
		if ( image )
		{
			var alt = new StringBuilder();
			for ( int i = first + 1; i < _pieces.Count; i++ ) alt.Append( _pieces[i].Break ? " " : _pieces[i].Text );
			_pieces.RemoveRange( first + 1, _pieces.Count - first - 1 );
			_pieces[first] = new SBMarkdownSpan { Text = alt.ToString(), Image = url, Title = target.Title };
		}
		else
		{
			// Links may wrap images, but never other links. A link in an alt label disappears with that label.
			for ( int i = _brackets.Count - 1; i >= 0 && _brackets[i].Kind == "["; i-- ) _brackets[i].Open = false;
			_pieces[first].Text = "";
			if ( target.End == at + 1 && at > bracket.Label + 1 && _source[bracket.Label] == '^' && url.StartsWith( "#fn-" ) )
			{
				_pieces.RemoveRange( first + 1, _pieces.Count - first - 1 );
				_pieces[first] = new SBMarkdownSpan { Text = _source.Substring( bracket.Label + 1, at - bracket.Label - 1 ), Sup = true, Link = url };
			}
			else Link( first + 1, _pieces.Count, url, target.Title );
		}
		return target.End;
	}

	void Link( int start, int end, string url, string title )
	{
		for ( int i = start; i < end; i++ )
		{
			var piece = _pieces[i];
			piece.Link = url;
			if ( piece.Image == "" || piece.Title == "" ) piece.Title = title;
		}
	}

	bool Prefix( int at, string value ) => at + value.Length <= _source.Length
		&& string.Compare( _source, at, value, 0, value.Length, System.StringComparison.OrdinalIgnoreCase ) == 0;

	int Bare( int at )
	{
		if ( at > 0 && !char.IsWhiteSpace( _source[at - 1] ) && "([*_~".IndexOf( _source[at - 1] ) < 0 ) return at;
		// A malformed direct destination must not become a different, shorter clickable URL.
		if ( at >= 2 && _source[at - 1] == '(' && _source[at - 2] == ']' ) return at;
		var www = Prefix( at, "www." );
		if ( !www && !Prefix( at, "https://" ) ) return at;
		var end = at;
		var balance = 0;
		while ( end < _source.Length )
		{
			var c = _source[end];
			if ( char.IsWhiteSpace( c ) || "<>\"'`[]".IndexOf( c ) >= 0 ) break;
			if ( c == '(' ) balance++;
			if ( c == ')' ) balance--;
			end++;
		}
		while ( end > at )
		{
			var c = _source[end - 1];
			if ( c == ')' && balance < 0 ) balance++;
			else if ( c == ';' )
			{
				var amp = end - 2;
				while ( amp > at && char.IsAsciiLetter( _source[amp] ) ) amp--;
				if ( amp < end - 2 && _source[amp] == '&' ) { end = amp; continue; }
			}
			else if ( "?!.,:*_~".IndexOf( c ) < 0 ) break;
			end--;
		}
		var text = SBHtmlEntities.Decode( _source.Substring( at, end - at ) );
		var url = www ? "https://" + text : text;
		if ( SBWebPolicy.Host( url ) == "" ) return at;
		Flush( at );
		_pieces.Add( new SBMarkdownSpan { Text = text, Link = url } );
		return end;
	}

	int Angle( int at )
	{
		if ( Prefix( at + 1, "https://" ) || Prefix( at + 1, "www." ) )
		{
			var end = _source.IndexOf( '>', at + 1 );
			if ( end < 0 ) return at;
			var text = _source.Substring( at + 1, end - at - 1 );
			var url = Prefix( at + 1, "www." ) ? "https://" + text : text;
			if ( SBWebPolicy.Host( url ) != "" )
			{
				Flush( at );
				_pieces.Add( new SBMarkdownSpan { Text = text, Link = url } );
				return end + 1;
			}
		}
		var tag = SBMarkdownInlineTag.Read( _source, at );
		if ( tag is null ) return at;
		Flush( at );
		if ( tag.Name == "comment" ) return tag.End;
		if ( tag.Title != "" ) tag.Title = SBChatText.Clean( tag.Title, SBVm.MaximumText );
		if ( tag.Name == "br" && !tag.Closing ) _pieces.Add( new SBMarkdownSpan { Break = true } );
		else if ( tag.Name == "img" && !tag.Closing )
			_pieces.Add( new SBMarkdownSpan { Image = SBMarkdownInlineTarget.Safe( tag.Url, true ), Text = tag.Alt, Title = tag.Title } );
		else if ( tag.Name == "code" ) _pieces.Add( new SBMarkdownSpan { Code = true, Text = tag.Alt.Replace( '\n', ' ' ) } );
		else
		{
			if ( tag.Name != "" && tag.Name != "br" && tag.Name != "img" )
				_marks.Add( new SBMarkdownInlineMark { Kind = tag.Name, Piece = _pieces.Count, Open = !tag.Closing, Close = tag.Closing,
					Link = SBMarkdownInlineTarget.Safe( tag.Url, false ), Title = tag.Title } );
			_pieces.Add( new SBMarkdownSpan { Text = _source.Substring( at, tag.End - at ) } );
		}
		return tag.End;
	}

	int Delimiter( int at )
	{
		var end = RunEnd( at );
		var before = at == 0 ? ' ' : _source[at - 1];
		var after = end == _source.Length ? ' ' : _source[end];
		var left = char.IsPunctuation( before ) || char.IsSymbol( before );
		var right = char.IsPunctuation( after ) || char.IsSymbol( after );
		var opens = !char.IsWhiteSpace( after ) && (!right || left || char.IsWhiteSpace( before ));
		var closes = !char.IsWhiteSpace( before ) && (!left || right || char.IsWhiteSpace( after ));
		var c = _source[at];
		Flush( at );
		if ( (opens || closes) && (c != '~' || end - at <= 2) )
			_marks.Add( new SBMarkdownInlineMark { Kind = c.ToString(), Size = end - at, Piece = _pieces.Count,
				Open = opens && (c != '_' || !closes || left), Close = closes && (c != '_' || !opens || right) } );
		_pieces.Add( new SBMarkdownSpan { Text = _source.Substring( at, end - at ) } );
		return end;
	}

	// Resolve from the inside out. Openers above a successful match cannot cross it. Long runs of
	// stars are consumed in one step, but the rule of three always uses the original run lengths.
	void Resolve( int floor )
	{
		if ( _marks.Count == floor ) return;
		for ( int i = floor; i < _marks.Count; i++ )
		{
			var mark = _marks[i];
			var closer = _pieces[mark.Piece];
			if ( mark.Close )
			{
				for ( int j = _open.Count - 1; j >= 0 && closer.Text != ""; j-- )
				{
					var prior = _open[j];
					if ( prior.Kind != mark.Kind ) continue;
					if ( mark.Kind == "~" && prior.Size != mark.Size ) continue;
					if ( (mark.Kind == "*" || mark.Kind == "_") && (prior.Close || mark.Open)
						&& (prior.Size + mark.Size) % 3 == 0 && prior.Size % 3 != 0 ) continue;
					var opener = _pieces[prior.Piece];
					var count = Math.Min( opener.Text.Length, closer.Text.Length );
					if ( mark.Size == 0 ) { opener.Text = ""; closer.Text = ""; }
					else
					{
						opener.Text = opener.Text.Substring( 0, opener.Text.Length - count );
						closer.Text = closer.Text.Substring( count );
					}
					Style( prior, mark.Piece, count );
					var keep = j + (opener.Text == "" ? 0 : 1);
					_open.RemoveRange( keep, _open.Count - keep );
				}
			}
			if ( mark.Open && closer.Text != "" && _open.Count < 64 ) _open.Add( mark );
		}
		_open.Clear();
		_marks.RemoveRange( floor, _marks.Count - floor );
	}

	void Style( SBMarkdownInlineMark opener, int end, int count )
	{
		var kind = opener.Kind;
		var start = opener.Piece + 1;
		if ( kind == "a" ) { Link( start, end, opener.Link, opener.Title ); return; }
		var emphasis = kind == "*" || kind == "_";
		for ( int i = start; i < end; i++ )
		{
			var piece = _pieces[i];
			if ( emphasis && count >= 2 || kind == "b" || kind == "strong" ) piece.Bold = true;
			if ( emphasis && count % 2 == 1 || kind == "i" || kind == "em" ) piece.Italic = true;
			if ( kind == "~" || kind == "s" || kind == "del" || kind == "strike" ) piece.Strike = true;
			if ( kind == "kbd" ) piece.Code = true;
			if ( kind == "sup" ) piece.Sup = true;
			if ( kind == "sub" ) piece.Sub = true;
		}
	}

	static bool Same( SBMarkdownSpan a, SBMarkdownSpan b ) => !a.Break && !b.Break && a.Image == "" && b.Image == ""
		&& a.Link == b.Link && a.Title == b.Title && a.Bold == b.Bold && a.Italic == b.Italic && a.Code == b.Code
		&& a.Strike == b.Strike && a.Sub == b.Sub && a.Sup == b.Sup;

	void Compact()
	{
		var count = 0;
		StringBuilder joined = null;
		for ( int i = 0; i < _pieces.Count; i++ )
		{
			var part = _pieces[i];
			if ( part.Text != "" ) part.Text = SBChatText.Clean( part.Text.Replace( '\t', ' ' ), SBVm.MaximumText );
			if ( part.Text == "" && part.Image == "" && !part.Break ) continue;
			if ( count > 0 && Same( _pieces[count - 1], part ) )
			{
				joined ??= new StringBuilder( _pieces[count - 1].Text );
				joined.Append( part.Text );
				continue;
			}
			if ( joined is not null ) { _pieces[count - 1].Text = joined.ToString(); joined = null; }
			_pieces[count++] = part;
		}
		if ( joined is not null ) _pieces[count - 1].Text = joined.ToString();
		_pieces.RemoveRange( count, _pieces.Count - count );
	}
}
