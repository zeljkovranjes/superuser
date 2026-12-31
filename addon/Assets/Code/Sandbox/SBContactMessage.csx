/// <summary>One timed literal banner and one short, mounted sound on the recipient only.</summary>
public sealed class SBContactMessage
{
	GameObject _screen;
	Sandbox.UI.Panel _hud, _panel;
	string _banner;
	float _until;
	SoundHandle _sound;
	string _source;
	float _silence;
	float _cooldown;
	float _start;
	float _position;
	string _style;
	SBShapeDraft _outline;
	SBWorldPen _pen;
	string _outlineSource;
	float _hideOutline;

	public static string Options( List<SBValue> args )
	{
		var subtitle = args.Count > 4 ? args[4].Text : "#ffffff";
		var background = args.Count > 5 ? args[5].Text : "#000000";
		var position = args.Count > 6 ? args[6].Text : "0.22";
		var style = args.Count > 7 ? args[7].Text : "Modern";
		if ( SuperuserPrefixColor.ParseHex( subtitle ) < 0 || SuperuserPrefixColor.ParseHex( background ) < 0 || !SuperuserArgumentParser.IsNumber( position )
			|| style != "Modern" && style != "Minimal" && style != "Classic" && style != "Static" ) return "";
		return subtitle + "|" + background + "|" + position + "|" + style;
	}

	public void Outline( string module, string shape, string color, float seconds )
	{
		if ( !SBParser.IsId( module ) || !SBGeometry.Valid( shape ) || SuperuserPrefixColor.ParseHex( color ) < 0 || !(seconds >= 0.5f && seconds <= 15f) ) return;
		_outline = SBShapeDraft.Decode( shape, SuperuserColours.Parse( color ) ?? Color.White );
		_outlineSource = module;
		_hideOutline = RealTime.Now + seconds;
	}

	public void Draw( Scene scene )
	{
		if ( _outline is null || RealTime.Now >= _hideOutline || scene.Camera is null ) return;
		_pen ??= new SBWorldPen();
		_pen.Begin( scene, scene.Camera );
		_outline.Outline( _pen );
	}

	public static bool Valid( string title, string text, string color, float seconds ) => seconds >= 0.5f && seconds <= 15f
		&& SBHudPacket.Plain( title, 80 ) && (text == "" || SBHudPacket.Plain( text, 240 )) && SuperuserPrefixColor.ParseHex( color ) >= 0;

	public static bool SoundPath( string path )
	{
		if ( string.IsNullOrEmpty( path ) || path.Length > 160 || !path.StartsWith( "sounds/" ) || !path.EndsWith( ".sound" ) || path.Contains( ".." ) || path.Contains( "//" ) ) return false;
		foreach ( var c in path ) if ( !(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_' || c == '-' || c == '.' || c == '/') ) return false;
		return FileSystem.Mounted.FileExists( path + "_c" ) || FileSystem.Mounted.FileExists( path );
	}

	public void Receive( Scene scene, string module, string title, string text, string color, float seconds, string path, string options )
	{
		if ( !SBParser.IsId( module ) ) return;
		if ( path != "" )
		{
			if ( RealTime.Now < _cooldown || !SoundPath( path ) ) return;
			Silence();
			_cooldown = RealTime.Now + 0.75f;
			_sound = Sound.Play( path );
			if ( !_sound.IsValid() ) return;
			_sound.Volume = MathF.Min( _sound.Volume, 0.6f );
			_source = module;
			_silence = RealTime.Now + 8f;
			return;
		}
		if ( title == "" && seconds == 0f )
		{
			if ( _banner == module ) Hide();
			if ( _source == module ) Silence();
			if ( _outlineSource == module ) _outline = null;
			return;
		}
		if ( !Valid( title, text, color, seconds ) ) return;
		if ( string.IsNullOrEmpty( options ) || options.Length > 64 ) return;
		var fields = options.Split( '|' );
		if ( fields.Length != 4 || SuperuserPrefixColor.ParseHex( fields[0] ) < 0 || SuperuserPrefixColor.ParseHex( fields[1] ) < 0
			|| !SuperuserArgumentParser.IsNumber( fields[2] ) ) return;
		_position = (float)SuperuserArgumentParser.ReadNumber( fields[2] );
		if ( !(_position >= 0f && _position <= 1f) ) return;
		_style = fields[3];
		var layer = scene.Get<HudLayer>();
		if ( layer is null || !layer.IsValid() || layer.Canvas is null || !layer.Canvas.IsValid || layer.Canvas.Parent is null ) return;
		Hide();
		_banner = module;
		_start = RealTime.Now;
		_until = _start + seconds;
		// The game HUD follows desktop DPI. Keep its visibility, but lay out the card
		// at the same consistent screen height as the rest of Superuser.
		_hud = layer.Canvas.Parent;
		_screen = scene.CreateObject( true );
		_screen.Name = "Superuser area message";
		_screen.Flags = _screen.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
		_screen.NetworkMode = NetworkMode.Never;
		var screen = _screen.Components.Create<ScreenPanel>();
		// The game HUD (100) must still draw its scoreboard and popups over the banner.
		screen.ZIndex = 99;
		_panel = screen.GetPanel().AddChild<Sandbox.UI.Panel>();
		SuperuserUiRoot.Prepare( _panel );
		SuperuserTooltip.Suppress( _panel );
		_panel.Style.Position = PositionMode.Absolute;
		_panel.Style.Opacity = 0f;
		_panel.Style.Width = Length.Percent( 100 );
		_panel.Style.PointerEvents = PointerEvents.None;
		_panel.Style.JustifyContent = Justify.Center;
		var card = _panel.AddChild<Sandbox.UI.Panel>( "superuser-hud-card" );
		card.Style.PointerEvents = PointerEvents.None;
		card.Style.MaxWidth = Length.Percent( 75 );
		card.Style.FlexDirection = FlexDirection.Column;
		card.Style.AlignItems = Align.Center;
		var fill = SuperuserColours.Parse( fields[1] ) ?? Color.Black;
		card.Style.BackgroundColor = fill.WithAlpha( _style == "Minimal" ? 0.35f : 0.78f );
		var source = SBHudScreen.Words( card, module );
		source.AddClass( "superuser-kbd" );
		var heading = SBHudScreen.Words( card, title );
		heading.AddClass( "hud-card-text" );
		heading.Style.Set( "word-break", "break-word" );
		heading.Style.FontColor = SuperuserColours.Parse( color ) ?? SuperuserUiSystem.Current().Aurora.Accent;
		heading.Style.FontSize = Length.Pixels( _style == "Classic" ? 42 : _style == "Minimal" ? 24 : 32 );
		heading.Style.FontWeight = 700;
		if ( text != "" )
		{
			var subtitle = SuperuserText.Clamp( SBHudScreen.Words( card, text ), 4, 22f );
			subtitle.AddClass( "hud-card-text" );
			subtitle.Style.Set( "word-break", "break-word" );
			subtitle.Style.FontColor = SuperuserColours.Parse( fields[0] ) ?? Color.White;
		}
		Tick();
	}

	void Hide()
	{
		if ( _screen is not null && !_screen.IsDestroyed ) _screen.Destroy();
		_screen = null;
		_hud = null;
		_panel = null;
		_banner = null;
	}

	void Silence()
	{
		if ( _sound.IsValid() ) _sound.Stop();
		_source = null;
	}

	public void Tick()
	{
		if ( _outline is not null && RealTime.Now >= _hideOutline ) _outline = null;
		if ( _banner is not null )
		{
			if ( RealTime.Now >= _until || !_hud.IsValid || !_panel.IsValid ) Hide();
			else Place();
		}
		if ( _source is not null && RealTime.Now >= _silence ) Silence();
	}

	void Place()
	{
		// Wait for the actual height, including wrapped lines. A resize can change both
		// the available space and the line breaks while the message is on screen.
		var height = _panel.Box.Rect.Height;
		var bounds = _panel.Parent.Box.Rect;
		if ( !_hud.IsVisible || height <= 0f || bounds.Height <= 0f )
		{
			_panel.Style.Opacity = 0f;
			return;
		}
		var remaining = MathF.Max( 0f, bounds.Height - height );
		var inset = MathF.Min( bounds.Width * 0.02f, remaining * 0.5f );
		var top = (inset + _position * (remaining - 2f * inset)) * _panel.ScaleFromScreen;
		var fade = _style == "Static" ? 1f : Math.Clamp( MathF.Min( RealTime.Now - _start, _until - RealTime.Now ) * 5f, 0f, 1f );
		if ( _style == "Modern" ) top += (fade - 1f) * 16f;
		_panel.Style.Top = Length.Pixels( top );
		_panel.Style.Opacity = fade * _hud.Opacity;
	}

	public void Reset()
	{
		_outline = null;
		Hide();
		Silence();
	}
}
