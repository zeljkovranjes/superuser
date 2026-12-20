/// <summary>Closed public data for ui.scoreboard. Neither permissions, hook identities, presets nor settings cross this boundary.</summary>
public sealed class SBScoreboardLayout
{
	public const int MaxWire = 16384;
	const string Fields = "title,columns,accent,density,sort,width,theme,mode,cursor,group,prefixes,left,right,search,friends,particles,height,padding,spacing,font,fontSize,weight,background,gradient,foreground,rowColor,borderColor,border,radius,shadow,blur,rowHeight,dim,header,footer,html,css";
	const string ColumnList = "avatar,name,prefix,rank,team,kills,deaths,ratio,ping,playtime,steamid,custom,mute,actions";
	public static string[] ColumnKeys() => ColumnList.Split( ',' );
	public string Title;
	public List<string> Columns = new List<string>();
	public string Accent;
	public string Density;
	public string Sort;
	public int Width;
	public string Theme;
	public string Mode;
	public string Cursor;
	public string Group;
	public string Prefixes;
	public string Left;
	public string Right;
	public bool Search;
	public bool Friends;
	public bool Particles;
	public int Height;
	public int Padding;
	public int Spacing;
	public string Font;
	public int FontSize;
	public int Weight;
	public string Background;
	public string Gradient;
	public string Foreground;
	public string RowColor;
	public string BorderColor;
	public int Border;
	public int Radius;
	public int Shadow;
	public int Blur;
	public int RowHeight;
	public int Dim;
	public string Header;
	public string Footer;
	public string Html;
	public string Css;
	public SBMarkup Markup { get; private set; }
	string _parsedHtml;
	string _parsedCss;

	public static SBMarkupSchema Schema() => new SBMarkupSchema( "title,server,map,count,max,header,footer", "header,columns,search,footer",
		"name,rank,kills,deaths,ping,playtime,team,steamid,ratio,custom", "avatar,prefix,friend,mute,actions,name,cells,columns" ) { ExclusiveRowSlot = "columns" };

	// The unmodified board can be drawn by the gamemode itself. Project its Superuser
	// layout into editable slots without replacing that fast path just by reading it.
	public const string VisualHtml = "<main>\n  <slot name=\"header\"/>\n  <section>\n    <slot name=\"search\"/>\n    <slot name=\"columns\"/>\n    <rows>\n      <div class=\"player\"><slot name=\"columns\"/></div>\n    </rows>\n  </section>\n  <slot name=\"footer\"/>\n</main>";

	public string Source( bool html )
	{
		if ( Html != "" || Css != "" ) return html ? Html : Css;
		if ( html ) return VisualHtml;
		var surface = Theme == "custom" ? "" : "\n  background-color: #191e20ed;";
		var ink = Theme == "custom" ? Foreground : "#dbe1df";
		// Padding above the markup limit stays on the outer visual frame.
		var padding = Padding <= 32 ? "  padding: 0;\n" : "";
		var inset = Padding <= 32 ? "  padding: " + Padding + "px;\n" : "";
		return "main {\n  flex-direction: column;\n" + padding + "  color: " + ink + ";\n  font-size: " + FontSize + "px;\n}\n\n"
			+ "section {\n  flex-direction: column;\n" + inset + "  flex-shrink: 1;" + surface + "\n}\n\n"
			+ "rows {\n  gap: " + Spacing + "px;\n}\n\n"
			+ ".player {\n  align-items: center;\n  min-height: " + Math.Max( RowHeight, FontSize + 8 ) + "px;\n}";
	}

	public SBScoreboardLayout Copy()
	{
		var copy = new SBScoreboardLayout
		{
			Title = Title, Accent = Accent, Density = Density, Sort = Sort, Width = Width, Theme = Theme,
			Mode = Mode, Cursor = Cursor, Group = Group, Prefixes = Prefixes, Left = Left, Right = Right,
			Search = Search, Friends = Friends, Particles = Particles, Height = Height, Padding = Padding,
			Spacing = Spacing, Font = Font, FontSize = FontSize, Weight = Weight, Background = Background,
			Gradient = Gradient, Foreground = Foreground, RowColor = RowColor, BorderColor = BorderColor,
			Border = Border, Radius = Radius, Shadow = Shadow, Blur = Blur, RowHeight = RowHeight, Dim = Dim,
			Header = Header, Footer = Footer, Html = Html, Css = Css, Markup = Markup, _parsedHtml = _parsedHtml, _parsedCss = _parsedCss
		};
		copy.Columns.AddRange( Columns );
		return copy;
	}

	static int Number( SBViewWire view, string key, int value, int position = -1 )
	{
		var text = view.Arg( key, position, value.ToString() );
		if ( !SuperuserArgumentParser.IsInteger( text ) || text.Length > 5 ) throw new Exception( "Use a whole number for " + key + "." );
		return (int)SuperuserArgumentParser.ReadInteger( text );
	}

	public static bool Option( SBView spec, string key, bool fallback )
	{
		if ( !spec.Args.ContainsKey( key ) ) return fallback;
		var value = spec.Args[key];
		if ( value != "true" && value != "false" ) throw new Exception( "Use true or false for " + key + "." );
		return value == "true";
	}

	public static SBScoreboardLayout Build( SBView spec )
	{
		if ( spec.Kind != "ui.scoreboard" && spec.Kind != "ui.layoutPreset" ) throw new Exception( "Expected a roster layout." );
		var view = new SBViewWire { Spec = spec };
		var board = new SBScoreboardLayout();
		board.Title = view.Arg( "title", 0, "" );
		board.Theme = view.Arg( "theme", -1, "custom" );
		var native = board.Theme != "custom";
		var columns = view.Arg( "columns", 1, native ? "avatar,name,kills,deaths,ping,mute" : "avatar,name,rank,ping" );
		if ( columns.Length > 512 ) throw new Exception( "The column list is too long." );
		foreach ( var part in columns.Split( ',' ) ) board.Columns.Add( part.Trim() );
		board.Accent = view.Arg( "accent", 2, "#79d9cc" );
		board.Density = view.Arg( "density", 3, "cozy" );
		board.Sort = view.Arg( "sort", 4, native ? "native" : "name" );
		board.Width = Number( view, "width", native ? 700 : 680, 5 );
		board.Mode = view.Arg( "mode", -1, "hold" );
		board.Cursor = view.Arg( "cursor", -1, "auto" );
		board.Group = view.Arg( "group", -1, "none" );
		board.Prefixes = view.Arg( "prefixes", -1, "auto" );
		board.Left = view.Arg( "left", -1, "card" );
		board.Right = view.Arg( "right", -1, "menu" );
		board.Search = Option( spec, "search", false );
		board.Friends = Option( spec, "friends", false );
		board.Particles = Option( spec, "particles", false );
		board.Height = Number( view, "height", 690 );
		board.Padding = Number( view, "padding", 8 );
		board.Spacing = Number( view, "spacing", 2 );
		board.Font = view.Arg( "font", -1, "Inter" );
		board.FontSize = Number( view, "fontSize", 13 );
		board.Weight = Number( view, "weight", 600 );
		board.Background = view.Arg( "background", -1, "#191a1e" );
		board.Gradient = view.Arg( "gradient", -1, "" );
		board.Foreground = view.Arg( "foreground", -1, "#f0f1f3" );
		board.RowColor = view.Arg( "rowColor", -1, "#22242a" );
		board.BorderColor = view.Arg( "borderColor", -1, "#383e47" );
		board.Border = Number( view, "border", 0 );
		board.Radius = Number( view, "radius", 8 );
		board.Shadow = Number( view, "shadow", 0 );
		board.Blur = Number( view, "blur", 6 );
		board.RowHeight = Number( view, "rowHeight", board.Density == "compact" ? 32 : 40 );
		board.Dim = Number( view, "dim", 0 );
		board.Header = view.Arg( "header", -1, "" );
		board.Footer = view.Arg( "footer", -1, "" );
		board.Html = view.Arg( "html", -1, "" );
		board.Css = view.Arg( "css", -1, "" );
		board.Validate();
		return board;
	}

	public static SBScoreboardLayout From( SBView spec )
	{
		try { return Build( spec ); }
		catch ( Exception ) { return null; }
	}

	static bool In( string options, string value ) => !string.IsNullOrEmpty( value ) && !value.Contains( ',' ) && options.Contains( "," + value + "," );
	static void Choice( string key, string value, string options )
	{
		if ( !In( options, value ) ) throw new Exception( "Unsupported " + key + "." );
	}

	static void Range( string key, int value, int low, int high )
	{
		if ( value < low || value > high ) throw new Exception( key + " must be between " + low + " and " + high + "." );
	}

	static void Text( string key, string value, int limit )
	{
		if ( value is null || SBChatText.Clean( value, limit ) != value ) throw new Exception( key + " must fit on one line, up to " + limit + " characters." );
	}

	static void Color( string key, string value )
	{
		if ( SuperuserPrefixColor.ParseHex( value ) < 0 || key != "Accent" && value.Length != 7 ) throw new Exception( key + " must be a hex color, e.g. #79d9cc." );
	}

	static bool Binds( SBMarkupNode node, string field )
	{
		if ( node.Parts is not null )
			for ( int i = 1; i < node.Parts.Count; i += 2 ) if ( node.Parts[i] == field ) return true;
		if ( node.Children is not null )
			foreach ( var child in node.Children ) if ( Binds( child, field ) ) return true;
		return false;
	}

	public bool Uses( string field )
	{
		if ( Sort == field || Markup is not null && Binds( Markup.Row, field ) ) return true;
		var prefix = field + ":";
		foreach ( var column in Columns ) if ( column == field || column.StartsWith( prefix ) ) return true;
		return false;
	}

	public void Validate()
	{
		if ( string.IsNullOrWhiteSpace( Title ) ) throw new Exception( "Enter a title or use {server}." );
		Text( "Title", Title, 80 );
		Text( "Header", Header, 128 );
		Text( "Footer", Footer, 128 );
		if ( Columns.Count == 0 ) throw new Exception( "Choose at least one column." );
		var used = new HashSet<string>();
		foreach ( var column in Columns )
		{
			var split = column.IndexOf( ':' );
			var id = split < 0 ? column : column.Substring( 0, split );
			if ( !In( "," + ColumnList + ",", id ) || !used.Add( id ) ) throw new Exception( "Use each supported column at most once." );
			if ( split < 0 ) continue;
			var caption = column.Substring( split + 1 );
			if ( string.IsNullOrWhiteSpace( caption ) || caption.Contains( ',' ) || caption.Contains( ':' ) || caption.Trim() != caption ) throw new Exception( "Enter a short column heading without commas or colons." );
			Text( "Column heading", caption, 24 );
		}
		Choice( "theme", Theme, ",native,sandbox,custom," );
		Choice( "density", Density, ",compact,cozy," );
		Choice( "sort", Sort, ",native,name,prefix,rank,kills,deaths,ping,team,playtime,steamid,ratio,custom," );
		Choice( "input mode", Mode, ",hold,toggle,tap," );
		Choice( "cursor mode", Cursor, ",auto,right,smart," );
		Choice( "group", Group, ",none,team,rank,friends," );
		Choice( "prefix mode", Prefixes, ",auto,rank,plain," );
		Choice( "left click", Left, ",card,menu,profile,none," );
		Choice( "right click", Right, ",card,menu,profile,none," );
		Choice( "font", Font, ",Inter,Roboto,Poppins,Arial,Consolas," );
		Color( "Accent", Accent );
		Color( "Background", Background );
		if ( Gradient != "" ) Color( "Gradient", Gradient );
		Color( "Text color", Foreground );
		Color( "Row color", RowColor );
		Color( "Border color", BorderColor );
		Range( "Width", Width, 320, 1600 );
		Range( "Height", Height, 200, 1200 );
		Range( "Padding", Padding, 0, 40 );
		Range( "Spacing", Spacing, 0, 24 );
		Range( "Font size", FontSize, 10, 32 );
		Range( "Font weight", Weight, 100, 900 );
		Range( "Border", Border, 0, 8 );
		Range( "Radius", Radius, 0, 40 );
		Range( "Shadow", Shadow, 0, 48 );
		Range( "Blur", Blur, 0, 24 );
		Range( "Row height", RowHeight, 24, 96 );
		Range( "Dimming", Dim, 0, 90 );
		if ( Html == "" )
		{
			Markup = null;
			if ( Css != "" ) throw new Exception( "Add an HTML template before styling it with CSS." );
			return;
		}
		if ( Markup is null || Html != _parsedHtml || Css != _parsedCss )
		{
			Markup = SBMarkup.Parse( Html, Css, Schema() );
			_parsedHtml = Html;
			_parsedCss = Css;
		}
		if ( Markup.Error != "" ) throw new Exception( Markup.Error );
	}

	public JsonObject Export()
	{
		Validate();
		var json = new JsonObject();
		json["title"] = JsonValue.Create( Title );
		json["columns"] = JsonValue.Create( string.Join( ",", Columns ) );
		json["accent"] = JsonValue.Create( Accent );
		json["density"] = JsonValue.Create( Density );
		json["sort"] = JsonValue.Create( Sort );
		json["width"] = JsonValue.Create( Width.ToString() );
		json["theme"] = JsonValue.Create( Theme );
		json["mode"] = JsonValue.Create( Mode );
		json["cursor"] = JsonValue.Create( Cursor );
		json["group"] = JsonValue.Create( Group );
		json["prefixes"] = JsonValue.Create( Prefixes );
		json["left"] = JsonValue.Create( Left );
		json["right"] = JsonValue.Create( Right );
		json["search"] = JsonValue.Create( Search ? "true" : "false" );
		json["friends"] = JsonValue.Create( Friends ? "true" : "false" );
		json["particles"] = JsonValue.Create( Particles ? "true" : "false" );
		json["height"] = JsonValue.Create( Height.ToString() );
		json["padding"] = JsonValue.Create( Padding.ToString() );
		json["spacing"] = JsonValue.Create( Spacing.ToString() );
		json["font"] = JsonValue.Create( Font );
		json["fontSize"] = JsonValue.Create( FontSize.ToString() );
		json["weight"] = JsonValue.Create( Weight.ToString() );
		json["background"] = JsonValue.Create( Background );
		json["gradient"] = JsonValue.Create( Gradient );
		json["foreground"] = JsonValue.Create( Foreground );
		json["rowColor"] = JsonValue.Create( RowColor );
		json["borderColor"] = JsonValue.Create( BorderColor );
		json["border"] = JsonValue.Create( Border.ToString() );
		json["radius"] = JsonValue.Create( Radius.ToString() );
		json["shadow"] = JsonValue.Create( Shadow.ToString() );
		json["blur"] = JsonValue.Create( Blur.ToString() );
		json["rowHeight"] = JsonValue.Create( RowHeight.ToString() );
		json["dim"] = JsonValue.Create( Dim.ToString() );
		json["header"] = JsonValue.Create( Header );
		json["footer"] = JsonValue.Create( Footer );
		json["html"] = JsonValue.Create( Html );
		json["css"] = JsonValue.Create( Css );
		return json;
	}

	public string Encode()
	{
		var text = Export().ToJsonString();
		if ( text.Length > MaxWire ) throw new Exception( "The exported layout exceeds 16 KiB. Shorten the template or styles." );
		return text;
	}

	public static SBScoreboardLayout Import( JsonObject json )
	{
		SuperuserJson.Fields( json, Fields, "layout" );
		var spec = new SBView { Kind = "ui.scoreboard" };
		foreach ( var key in Fields.Split( ',' ) ) spec.Args[key] = SuperuserJson.Text( json, key, key == "html" || key == "css" ? 4096 : 512, "layout" );
		var result = Build( spec );
		result.Encode();
		return result;
	}

	public static SBScoreboardLayout Parse( string wire )
	{
		if ( string.IsNullOrEmpty( wire ) || wire.Length > MaxWire ) throw new Exception( "Use a layout export of up to 16 KiB." );
		return Import( SuperuserJson.Parse( wire ) );
	}

	public static SBScoreboardLayout Read( string wire )
	{
		if ( string.IsNullOrEmpty( wire ) ) return null;
		try { return Parse( wire ); }
		catch ( Exception ) { return null; }
	}
}
