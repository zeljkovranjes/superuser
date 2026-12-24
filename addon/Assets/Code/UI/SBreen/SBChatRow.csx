/// <summary>Host identity and channel chrome sit outside the script's segment list. Every text child is a literal label.</summary>
public sealed class SBChatRow
{
	public string Sender;
	public string Name;
	public string Channel;
	public string ColorKey;
	public string Tag = "";
	public string Ink = "";
	public string QuoteId = "";
	public string Reply = "";
	public SBValue Segments;
	public int Cost;
	public float Arrived;
	public Sandbox.UI.Panel Panel;
	public string Clock = SBChatText.Clock( "HH:mm:ss UTC", DateTime.UtcNow );
	public SBChatSenderStyle Person;
	public bool Pinged;
	Sandbox.UI.Panel _body;
	Sandbox.UI.Panel _lines;
	SBChatView _view;
	List<string> _extra;
	public string Sample = "";
	public bool Restricted;
	public SBChatTracks Tracks;
	public bool Mine( SBChatView view ) => view.Previewing ? Name == "Alex" : Sender != "" && Sender == SuperuserHostState.PlayerId( Connection.Local );
	int _tokens;
	string _media;
	public SBChatTrayTile Attachment;
	SBChatMarkdown _format;
	Sandbox.UI.Panel _line;
	int _breaks;

	public void Draw( SBChatView view, Sandbox.UI.Panel parent, SBChatLayout layout )
	{
		_tokens = 0;
		_view = view;
		_media = "";
		_extra = null;
		Pinged = false;
		var design = layout.Surface;
		Attachment = null;
		Tracks = null;
		Cost = 8 + Segments.Items.Count + Math.Min( Tag.Length, 64 );
		Panel = parent.AddChild<Sandbox.UI.Panel>( "sb-chat-row" );
		Panel.SetClass( "compact", layout.Compact );
		Panel.SetClass( "notice", layout.Accents && Sender == "" );
		Panel.SetClass( "staff", layout.Accents && (Channel == "admin" || Channel == "staff") );
		Panel.SetClass( "private", Channel == "private" );
		Panel.Style.FontFamily = layout.Font;
		Panel.Style.FontSize = Sandbox.UI.Length.Pixels( layout.Size );
		Panel.Style.RowGap = Sandbox.UI.Length.Pixels( layout.Spacing );
		var bubble = design.Get( "bubble" ) == "true";
		Panel.SetClass( "columns", design.Columns );
		if ( !bubble ) RowPaint( Panel, design );
		if ( design.NewestFirst ) parent.SetChildIndex( Panel, 0 );
		_breaks = 0;
		if ( !string.IsNullOrEmpty( Reply ) )
		{
			var quote = Panel.AddChild<Sandbox.UI.Panel>( "sb-chat-quote sb-chat-attribution" );
			SuperuserIcons.Add( quote, "reply" );
			SuperuserText.Clip( Literal( quote, Reply, "quote-excerpt" ) );
			Cost += 3;
		}
		_body = Panel;
		_lines = Panel;
		var protectedLine = design.Enabled && (Channel == "private" || Restricted);
		if ( design.Columns )
		{
			Tracks = Panel.AddChild( new SBChatTracks( view, this ) );
			_body = Tracks.Body;
			var beside = design.Get( "imageSide" ) == "Beside";
			if ( bubble )
			{
				_body = _body.AddChild<Sandbox.UI.Panel>( "sb-chat-bubble" );
				RowPaint( _body, design );
			}
			_lines = _body.AddChild<Sandbox.UI.Panel>( "chat-lines" );
			_lines.Style.RowGap = Sandbox.UI.Length.Pixels( layout.Spacing );
			_body.SetClass( "beside", beside );
			if ( protectedLine ) ProtectedLabel( _lines );
		}
		StartLine( layout );
		if ( !design.Columns )
		{
			if ( protectedLine ) ProtectedLabel( _line );
			else if ( Include( design, SBChatSurface.Channel, Channel != "" ) )
				SBChatPaint.Apply( Badge( _line, Channel == "" ? "All" : Channel == "private" ? SuperuserLocale.Text( "Private" ) : Channel, ColorKey, "" ), design, SBChatSurface.Channel );
			if ( Sender != "" )
			{
				var identity = _line.AddChild( new SBChatIdentity( view, Sender, Name ) );
				if ( Include( design, SBChatSurface.Avatar, layout.Avatar ) )
				{
					var avatar = identity.AddChild( new SuperuserAvatar() );
					avatar.Show( Sender );
					var pixels = design.Number( "avatarSize", 22, 12, 64 );
					if ( pixels != 22 ) { avatar.Style.Width = Sandbox.UI.Length.Pixels( pixels ); avatar.Style.Height = Sandbox.UI.Length.Pixels( pixels ); }
					SBChatPaint.Apply( avatar, design, SBChatSurface.Avatar );
				}
				if ( Include( design, SBChatSurface.Tag, true ) )
				{
					if ( !view.PlainLook && Person is not null && Person.Badge != "" ) SBChatPaint.Apply( Badge( identity, Person.Badge, Ink, "" ), design, SBChatSurface.Tag );
					var choice = design.Get( "prefix" );
					if ( Tag != "" && choice != "Rank only" )
					{
						var prefix = identity.AddChild( new SBStyledText() );
						prefix.Show( Tag, Ink );
						SBChatPaint.Apply( prefix, design, SBChatSurface.Tag );
					}
					else if ( choice != "Active tag" && Person is not null && Person.Rank != "" )
						SBChatPaint.Apply( Badge( identity, Person.Rank, Ink, "" ), design, SBChatSurface.Tag );
				}
				if ( Include( design, SBChatSurface.Name, true ) )
				{
					var author = SuperuserText.Clip( Literal( identity, Name + ":", "sb-chat-author" ) );
					if ( layout.RankColor ) Tint( author, Ink, false );
					SBChatPaint.Apply( author, design, SBChatSurface.Name );
					Author( author );
				}
				if ( identity.ChildrenCount == 0 ) identity.Delete( true );
			}
			else Origin( _line );
			if ( Include( design, SBChatSurface.Time, false ) )
				SBChatPaint.Apply( Literal( _line, Clock.Substring( 0, design.Get( "clock" ) == "Seconds" ? 8 : 5 ) + " UTC", "sb-chat-time" ), design, SBChatSurface.Time );
		}
		foreach ( var piece in Segments.Items )
		{
			var kind = SBChatText.Field( piece, "type" );
			if ( kind == "avatar" )
			{
				if ( !layout.Avatar || piece.Text != Sender ) _line.AddChild( new SuperuserAvatar() ).Show( piece.Text );
				Cost += 2;
			}
			else if ( kind == "badge" )
			{
				Badge( _line, piece.Text, SBChatText.Field( piece, "color" ), SBChatText.Field( piece, "bg" ) );
				Cost += 2;
			}
			else if ( kind == "gradient" ) { Gradient( _line, piece ); Cost += piece.Text.Length; }
			else if ( kind == "timestamp" ) Span( view, piece, piece.Text, "sb-chat-time" );
			else Body( view, piece );
		}
		if ( design.Columns && design.Get( "flow" ) != "Stacked" ) Lead();
		if ( _media != "" || view.Previewing && Sample != "" && layout.Media )
		{
			// Keep the author and the caption on their text baseline, independent of the image height.
			if ( _line.ChildrenCount == 0 ) _line.Delete( true );
			else if ( !design.Columns && Sender != "" && Channel == "" && _breaks == 0 && _line.ChildrenCount == 1 ) _line.AddClass( "identity-only" );
			var block = _body.AddChild<Sandbox.UI.Panel>( "sb-chat-attachment" );
			block.SetClass( "indented", !design.Columns && layout.Avatar && Sender != "" && Channel == "" );
			if ( design.CustomPicture || Sample != "" )
			{
				var align = design.Get( "imageAlign" );
				block.Style.Set( "align-self", align == "Centre" ? "center" : align == "Right" ? "flex-end" : "flex-start" );
				var gap = design.Number( "imageGap", 2, 0, 20 );
				block.Style.Set( "gap", gap + "px" );
				block.Style.Set( "padding", gap + "px 0px" );
				block.Style.Set( "flex-direction", "column" );
				block.Style.Width = Sandbox.UI.Length.Pixels( design.ImageWidth );
				if ( design.Get( "imageSide" ) == "Beside" && _lines.ChildrenCount > 0 ) block.Style.MaxWidth = Sandbox.UI.Length.Percent( 50 );
			}
			if ( Sample != "" ) SBChatPreview.Picture( block, design, Sample );
			else
			{
				Attachment = block.AddChild( new SBChatTrayTile( view, null, _media, true ) );
				if ( _extra is not null ) foreach ( var url in _extra ) block.AddChild( new SBChatTrayTile( view, null, url, true ) );
			}
		}
		if ( view.Previewing ) return;
		var tools = Panel.AddChild<Sandbox.UI.Panel>( "sb-chat-tools" );
		Literal( tools, Clock, "sb-chat-time" );
		if ( !string.IsNullOrEmpty( QuoteId ) && layout.Rich )
		{
			System.Action quote = () => view.Quote( this );
			tools.AddChild( new SuperuserIconButton( "reply", SuperuserLocale.Text( "Quote" ), "", quote ) ).AcceptsFocus = false;
		}
		System.Action copy = () => { view.SelectCopy( SBChatText.Body( Segments ) ); };
		tools.AddChild( new SuperuserIconButton( "copy", SuperuserLocale.Text( "Copy message" ), "Ctrl+C", copy ) ).AcceptsFocus = false;
	}

	// A label's baseline is its bottom edge. Measure the opening text by one line of the same font, so the name
	// beside it stays on the first line when the text wraps.
	void Lead()
	{
		foreach ( var line in _lines.Children )
		{
			if ( !line.HasClass( "sb-chat-line" ) ) continue;
			if ( line.ChildrenCount == 0 || !(line.GetChild( 0 ) is Sandbox.UI.Label text) ) return;
			var lead = line.AddChild<Sandbox.UI.Panel>( "chat-lead" );
			line.SetChildIndex( lead, 0 );
			Literal( lead.AddChild<Sandbox.UI.Panel>( "chat-strut" ), "I", text.Classes );
			text.Parent = lead;
			return;
		}
	}

	public void Author( Sandbox.UI.Label label )
	{
		if ( _view.PlainLook || Person is null ) return;
		if ( Person.Ink != "" ) Tint( label, Person.Ink, false );
		if ( Person.Glow != "" ) label.Style.Set( "text-shadow", "0px 0px 6px " + Person.Glow );
	}

	bool Include( SBChatSurface design, int part, bool fallback )
	{
		if ( !design.Enabled ) return fallback;
		var mine = Mine( _view );
		return design.Show( part, true, mine, Sender == "", Channel == "private", fallback )
			|| design.Show( part, false, mine, Sender == "", Channel == "private", fallback );
	}

	void RowPaint( Sandbox.UI.Panel panel, SBChatSurface design )
	{
		SBChatPaint.Apply( panel, design, SBChatSurface.Row );
		if ( _view.PlainLook || Person is null || Person.Fill == "" ) return;
		panel.Style.Set( "background-image", "none" );
		Tint( panel, Person.Fill, true );
	}

	public void Origin( Sandbox.UI.Panel parent )
	{
		if ( Name != "" ) Chip( parent, "Module: " + Name, "permissions" );
		else Chip( parent, SuperuserLocale.Text( "System" ), "info" );
	}

	void ProtectedLabel( Sandbox.UI.Panel parent )
	{
		var badge = Badge( parent, Channel == "private" || Channel == "" ? SuperuserLocale.Text( "Private" ) : Channel, ColorKey, "" );
		badge.AddClass( "chat-protected" );
	}

	void StartLine( SBChatLayout layout )
	{
		_line = _lines.AddChild<Sandbox.UI.Panel>( "sb-chat-line" );
		if ( layout.Surface.Columns )
		{
			var align = layout.Surface.Get( "align" );
			if ( layout.Surface.Get( "ownSide" ) == "true" && Mine( _view ) )
				align = align == "Right" ? "Left" : "Right";
			_line.Style.Set( "justify-content", align == "Centre" ? "center" : align == "Right" ? "flex-end" : "flex-start" );
			_line.Style.Set( "text-align", align == "Centre" ? "center" : align == "Right" ? "right" : "left" );
		}
		_line.Style.MinHeight = Sandbox.UI.Length.Pixels( layout.Size * 1.35f );
		_line.Style.RowGap = Sandbox.UI.Length.Pixels( layout.Spacing );
		Cost++;
	}

	void Body( SBChatView view, SBValue piece )
	{
		var layout = view.Layout;
		var split = (layout.Rich || layout.Media) && SBChatText.Field( piece, "clickCopy" ) == "" && SBChatText.Field( piece, "hover" ) == "";
		var parts = layout.Rich ? SBChatMarkdown.Parse( piece.Text ) : null;
		if ( parts is null )
		{
			Lines( view, piece, piece.Text, split );
			return;
		}
		Cost += parts.Count - 1;
		foreach ( var part in parts )
		{
			_format = part;
			Lines( view, piece, part.Text, split && !part.Code && !part.Quote );
		}
		_format = null;
	}

	// A break between two inline runs starts a new flex line too, even at a Markdown boundary.
	void Lines( SBChatView view, SBValue piece, string text, bool split )
	{
		int start = 0;
		while ( start < text.Length )
		{
			var end = text.IndexOf( '\n', start );
			var line = end < 0 ? text.Substring( start ) : text.Substring( start, end - start );
			if ( line != "" )
			{
				if ( _format is not null && _format.Quote ) _line.AddClass( "sb-chat-quote" );
				if ( !split ) Span( view, piece, line, "sb-chat-span" );
				else if ( _format is not null && _format.Url != "" ) Link( view, piece, _format.Url, line );
				else Inline( view, piece, line );
			}
			if ( end < 0 ) return;
			if ( _breaks < 5 ) { _breaks++; StartLine( view.Layout ); }
			start = end + 1;
		}
	}

	void Decorate( Sandbox.UI.Label label, SBValue piece )
	{
		label.SetClass( "strong", SBChatText.Field( piece, "bold" ) == "true" || _format is not null && _format.Bold );
		label.SetClass( "italic", SBChatText.Field( piece, "italic" ) == "true" || _format is not null && _format.Italic );
		if ( _format is null ) return;
		if ( _format.Underline ) label.AddClass( "underlined" );
		if ( _format.Strike ) label.AddClass( "strike" );
		if ( _format.Code ) label.AddClass( "inline-code" );
		if ( _format.Quote ) label.AddClass( "quoted" );
	}

	void Span( SBChatView view, SBValue piece, string text, string style )
	{
		var label = Literal( _line, text, style );
		if ( !view.Layout.Surface.Columns ) SBChatPaint.Apply( label, view.Layout.Surface, SBChatSurface.Body );
		if ( _format is null || !_format.Code ) Tint( label, SBChatText.Field( piece, "color" ), false );
		Decorate( label, piece );
		var hover = SBChatText.Field( piece, "hover" );
		var copy = SBChatText.Field( piece, "clickCopy" );
		if ( !view.Previewing && (hover != "" || copy != "") ) Bind( label, view, hover, copy );
	}

	// Only split recognized tokens. A single limit across spans bounds the controls a player can create.
	void Inline( SBChatView view, SBValue piece, string text )
	{
		var start = 0;
		var rich = view.Layout.Rich;
		for ( int i = 0; i < text.Length && _tokens < 16; i++ )
		{
			var c = text[i];
			string url = "";
			string emote = "";
			Connection player = null;
			var length = 0;
			if ( c == 'h' || c == 'H' )
			{
				url = SBMediaPolicy.Link( text, i );
				length = url.Length;
			}
			else if ( rich && c == '@' )
			{
				if ( view.Previewing && text.IndexOf( "@Alex", i ) == i )
				{
					if ( i > start ) Span( view, piece, text.Substring( start, i - start ), "sb-chat-span" );
					var mention = Literal( _line, "@Alex", "sb-chat-span sb-chat-mention" );
					SBChatPaint.Apply( mention, view.Layout.Surface, SBChatSurface.Mention );
					Panel.AddClass( "ping" );
					start = i + 5;
					i = start - 1;
					continue;
				}
				player = view.Mention( text, i );
				if ( player is not null ) length = view.MentionLength( text, i );
			}
			else if ( rich && c == ':' )
			{
				var end = i + 1;
				while ( end < text.Length && end - i <= 32 && (char.IsAsciiLetterOrDigit( text[end] ) || "_+-".IndexOf( text[end] ) >= 0) ) end++;
				if ( end <= i + 1 || end >= text.Length || text[end] != ':' ) continue;
				emote = text.Substring( i + 1, end - i - 1 ).ToLowerInvariant();
				if ( SBChatTray.Emote( emote ) == "" ) continue;
				length = end - i + 1;
			}
			else if ( rich && c > 127 )
			{
				length = SBChatTray.EmoteLength( text, i );
				if ( length > 0 ) emote = text.Substring( i, length );
			}
			if ( length == 0 ) continue;
			if ( i > start ) Span( view, piece, text.Substring( start, i - start ), "sb-chat-span" );
			if ( url != "" ) Link( view, piece, url );
			else if ( player is not null ) Ping( view, piece, player, text.Substring( i, length ) );
			else if ( !SBChatTray.AttachEmote( view, _line, emote ) ) Span( view, piece, text.Substring( i, length ), "sb-chat-span" );
			_tokens++;
			Cost += 4;
			start = i + length;
			i = start - 1;
		}
		if ( start < text.Length ) Span( view, piece, text.Substring( start ), "sb-chat-span" );
	}

	void Link( SBChatView view, SBValue piece, string url, string text = "" )
	{
		if ( !view.Previewing && (_media == "" || 1 + (_extra?.Count ?? 0) < view.Layout.Surface.ImageCount)
			&& view.Layout.Surface.Get( "part.17.when" ) != "Never" && SBMediaPolicy.Allowed( url, view.Layout ) )
		{
			if ( _media == "" ) _media = url;
			else { _extra ??= new List<string>(); _extra.Add( url ); }
			Cost += 8;
			if ( text == "" || text == url ) return;
		}
		if ( text == "" ) text = url;
		if ( !view.Layout.Rich || SBWebPolicy.Host( url ) == "" ) { Span( view, piece, text, "sb-chat-span" ); return; }
		var label = Literal( _line, text, "sb-chat-span sb-chat-link" );
		SBChatPaint.Apply( label, view.Layout.Surface, SBChatSurface.Link );
		Decorate( label, piece );
		if ( view.Previewing ) return;
		System.Action confirm = () => { view.LinkMenu( url ); };
		label.AddEventListener( "onclick", confirm );
	}

	void Ping( SBChatView view, SBValue piece, Connection player, string text )
	{
		var id = SuperuserHostState.PlayerId( player );
		var name = SBChatText.Clean( player.DisplayName, 64 );
		var mention = Literal( _line, text, "sb-chat-span sb-chat-mention" );
		Decorate( mention, piece );
		SBChatPaint.Apply( mention, view.Layout.Surface, SBChatSurface.Mention );
		if ( player == Connection.Local ) { Pinged = true; Panel.AddClass( "ping" ); }
		System.Action choose = () => { view.PlayerMenu( id, name ); };
		mention.AddEventListener( "onclick", choose );
	}

	public static Sandbox.UI.Label Literal( Sandbox.UI.Panel parent, string text, string style )
	{
		var label = parent.AddChild( new Sandbox.UI.Label( "", style ) );
		label.IsRich = false;
		label.Tokenize = false;
		label.Text = text;
		return label;
	}

	static void Bind( Sandbox.UI.Label label, SBChatView view, string hover, string copy )
	{
		var text = hover != "" ? hover : SuperuserLocale.Text( "Select to copy" );
		System.Action enter = () => { view.Hint( text ); };
		System.Action exit = () => { view.Hint( "" ); };
		label.AddEventListener( "onmouseover", enter );
		label.AddEventListener( "onmouseout", exit );
		if ( copy == "" ) return;
		label.AddClass( "copyable" );
		System.Action select = () => { view.SelectCopy( copy ); };
		label.AddEventListener( "onclick", select );
	}

	SuperuserChip Chip( Sandbox.UI.Panel parent, string text, string tone )
	{
		// Use the same font metrics as adjacent text, including custom chat fonts and sizes.
		var badge = SuperuserStatusBadge.Add( parent, text, tone );
		badge.Style.FontFamily = Panel.Style.FontFamily;
		badge.Style.FontSize = Panel.Style.FontSize;
		return badge;
	}

	SuperuserChip Badge( Sandbox.UI.Panel parent, string text, string color, string background )
	{
		var badge = Chip( parent, text, "" );
		badge.AddClass( "sb-chat-badge" );
		badge.SetClass( "neutral-fill", !SBChatLayout.Color( background ) );
		Tint( badge, color, false );
		Tint( badge, background, true );
		return badge;
	}

	// No interpolated styles or generated CSS. Semantic colors are scoped classes from the shared tokens.
	public static void Tint( Sandbox.UI.Panel panel, string value, bool background )
	{
		if ( !SBChatLayout.Color( value ) ) return;
		if ( value[0] == '#' )
		{
			var color = SuperuserColours.Parse( value );
			if ( background ) panel.Style.BackgroundColor = color;
			else if ( color.HasValue ) panel.Style.FontColor = color.Value.WithAlpha( 1f );
		}
		else panel.AddClass( (background ? "chat-fill-" : "chat-ink-") + value );
	}

	static void Gradient( Sandbox.UI.Panel parent, SBValue piece )
	{
		var from = SuperuserPrefixColor.ParseHex( SBChatText.Field( piece, "from" ) );
		var to = SuperuserPrefixColor.ParseHex( SBChatText.Field( piece, "to" ) );
		var text = piece.Text;
		var count = 0;
		for ( int i = 0; i < text.Length; i++ ) if ( !char.IsLowSurrogate( text[i] ) ) count++;
		var strip = parent.AddChild<Sandbox.UI.Panel>( "sb-chat-gradient" );
		var index = 0;
		for ( int i = 0; i < text.Length; i++ )
		{
			var pair = char.IsHighSurrogate( text[i] );
			var label = Literal( strip, text.Substring( i, pair ? 2 : 1 ), "sb-chat-glyph" );
			var color = SuperuserPrefixColor.Mix( from, to, index / (double)Math.Max( 1, count - 1 ) );
			label.Style.FontColor = new Color( (float)SuperuserPrefixColor.Red( color ), (float)SuperuserPrefixColor.Green( color ), (float)SuperuserPrefixColor.Blue( color ), 1f );
			if ( pair ) i++;
			index++;
		}
	}
}
