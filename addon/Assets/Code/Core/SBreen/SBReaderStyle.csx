/// <summary>Portable page presentation. Never carries CSS, destinations, permission state or security chrome.</summary>
public sealed class SBReaderStyle
{
	public const int Limit = 1800;
	public string Accent = "#79d9cc";
	public string Background = "#121316";
	public string Surface = "#191a1e";
	public string Foreground = "#f0f1f3";
	public string Heading = "#ffffff";
	public string Font = "Gothic A1";
	public string Alignment = "left";
	public string Navigation = "sidebar";
	public string Accept = "Accept & Play";
	public string Banner = "";
	public string Subtitle = "";
	public string Footer = "";
	public string BannerImage = "";
	public string Gradient = "";
	public string CopyLabel = "";
	public string CopyText = "";
	public int Width = 880;
	public int Height = 580;
	public int Padding = 16;
	public int Radius = 14;
	public int FontSize = 14;
	public int TitleSize = 26;
	public int Spacing = 8;
	public int Dim = 72;
	public int Blur = 8;
	public int Shadow = 32;
	public bool ShowTitle = true;
	public bool ShowDividers = true;
	public bool MatchTheme = true;
	public bool HideToday = true;

	// Drafts can temporarily be invalid (for example a half-typed banner path). Don't serialize them to copy them.
	public SBReaderStyle Copy()
	{
		return new SBReaderStyle
		{
			Accent = Accent, Background = Background, Surface = Surface, Foreground = Foreground, Heading = Heading,
			Font = Font, Alignment = Alignment, Navigation = Navigation, Accept = Accept, Banner = Banner, Subtitle = Subtitle,
			Footer = Footer, BannerImage = BannerImage, Gradient = Gradient, CopyLabel = CopyLabel, CopyText = CopyText,
			Width = Width, Height = Height, Padding = Padding, Radius = Radius, FontSize = FontSize, TitleSize = TitleSize,
			Spacing = Spacing, Dim = Dim, Blur = Blur, Shadow = Shadow, ShowTitle = ShowTitle, ShowDividers = ShowDividers,
			MatchTheme = MatchTheme, HideToday = HideToday
		};
	}

	static void Colour( string value )
	{
		if ( value is null || value.Length != 7 || SuperuserPrefixColor.ParseHex( value ) < 0 )
			throw new Exception( "Reader colors must be opaque #rrggbb values." );
	}

	static void Caption( string name, string value, int maximum )
	{
		if ( value is null || SBChatText.Clean( value, maximum ) != value )
			throw new Exception( name + " must be a single line of up to " + maximum + " characters without hidden controls." );
	}

	// Images are packaged assets only. In particular, no protocol, network share, query, traversal or URL escapes.
	static bool LocalImage( string path )
	{
		if ( string.IsNullOrEmpty( path ) || path.Length > 128 || path.Contains( "//" ) ) return false;
		var dot = path.IndexOf( '.' );
		if ( dot <= 0 || path[dot - 1] == '/' ) return false;
		for ( var i = 0; i < dot; i++ )
			if ( !char.IsAsciiLetterOrDigit( path[i] ) && path[i] != '-' && path[i] != '_' && path[i] != '/' ) return false;
		var extension = path.Substring( dot ).ToLowerInvariant();
		return extension == ".png" || extension == ".jpg" || extension == ".jpeg" || extension == ".webp";
	}

	static void Range( string name, int value, int low, int high )
	{
		if ( value < low || value > high ) throw new Exception( name + " must be between " + low + " and " + high + "." );
	}

	public void Validate()
	{
		Colour( Accent ); Colour( Background ); Colour( Surface ); Colour( Foreground ); Colour( Heading );
		if ( Gradient != "" ) Colour( Gradient );
		if ( Font != "Inter" && Font != "Roboto Mono" && Font != "Gothic A1" ) throw new Exception( "Unknown reader font." );
		if ( Alignment != "left" && Alignment != "center" && Alignment != "right" ) throw new Exception( "Unknown reader alignment." );
		if ( Navigation != "sidebar" && Navigation != "tabs" && Navigation != "canvas" ) throw new Exception( "Unknown reader layout." );
		if ( BannerImage != "" && !LocalImage( BannerImage ) ) throw new Exception( "Use a local PNG, JPG or WebP asset path, up to 128 characters." );
		Caption( "Accept label", Accept, 26 );
		if ( string.IsNullOrWhiteSpace( Accept ) ) throw new Exception( "Enter an accept label." );
		Caption( "Banner", Banner, 48 ); Caption( "Subtitle", Subtitle, 90 ); Caption( "Footer", Footer, 64 );
		Caption( "Copy label", CopyLabel, 26 ); Caption( "Copy text", CopyText, 256 );
		Range( "Width", Width, 420, 1320 ); Range( "Height", Height, 360, 950 );
		Range( "Padding", Padding, 8, 52 ); Range( "Corner radius", Radius, 0, 32 );
		Range( "Font size", FontSize, 12, 24 ); Range( "Title size", TitleSize, 18, 46 );
		Range( "Spacing", Spacing, 0, 24 ); Range( "Dimming", Dim, 0, 90 );
		Range( "Blur", Blur, 0, 24 ); Range( "Shadow", Shadow, 0, 48 );
	}

	public string Encode()
	{
		Validate();
		var obj = new JsonObject();
		obj["accent"] = JsonValue.Create( Accent ); obj["background"] = JsonValue.Create( Background );
		obj["surface"] = JsonValue.Create( Surface ); obj["foreground"] = JsonValue.Create( Foreground );
		obj["heading"] = JsonValue.Create( Heading ); obj["font"] = JsonValue.Create( Font );
		obj["alignment"] = JsonValue.Create( Alignment ); obj["navigation"] = JsonValue.Create( Navigation );
		obj["accept"] = JsonValue.Create( Accept ); obj["banner"] = JsonValue.Create( Banner );
		obj["subtitle"] = JsonValue.Create( Subtitle ); obj["footer"] = JsonValue.Create( Footer );
		obj["image"] = JsonValue.Create( BannerImage ); obj["gradient"] = JsonValue.Create( Gradient );
		obj["copyLabel"] = JsonValue.Create( CopyLabel ); obj["copyText"] = JsonValue.Create( CopyText );
		obj["width"] = JsonValue.Create( Width ); obj["height"] = JsonValue.Create( Height );
		obj["padding"] = JsonValue.Create( Padding ); obj["radius"] = JsonValue.Create( Radius );
		obj["fontSize"] = JsonValue.Create( FontSize ); obj["titleSize"] = JsonValue.Create( TitleSize );
		obj["spacing"] = JsonValue.Create( Spacing ); obj["dim"] = JsonValue.Create( Dim );
		obj["blur"] = JsonValue.Create( Blur ); obj["shadow"] = JsonValue.Create( Shadow );
		obj["showTitle"] = JsonValue.Create( ShowTitle ); obj["showDividers"] = JsonValue.Create( ShowDividers );
		obj["matchTheme"] = JsonValue.Create( MatchTheme ); obj["hideToday"] = JsonValue.Create( HideToday );
		var text = obj.ToJsonString();
		if ( text.Length > Limit ) throw new Exception( "Reader style exceeds 1800 characters. Shorten the captions or copy text." );
		return text;
	}

	public static SBReaderStyle Read( string json )
	{
		var style = new SBReaderStyle();
		if ( string.IsNullOrEmpty( json ) ) return style;
		if ( json.Length > Limit ) throw new Exception( "Reader style exceeds 1800 characters." );
		var obj = SuperuserJson.Parse( json );
		SuperuserJson.Fields( obj, "accent,background,surface,foreground,heading,font,alignment,navigation,accept,banner,subtitle,footer,image,gradient,copyLabel,copyText,width,height,padding,radius,fontSize,titleSize,spacing,dim,blur,shadow,showTitle,showDividers,matchTheme,hideToday", "Reader style" );
		style.Accent = obj["accent"].GetValue<string>(); style.Background = obj["background"].GetValue<string>();
		style.Surface = obj["surface"].GetValue<string>(); style.Foreground = obj["foreground"].GetValue<string>();
		style.Heading = obj["heading"].GetValue<string>(); style.Font = obj["font"].GetValue<string>();
		style.Alignment = obj["alignment"].GetValue<string>(); style.Navigation = obj["navigation"].GetValue<string>();
		style.Accept = obj["accept"].GetValue<string>(); style.Banner = obj["banner"].GetValue<string>();
		style.Subtitle = obj["subtitle"].GetValue<string>(); style.Footer = obj["footer"].GetValue<string>();
		style.BannerImage = obj["image"].GetValue<string>(); style.Gradient = obj["gradient"].GetValue<string>();
		style.CopyLabel = obj["copyLabel"].GetValue<string>(); style.CopyText = obj["copyText"].GetValue<string>();
		style.Width = obj["width"].GetValue<int>(); style.Height = obj["height"].GetValue<int>();
		style.Padding = obj["padding"].GetValue<int>(); style.Radius = obj["radius"].GetValue<int>();
		style.FontSize = obj["fontSize"].GetValue<int>(); style.TitleSize = obj["titleSize"].GetValue<int>();
		style.Spacing = obj["spacing"].GetValue<int>(); style.Dim = obj["dim"].GetValue<int>();
		style.Blur = obj["blur"].GetValue<int>(); style.Shadow = obj["shadow"].GetValue<int>();
		style.ShowTitle = obj["showTitle"].GetValue<bool>(); style.ShowDividers = obj["showDividers"].GetValue<bool>();
		style.MatchTheme = obj["matchTheme"].GetValue<bool>(); style.HideToday = obj["hideToday"].GetValue<bool>();
		style.Validate();
		return style;
	}
}
