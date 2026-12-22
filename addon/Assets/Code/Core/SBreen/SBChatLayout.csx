/// <summary>The only style inputs accepted by the chat surface. Preview and live rendering use the same limits.</summary>
public sealed class SBChatLayout
{
	public const string Keys = "anchor,margin,width,maxHeight,background,opacity,border,radius,font,fontSize,lineSpacing,fade,avatar,compact,accents,tabs,placeholder,counter,switcher,visibleRows,fadeTime,groupSeconds,movable,rich,completion,media,mediaHosts,mediaMB,mediaCooldown,wheelKey,rankColor";
	const int Positional = 19;
	static readonly string[] Fields = Keys.Split( ',' );

	static string Argument( SBView spec, int index ) => index >= Positional || spec.Args.ContainsKey( Fields[index] ) ? Fields[index] : index.ToString();

	// Only settings actually read by the initial layout and carried by the typed document
	// transfer ownership to the studio. Other settings on the same module remain live.
	public static bool Covers( SBProgram program, string setting )
	{
		if ( program.Gui?.Designs is null || !program.Capabilities.Contains( "gui.chatPreview" ) ) return false;
		foreach ( var spec in program.Ui )
		{
			if ( spec.Kind != "ui.chatbox" ) continue;
			var value = "settings." + setting;
			for ( int i = 0; i < Fields.Length; i++ )
			{
				var arg = Argument( spec, i );
				if ( spec.Args.ContainsKey( arg ) && spec.Args[arg] == value && program.Gui.Designs.Fields.ContainsKey( Fields[i] ) ) return true;
			}
			return false;
		}
		return false;
	}
	public const string DefaultMediaHosts = "giphy.com,media.giphy.com,imgur.com,i.imgur.com,cdn.discordapp.com,media.discordapp.net,steamuserimages-a.akamaihd.net";
	public const int MaxChannels = 16;
	public const int MaxPanelWidth = 880;
	public const int MaxPanelHeight = 420;
	public const int ScreenPercent = 48;
	public const int Layer = 120;
	public bool Top;
	public bool PlatformAnchor;
	public float Margin;
	public float Width;
	public float Height;
	public string Background;
	public float Opacity;
	public string Border;
	public int Radius;
	public string Font;
	public float Size;
	public float Spacing;
	public float Fade;
	public bool Avatar;
	public bool Compact;
	public bool Accents;
	public string Tabs;
	public string Placeholder;
	public bool Counter;
	public bool Switcher;
	public int VisibleRows;
	public float FadeTime;
	public float GroupSeconds;
	public bool Movable;
	public bool Rich;
	public bool Completion;
	public bool Media;
	public string MediaHosts;
	public int MediaMB;
	public float MediaCooldown;
	public string WheelKey;
	public bool RankColor;
	public SBChatSurface Surface;
	public bool Picker => Media && Surface.Gifs && Surface.Get( "picker" ) != "false";

	// A personal fallback changes presentation only. Retain all server controls on links,
	// delivery and input even when a player switches off a custom theme.
	public static SBView DefaultLook( SBView spec )
	{
		var result = new SBView { Kind = spec.Kind };
		result.Args["surface"] = "true";
		result.Args["anchor"] = "platform";
		result.Args["background"] = "glass";
		result.Args["compact"] = "true";
		result.Args["fontSize"] = "13";
		result.Args["radius"] = "10";
		result.Args["lineSpacing"] = "2";
		result.Args["tabs"] = "false";
		result.Args["counter"] = "false";
		result.Args["visibleRows"] = "16";
		result.Args["fadeTime"] = "0.3";
		result.Args["rankColor"] = "true";
		result.Args["placeholder"] = "Type a message...";
		foreach ( var key in "rich,completion,media,mediaHosts,mediaMB,mediaCooldown,gifs,images,picker,reactions,playback,still,enlarge,collapse,imageCount,wheelKey,movable,part.17.when".Split( ',' ) )
			if ( spec.Args.ContainsKey( key ) ) result.Args[key] = spec.Args[key];
		return result;
	}

	public SBChatLayout( SBView spec )
	{
		var view = new SBViewWire();
		view.Spec = spec;
		var anchor = view.Arg( "anchor", 0, "" );
		Top = anchor == "top-left";
		PlatformAnchor = anchor == "platform";
		Margin = view.Number( "margin", 1, PlatformAnchor ? 64f : 20f, 0f, 96f );
		Width = view.Number( "width", 2, PlatformAnchor ? 600f : 420f, 264f, MaxPanelWidth );
		Height = view.Number( "maxHeight", 3, PlatformAnchor ? 400f : 300f, 144f, MaxPanelHeight );
		Background = view.Arg( "background", 4, "matte" );
		if ( Background != "glass" && Background != "transparent" && !Color( Background ) && !Rgba( Background ) ) Background = "matte";
		Opacity = view.Number( "opacity", 5, 1f, 0f, 1f );
		Border = view.Arg( "border", 6, "" );
		if ( Border != "none" && !Color( Border ) ) Border = "";
		Radius = (int)view.Number( "radius", 7, 8f, 0f, 24f );
		Font = view.Arg( "font", 8, "Gothic A1" );
		if ( Font != "Roboto Mono" && Font != "Superuser CJK" ) Font = "Gothic A1";
		Size = view.Number( "fontSize", 9, 14f, 11f, 22f );
		Spacing = view.Number( "lineSpacing", 10, 4f, 0f, 12f );
		Fade = view.Number( "fade", 11, 8f, 0f, 120f );
		Avatar = view.Arg( "avatar", 12, "true" ) != "false";
		Compact = view.Arg( "compact", 13, "false" ) == "true";
		Accents = view.Arg( "accents", 14, "true" ) != "false";
		Tabs = view.Arg( "tabs", 15, "true" ).ToLowerInvariant();
		Placeholder = SBChatText.Clean( view.Arg( "placeholder", 16, "Message" ), 64 );
		Counter = view.Arg( "counter", 17, "true" ) != "false";
		Switcher = view.Arg( "switcher", 18, "true" ) != "false";
		VisibleRows = (int)view.Number( "visibleRows", -1, 6f, 1f, 16f );
		FadeTime = view.Number( "fadeTime", -1, 1.5f, 0f, 10f );
		GroupSeconds = view.Number( "groupSeconds", -1, 0f, 0f, 300f );
		Movable = view.Arg( "movable", -1, "" ) == "true";
		Rich = view.Arg( "rich", -1, "" ) == "true";
		Completion = view.Arg( "completion", -1, "" ) == "true";
		Media = view.Arg( "media", -1, "" ) == "true";
		MediaHosts = view.Arg( "mediaHosts", -1, DefaultMediaHosts ).ToLowerInvariant();
		MediaMB = (int)view.Number( "mediaMB", -1, 5f, 1f, 10f );
		MediaCooldown = view.Number( "mediaCooldown", -1, 6f, 0f, 120f );
		WheelKey = QuickKey( view.Arg( "wheelKey", -1, "" ) );
		RankColor = view.Arg( "rankColor", -1, "" ) == "true";
		Surface = new SBChatSurface( spec );
		Media = Media && (Surface.Gifs || Surface.Images);
	}

	// Do not accept a script-supplied action, modifier, text key chord or the chat and cancel shortcuts.
	static string QuickKey( string key )
	{
		key = key.Trim().ToLowerInvariant();
		if ( key.Length == 1 && char.IsAsciiLetterOrDigit( key[0] ) && key != "y" && key != "u" ) return key;
		if ( key.Length == 2 && key[0] == 'f' && key[1] >= '1' && key[1] <= '9' ) return key;
		return key == "f10" || key == "f11" || key == "f12" ? key : "";
	}

	public bool Expired( float age ) => Fade > 0f && age >= Fade + FadeTime;

	public bool Group( string sender, string previous, string channel, string priorChannel, float elapsed, bool active )
	{
		return GroupSeconds > 0f && sender != "" && sender == previous && channel == priorChannel
			&& elapsed >= 0f && elapsed <= GroupSeconds && (active || Fade <= 0f || elapsed < Fade);
	}

	public static bool Color( string value ) => value == "accent" || value == "text" || value == "muted" || value == "info"
		|| value == "ok" || value == "green" || value == "warn" || value == "amber" || value == "danger" || value == "red"
		|| value == "permissions" || value == "config" || value == "moderation" || SuperuserPrefixColor.ParseHex( value ) >= 0;

	static bool Rgba( string value )
	{
		if ( value.Length > 48 || !value.StartsWith( "rgba(" ) || !value.EndsWith( ")" ) ) return false;
		var parts = value.Substring( 5, value.Length - 6 ).Split( ',' );
		if ( parts.Length != 4 ) return false;
		for ( int i = 0; i < 4; i++ )
		{
			var part = parts[i].Trim();
			if ( !SuperuserArgumentParser.IsNumber( part ) ) return false;
			var number = SuperuserArgumentParser.ReadNumber( part );
			if ( number < 0 || number > (i == 3 ? 1 : 255) ) return false;
		}
		return true;
	}

	// Closed argument set, even when a future compiler accepts more. URLs, callbacks, channel permissions and
	// unrelated settings never cross the network. Only the owner of a setting can bind it.
	public static JsonObject Project( SBView spec, Dictionary<string, string> values )
	{
		var result = new JsonObject();
		for ( int i = 0; i < Fields.Length; i++ )
		{
			var name = Fields[i];
			var key = Argument( spec, i );
			if ( !spec.Args.ContainsKey( key ) ) continue;
			var value = spec.Args[key];
			if ( value.StartsWith( "settings." ) )
			{
				if ( !values.ContainsKey( value ) ) continue;
				value = values[value];
			}
			if ( value.Length <= Limit( name ) ) result[name] = JsonValue.Create( value );
			else if ( name == "mediaHosts" ) result[name] = JsonValue.Create( "" );
		}
		return result;
	}

	static int Limit( string key ) => key == "tabs" || key == "mediaHosts" ? 256 : 64;

	public static SBView Read( JsonObject root )
	{
		var spec = new SBView();
		spec.Kind = "ui.chatbox";
		foreach ( var key in Fields )
			if ( root.ContainsKey( key ) ) spec.Args[key] = SuperuserJson.Text( root, key, Limit( key ), "chatbox" );
		SBChatSurface.Read( root, spec );
		return spec;
	}
}
