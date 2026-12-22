/// <summary>Public presentation fields only. Channel permissions, player assignments and draft data stay on the host.</summary>
public sealed class SBChatSurface
{
	public const int Avatar = 0, Name = 1, Tag = 2, Time = 3, Channel = 4, Body = 5, Row = 6, Panel = 7, Header = 8,
		List = 9, Input = 10, Send = 11, Tray = 12, Scroll = 13, Mention = 14, Link = 15, Unread = 16, Picture = 17;
	public const string Order = "4,0,2,1,3,5";
	const string Fields = "position,x,y,newest,inputSide,avatarSide,avatarSize,flow,align,ownSide,nameWidth,tagWidth,channelWidth,timeWidth,bubble,order,gap,distribute,prefix,clock,traySide,trayFlow,enter,exit,duration,sound,pingSound,gifs,images,picker,reactions,imageWidth,imageHeight,imageFit,imageGap,imageSide,imageAlign,imageCount,playback,still,enlarge,collapse";
	const string PartFields = "when,font,size,weight,ink,fill,end,angle,opacity,edge,border,radius,padding,space,shadow,glow,blur";
	static readonly string[] Options = Fields.Split( ',' );
	static readonly string[] Properties = PartFields.Split( ',' );
	readonly Dictionary<string, string> _args;
	SBChatPartStyle[] _styles;
	public SBChatPartStyle Style( int part )
	{
		_styles ??= new SBChatPartStyle[Picture + 1];
		if ( _styles[part] is null ) _styles[part] = new SBChatPartStyle( this, part );
		return _styles[part];
	}
	public bool Enabled;
	public bool Columns;
	public bool NewestFirst;
	public bool Reactions;
	public bool Gifs;
	public bool Images;
	public bool CustomPicture;
	public int ImageCount;
	public int ImageWidth;
	public int ImageHeight;
	public int[] Parts;

	public SBChatSurface( SBView spec )
	{
		_args = spec.Args;
		Enabled = _args.ContainsKey( "surface" );
		NewestFirst = Get( "newest" ) == "Top";
		Reactions = Get( "reactions" ) != "false";
		Gifs = Get( "gifs" ) != "false";
		Images = Get( "images" ) != "false";
		ImageCount = Number( "imageCount", 1, 1, 4 );
		ImageWidth = Number( "imageWidth", 240, 48, 640 );
		ImageHeight = Number( "imageHeight", 180, 40, 360 );
		if ( !Enabled ) return;
		CustomPicture = ImageWidth != 240 || ImageHeight != 180 || ImageCount != 1 || Get( "imageFit" ) == "Crop"
			|| Get( "imageSide" ) == "Beside" || Get( "imageAlign" ) == "Right" || Get( "imageAlign" ) == "Centre"
			|| Number( "imageGap", 2, 0, 20 ) != 2 || Get( "collapse" ) == "true" || Styled( Picture );
		var order = Get( "order" );
		Parts = Parse( order ) ?? Parse( Order );
		Columns = Get( "flow" ) != "Original" || Get( "align" ) != "Left" || Get( "avatarSide" ) != "In order"
			|| Get( "distribute" ) == "true" || Number( "gap", 4, 0, 16 ) != 4
			|| Get( "ownSide" ) == "true" || Get( "bubble" ) == "true" || order != Order
			|| Number( "nameWidth", 0, 0, 300 ) > 0 || Number( "tagWidth", 0, 0, 300 ) > 0 || Number( "timeWidth", 0, 0, 300 ) > 0
			|| Number( "channelWidth", 0, 0, 300 ) > 0 || Get( "imageSide" ) == "Beside";
	}

	public static string Key( int part ) => "part." + part + ".";
	public bool Styled( int part )
	{
		var key = Key( part );
		foreach ( var option in _args.Keys ) if ( option.StartsWith( key ) ) return true;
		return false;
	}

	public string Get( string key )
	{
		if ( _args.ContainsKey( key ) ) return _args[key];
		switch ( key )
		{
			case "position": return "Platform";
			case "avatarSide": return "In order";
			case "order": return Order;
			case "flow": return "Original";
			case "align": return "Left";
			case "prefix": return "Active tag";
		}
		return key.EndsWith( ".when" ) ? "Default" : key.EndsWith( ".font" ) ? "Inherit" : "";
	}
	public int Number( string key, int fallback, int min, int max )
	{
		var text = Get( key );
		return SuperuserArgumentParser.IsNumber( text ) ? (int)Math.Clamp( SuperuserArgumentParser.ReadNumber( text ), min, max ) : fallback;
	}

	public static int[] Parse( string order )
	{
		if ( order.Length != 11 ) return null;
		var parts = new int[6];
		var used = 0;
		for ( int i = 0; i < 6; i++ )
		{
			var part = order[i * 2] - '0';
			if ( part < 0 || part > Body || (used & (1 << part)) != 0 || i > 0 && order[i * 2 - 1] != ',' ) return null;
			used |= 1 << part;
			parts[i] = part;
		}
		return parts;
	}

	public bool Show( int part, bool open, bool mine, bool system, bool direct, bool normal )
	{
		if ( !Enabled ) return normal;
		switch ( Style( part ).Condition )
		{
			case "Always": return true;
			case "Never": return false;
			case "Open": return open;
			case "Closed": return !open;
			case "Mine": return mine;
			case "Others": return !mine;
			case "System": return system;
			case "Private": return direct;
			default: return normal;
		}
	}

	static double Linear( double v ) => v <= 0.04045 ? v / 12.92 : Math.Pow( (v + 0.055) / 1.055, 2.4 );
	static double Luminance( double c ) => 0.2126 * Linear( SuperuserPrefixColor.Red( c ) )
		+ 0.7152 * Linear( SuperuserPrefixColor.Green( c ) ) + 0.0722 * Linear( SuperuserPrefixColor.Blue( c ) );

	static void Contrast( string ink, string fill, string end )
	{
		if ( ink == "" || fill == "" ) return;
		var color = SuperuserPrefixColor.ParseHex( ink );
		var start = SuperuserPrefixColor.ParseHex( fill );
		if ( color < 0 || start < 0 ) return;
		var last = SuperuserPrefixColor.ParseHex( end );
		var a = Luminance( start );
		var b = last < 0 ? a : Luminance( last );
		var text = Luminance( color );
		// The nearest point on a gradient may be in the middle, not at an endpoint.
		var bg = Math.Clamp( text, Math.Min( a, b ), Math.Max( a, b ) );
		text = bg + (text - bg) * SuperuserPrefixColor.Alpha( color );
		if ( Math.Max( text, bg ) + 0.05 < 3 * (Math.Min( text, bg ) + 0.05) )
			throw new Exception( "Increase text contrast to at least 3:1. Choose a lighter text color or a darker background (or vice versa)." );
	}

	static int Parent( int part )
	{
		if ( part == Link || part == Mention ) return Body;
		if ( part <= Body ) return Row;
		if ( part == Row ) return List;
		if ( part == Send || part == Tray ) return Input;
		return part == Panel ? -1 : Panel;
	}

	// Check explicit colors before importing or publishing, not on every preview edit.
	public static void Validate( SBDesign design )
	{
		for ( int part = Name; part < Picture; part++ )
		{
			var ink = design.Get( Key( part ) + "ink" );
			if ( ink == "" ) continue;
			for ( var scope = part; scope >= 0; scope = Parent( scope ) )
			{
				var key = Key( scope );
				var fill = design.Get( key + "fill" );
				if ( fill == "" && scope == Panel ) fill = design.Get( "background" );
				if ( fill == "" ) continue;
				Contrast( ink, fill, design.Get( key + "end" ) );
				break;
			}
		}
		var body = design.Get( Key( Body ) + "ink" );
		var name = design.Get( Key( Name ) + "ink" );
		for ( int i = 0; i < 32; i++ )
		{
			var key = "style." + i + ".";
			if ( design.Get( key + "target" ) == "" ) continue;
			var fill = design.Get( key + "fill" );
			var ink = design.Get( key + "ink" );
			if ( design.Get( Key( Body ) + "fill" ) == "" ) Contrast( body, fill, "" );
			if ( design.Get( "bubble" ) != "true" ) Contrast( ink == "" ? name : ink, fill, "" );
		}
	}

	// Design schemas are authored by modules, so recheck all limits independently at the chat boundary.
	public static void Project( JsonObject target, SBDesign source )
	{
		foreach ( var field in SBChatLayout.Keys.Split( ',' ) )
		{
			var value = source.Get( field );
			if ( value == "" && !source.Values.ContainsKey( field ) ) continue;
			if ( value.Length <= (field == "mediaHosts" || field == "tabs" ? 256 : 64) ) target[field] = JsonValue.Create( value );
			else if ( field == "mediaHosts" ) target[field] = JsonValue.Create( "" );
		}
		var styles = new JsonObject();
		foreach ( var key in Options ) Put( styles, source, key );
		for ( int part = 0; part <= Picture; part++ )
		{
			var prefix = Key( part );
			foreach ( var name in Properties ) Put( styles, source, prefix + name );
			if ( part != Body && part != Row && part != List && part != Input ) continue;
			var when = source.Get( prefix + "when" );
			if ( when != "Open" && when != "Always" ) styles.Remove( prefix + "when" );
			var opacity = source.Get( prefix + "opacity" );
			if ( SuperuserArgumentParser.IsNumber( opacity ) && SuperuserArgumentParser.ReadNumber( opacity ) < 70 ) styles[prefix + "opacity"] = JsonValue.Create( "70" );
		}
		target["surface"] = styles;
	}

	static void Put( JsonObject target, SBDesign source, string key )
	{
		var value = source.Get( key );
		if ( value.Length == 0 || value.Length > 32 ) return;
		if ( key.StartsWith( "part." ) && (value == "-1" || value == "Default" || value == "Inherit" || key.EndsWith( ".opacity" ) && value == "100"
			|| (key.EndsWith( ".size" ) || key.EndsWith( ".weight" )) && value == "0" || key.EndsWith( ".angle" ) && value == "90") ) return;
		target[key] = JsonValue.Create( value );
	}

	public static void Read( JsonObject root, SBView spec )
	{
		if ( !root.ContainsKey( "surface" ) ) return;
		var styles = SuperuserJson.Object( root, "surface", "chat" );
		spec.Args["surface"] = "true";
		foreach ( var key in Options ) ReadKey( styles, key, spec );
		for ( int part = 0; part <= Picture; part++ )
		{
			var prefix = Key( part );
			foreach ( var name in Properties ) ReadKey( styles, prefix + name, spec );
		}
	}

	static void ReadKey( JsonObject styles, string key, SBView spec )
	{
		if ( styles.ContainsKey( key ) ) spec.Args[key] = SuperuserJson.Text( styles, key, 32, "chat" );
	}
}

// Fields are validated once per design and reused by every message and inline text run.
public sealed class SBChatPartStyle
{
	public string Font;
	public int Size;
	public int Weight;
	public string Fill;
	public string End;
	public string Ink;
	public string Edge;
	public int Padding;
	public int Space;
	public int Opacity;
	public int Radius;
	public int Border;
	public int Shadow;
	public string Glow;
	public int Blur;
	public string Condition;
	public int Angle;

	static string Hex( string value ) => SuperuserPrefixColor.ParseHex( value ) >= 0 ? value : "";

	public SBChatPartStyle( SBChatSurface surface, int part )
	{
		var key = SBChatSurface.Key( part );
		Font = surface.Get( key + "font" );
		Size = surface.Number( key + "size", 0, 0, 36 );
		Weight = surface.Number( key + "weight", 0, 0, 900 );
		Fill = Hex( surface.Get( key + "fill" ) );
		End = Hex( surface.Get( key + "end" ) );
		Ink = Hex( surface.Get( key + "ink" ) );
		Edge = Hex( surface.Get( key + "edge" ) );
		Padding = surface.Number( key + "padding", -1, -1, 20 );
		Space = surface.Number( key + "space", -1, -1, 20 );
		Opacity = surface.Number( key + "opacity", 100, 0, 100 );
		Radius = surface.Number( key + "radius", -1, -1, 64 );
		Border = surface.Number( key + "border", -1, -1, 8 );
		Shadow = surface.Number( key + "shadow", -1, -1, 32 );
		Glow = Hex( surface.Get( key + "glow" ) );
		Blur = surface.Number( key + "blur", -1, -1, 20 );
		Condition = surface.Get( key + "when" );
		Angle = surface.Number( key + "angle", 90, 0, 360 );
	}
}
