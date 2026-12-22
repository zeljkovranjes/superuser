/// <summary>One per chat view. The picker inserts at the caret. Only an explicit wheel release sends a reaction.</summary>
public sealed class SBChatTray
{
	const string Sheet = "/Code/UI/SBreen/SBChatTray.scss";
	SBChatView _view;
	SuperuserIconButton _button;
	SuperuserButton _gifs;
	SBChatTrayPicker _picker;
	SBChatTrayWheel _wheel;
	float _pressedAt;
	bool _held;
	bool _quick;
	bool _ignoreClick;

	public SBChatTray( SBChatView view, Sandbox.UI.Panel bar )
	{
		_view = view;
		if ( !view.HasClass( "tray-styled" ) )
		{
			view.StyleSheet.Load( Sheet );
			view.AddClass( "tray-styled" );
		}
		view.SetClass( "compact-gifs", !view.Previewing && view.Layout.Media && SBChatTrayPrefs.Read().Collapse );
		var design = view.Layout.Surface;
		if ( design.Enabled && (design.Get( "traySide" ) == "Left" || design.Get( "trayFlow" ) == "Column" || design.Styled( SBChatSurface.Tray )) )
		{
			var group = bar.AddChild<Sandbox.UI.Panel>( "sb-chat-actions" );
			group.Style.Set( "flex-direction", design.Get( "trayFlow" ) == "Column" ? "column" : "row" );
			if ( design.Get( "traySide" ) == "Left" ) bar.SetChildIndex( group, 0 );
			SBChatPaint.Apply( group, design, SBChatSurface.Tray );
			bar = group;
		}
		if ( view.Layout.Picker )
		{
			System.Action gifs = () => Toggle( true );
			_gifs = bar.AddChild( new SuperuserButton( "GIF", "ghost sb-tray-gifs", gifs ) );
			_gifs.AcceptsFocus = !view.Previewing;
			_gifs.Tooltip = SuperuserLocale.Text( "Browse GIFs" );
		}
		var handle = bar.AddChild( new SBChatTrayHandle( this ) );
		System.Action toggle = () => Toggle( false );
		_button = handle.AddChild( new SuperuserIconButton( "message", SuperuserLocale.Text( design.Reactions ? "Emoji. Hold for reactions." : "Emoji" ), design.Reactions ? view.Layout.WheelKey : "", toggle ) );
		_button.AcceptsFocus = !view.Previewing;
		if ( !view.Previewing )
		{
			System.Action compose = () => { if ( _picker is not null ) Close(); };
			view.Entry.AddEventListener( "onmousedown", compose );
		}
	}

	public static string Emote( string code ) => SBEmotes.Glyph( code );
	public static Dictionary<string, string> Emotes() => SBEmotes.All();
	public static int EmoteLength( string text, int start ) => SBEmotes.Length( text, start );
	public static void Used( string rawName ) => SBChatTrayPrefs.Read().Used( rawName );

	// Twemoji v14.0.2, © 2019 Twitter, Inc and other contributors, https://github.com/twitter/twemoji
	// CC BY 4.0 https://creativecommons.org/licenses/by/4.0/ . 72px artwork packed in catalog order.
	static readonly Texture _sheet = Texture.Load( FileSystem.Mounted, "ui/superuser/twemoji.png", false );
	static readonly Dictionary<string, int> _sprites = new Dictionary<string, int>();

	public static void DrawEmote( Sandbox.UI.Panel parent, string code )
	{
		if ( _sprites.Count == 0 )
		{
			foreach ( var key in SBEmotes.All().Keys )
				if ( SBEmotes.Category( key ) != "" ) _sprites[key] = _sprites.Count;
		}
		var name = SBEmotes.Name( code );
		var frame = parent.AddChild<Sandbox.UI.Panel>( "sb-media-glyph" );
		if ( !_sheet.IsValid() || _sheet.IsError || !_sprites.ContainsKey( name ) || _sprites[name] >= 88 )
		{
			frame.AddChild( new Sandbox.UI.Label( SBEmotes.Glyph( name ) ) );
			return;
		}
		// Offset the background, not an oversized child that alters the scroll bounds.
		var index = _sprites[name];
		frame.Style.SetBackgroundImage( _sheet );
		frame.Style.BackgroundPositionX = Sandbox.UI.Length.Percent( -(index % 11) * 100f );
		frame.Style.BackgroundPositionY = Sandbox.UI.Length.Percent( -(index / 11) * 100f );
	}

	public static bool AttachEmote( SBChatView view, Sandbox.UI.Panel parent, string rawName )
	{
		var name = SBEmotes.Name( rawName );
		if ( name == "" ) return false;
		parent.AddChild( new SBChatTrayTile( view, null, name, false ) );
		return true;
	}

	public bool ContainsFocus() => _held || _wheel is not null || _picker is not null;

	void Toggle( bool gifs )
	{
		if ( _ignoreClick || !_view.Typing || _view.Muted || _view.Previewing ) return;
		_held = false;
		if ( _picker is not null && _picker.Gifs == gifs ) { Cancel(); return; }
		_picker ??= _view.AddChild( new SBChatTrayPicker( _view, this ) );
		_picker.Start( gifs );
	}

	public void Selected( bool gifs )
	{
		_button.Active = !gifs;
		if ( _gifs is not null ) _gifs.SetClass( "selected", gifs );
	}

	public void Insert( string text )
	{
		if ( !_view.Typing || _view.Muted ) return;
		Close();
		_view.Insert( text );
	}

	public void Press()
	{
		if ( !_view.Typing || _view.Muted || _view.Previewing || !_view.Layout.Surface.Reactions ) return;
		_ignoreClick = false;
		_pressedAt = RealTime.Now;
		_held = true;
	}

	public void Release()
	{
		if ( !_held ) return;
		_held = false;
		if ( _wheel is not null ) Commit();
	}

	void ShowWheel( bool quick )
	{
		if ( _picker is not null ) _picker.Delete( true );
		_picker = null;
		if ( _gifs is not null ) _gifs.RemoveClass( "selected" );
		_quick = quick;
		_ignoreClick = !quick;
		_button.Active = true;
		_wheel = _view.Parent.AddChild( new SBChatTrayWheel( quick ) );
		_wheel.StyleSheet.Load( Sheet );
	}

	void Commit()
	{
		var name = _wheel.Aim();
		var allowed = !_view.Muted && (_quick ? !_view.Typing && _view.CanOpen() : _view.Typing);
		Close();
		if ( allowed && name != "" )
		{
			Used( name );
			_view.Reaction( Emote( name ) );
		}
		if ( _view.Typing ) _view.FocusInput();
	}

	public bool Cancel()
	{
		if ( _picker is null && _wheel is null && !_held ) return false;
		Close();
		if ( _view.Typing && !_view.Muted ) _view.FocusInput();
		return true;
	}

	public void Close()
	{
		if ( _held ) _ignoreClick = true;
		_held = false;
		_quick = false;
		if ( _picker is not null ) _picker.Delete( true );
		if ( _wheel is not null ) _wheel.Delete( true );
		_picker = null;
		_wheel = null;
		if ( _button.IsValid ) _button.Active = false;
		if ( _gifs is not null && _gifs.IsValid ) _gifs.RemoveClass( "selected" );
	}

	public void Tick()
	{
		if ( _view.Previewing ) return;
		if ( !_held && _wheel is null ) _ignoreClick = false;
		if ( _view.Muted || !_view.Typing && !_quick )
		{
			if ( _held || _picker is not null || _wheel is not null ) Close();
			if ( _view.Muted ) return;
		}
		var key = _view.Layout.Surface.Reactions ? _view.Layout.WheelKey : "";
		if ( !_view.Typing && _wheel is null )
		{
			if ( !string.IsNullOrEmpty( key ) && Input.Keyboard.Pressed( key ) && _view.CanOpen() ) ShowWheel( true );
			return;
		}
		if ( _held && !Mouse.Active ) { Cancel(); return; }
		if ( _held && _wheel is null && RealTime.Now - _pressedAt >= 0.32f ) ShowWheel( false );
		if ( _wheel is not null )
		{
			if ( Input.EscapePressed || Input.Keyboard.Pressed( "escape" ) )
			{
				if ( _view.Typing ) _view.CancelInput();
				else { Input.EscapePressed = false; Cancel(); }
				return;
			}
			if ( _quick && (_view.Typing || !_view.CanOpen()) ) { Cancel(); return; }
			if ( _quick )
			{
				Input.AnalogLook = Angles.Zero;
				if ( !Input.Keyboard.Down( key ) ) { Commit(); return; }
			}
			_wheel.Aim();
		}
		// During the slide-in the search field can take a layout pass to accept focus.
		else if ( _picker is not null && !_held && !_picker.ContainsFocus() ) _picker.FocusSearch();
	}
}
