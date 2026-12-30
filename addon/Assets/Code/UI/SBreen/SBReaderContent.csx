/// <summary>One native document surface for the reader and the local preview. Theme declarations stop at its edges.</summary>
public sealed class SBReaderContent
{
	public Sandbox.UI.Panel Scroll;
	public Sandbox.UI.Panel Body;
	public Color Accent;
	public List<string> Images;
	public string Origin;
	SBReaderStyle _style;
	Sandbox.UI.Panel _article;
	Color _text;
	Color _heading;

	public void Build( Sandbox.UI.Panel parent, SBReaderStyle style, string title )
	{
		_style = style;
		Scroll = parent.AddChild<Sandbox.UI.Panel>( "document-scroll superuser-scroll" );
		Scroll.CanDragScroll = false;
		var inside = Scroll;
		if ( style is not null )
		{
			_text = SuperuserColours.Parse( style.Foreground ) ?? Color.White;
			_heading = SuperuserColours.Parse( style.Heading ) ?? Color.White;
			Scroll.Style.BackgroundColor = SuperuserColours.Parse( style.Background );
			if ( style.BannerImage != "" || style.Gradient != "" ) Hero( style );
			inside = Scroll.AddChild<Sandbox.UI.Panel>( "document-article" );
			inside.Style.Set( "padding", style.Padding + "px" );
			inside.Style.Set( "gap", style.Spacing + "px" );
			if ( style.Banner != "" ) Line( inside, "document-eyebrow", style.Banner, Accent, 12 );
			if ( style.ShowTitle ) Line( inside, "document-title", title, _heading, style.TitleSize );
			if ( style.Subtitle != "" ) Line( inside, "document-subtitle", style.Subtitle, _text, style.FontSize );
		}
		_article = inside;
	}

	public void Reset()
	{
		Scroll.ScrollOffset = Vector2.Zero;
		// Local HTML may style its body. Do not carry that formatting into the next tab or relay result.
		if ( Body is not null ) Body.Delete( true );
		Body = _article.AddChild<Sandbox.UI.Panel>( "sb-content" );
		if ( _style is not null ) Body.Style.Set( "gap", _style.Spacing + "px" );
	}

	void Hero( SBReaderStyle style )
	{
		var hero = Scroll.AddChild<Sandbox.UI.Panel>( "document-hero" );
		hero.Style.BackgroundColor = SuperuserColours.Parse( style.Surface );
		var path = style.BannerImage.TrimStart( '/' );
		var image = path != "" && FileSystem.Mounted.FileExists( path );
		if ( image ) hero.Style.SetBackgroundImage( path );
		if ( style.Gradient != "" || !image )
		{
			var wash = hero.AddChild<Sandbox.UI.Panel>( "document-wash" );
			var from = style.Gradient == "" ? SuperuserColours.Hex( Accent ) : style.Gradient;
			wash.Style.Set( "background-image", "linear-gradient(110deg, " + from + ", " + style.Surface + ")" );
			if ( image ) wash.Style.Opacity = 0.42f;
		}
	}

	void Line( Sandbox.UI.Panel parent, string kind, string text, Color color, int size )
	{
		var label = SBRegistryRow.Plain( parent, kind + " document-line", text );
		label.Style.FontColor = color;
		label.Style.FontSize = Sandbox.UI.Length.Pixels( size );
		label.Style.FontFamily = SuperuserLocale.HasCjkCharacters( text ) ? "Superuser CJK" : _style.Font;
		label.Style.Set( "text-align", _style.Alignment );
	}

	void Format( Sandbox.UI.Label label )
	{
		var row = label.Parent;
		var heading = row.HasClass( "sb-h1" ) ? 1 : row.HasClass( "sb-h2" ) ? 2 : row.HasClass( "sb-h3" ) ? 3
			: row.HasClass( "sb-h4" ) ? 4 : row.HasClass( "sb-h5" ) ? 5 : row.HasClass( "sb-h6" ) ? 6 : 0;
		// Inline formatting already passed the document parser; do not overwrite its explicit choices.
		if ( label.Style.FontColor is null ) label.Style.FontColor = label.HasClass( "sb-site-link" ) ? Accent : heading > 0 ? _heading : _text;
		if ( label.Style.FontSize is null )
		{
			var size = _style.FontSize;
			if ( heading > 0 ) size = Math.Max( size, _style.TitleSize - (heading - 1) * 3 );
			if ( label.HasClass( "md-sup" ) || label.HasClass( "md-sub" ) ) size = Math.Max( 10, size * 3 / 4 );
			label.Style.FontSize = Sandbox.UI.Length.Pixels( size );
		}
		// A quarter of the text's size, in pixels: the engine scales an em margin twice
		if ( label.HasClass( "sb-word-gap" ) && label.Style.MarginLeft is null )
			label.Style.MarginLeft = Sandbox.UI.Length.Pixels( label.Style.FontSize.Value.GetPixels( 0f ) * 0.25f );
		if ( !label.HasClass( "sb-code" ) && string.IsNullOrEmpty( label.Style.FontFamily ) )
			label.Style.FontFamily = SuperuserLocale.HasCjkCharacters( label.Text ) ? "Superuser CJK" : _style.Font;
		if ( label.Style.TextAlign is null ) label.Style.Set( "text-align", _style.Alignment );
	}

	public bool Render( string text, string format, System.Action<string> link, bool local )
	{
		if ( string.IsNullOrWhiteSpace( text ) || text.Length > SBVm.MaximumText ) return false;
		if ( format == "html" && local ) SBHtmlRender.Local( Body, text, link );
		else if ( format == "html" ) SBHtmlRender.Render( Body, text, link );
		else if ( format == "markdown" ) new SBMarkdownView().Draw( Body, text, link, Images, local ? "" : Origin );
		else if ( format == "text" || format == "json" ) SBRegistryRow.Plain( Body, "sb-copy", text );
		var readable = false;
		foreach ( var child in Body.Descendants )
		{
			if ( child is Sandbox.UI.Label label )
			{
				if ( !string.IsNullOrWhiteSpace( label.Text ) ) readable = true;
				if ( _style is not null && (label.HasClass( "sb-code" ) || label.HasClass( "sb-copy" )) ) Format( label );
			}
			else if ( _style is not null && child.HasClass( "sb-divider" ) )
			{
				if ( !_style.ShowDividers ) child.Style.Display = Sandbox.UI.DisplayMode.None;
				else child.Style.BackgroundColor = _text.WithAlpha( 0.14f );
			}
			else if ( _style is not null && child.HasClass( "sb-paragraph" ) && child.Style.JustifyContent is null )
				child.Style.Set( "justify-content", _style.Alignment == "left" ? "flex-start" : _style.Alignment == "right" ? "flex-end" : "center" );
		}
		// Rules, empty headings or malformed server HTML are not a reason to discard a usable local fallback.
		if ( !readable ) Body.DeleteChildren( true );
		return readable;
	}
}
