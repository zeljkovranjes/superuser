/// <summary>Shared inline and picker cell. It never loads the message or search result URL directly.</summary>
public sealed class SBChatTrayTile : Sandbox.UI.Panel
{
	SBChatView _view;
	SBChatTrayPicker _picker;
	SBChatTrayPrefs _prefs;
	string _id;
	bool _image;
	bool _gif;
	bool _collapsed;
	bool _asked;
	bool _ready;
	bool _failed;
	bool _atlas;
	float _timeout;
	int _frame = -1;
	int _revision = -1;
	string _guardedUrl = "";
	System.Action<Texture, bool> _receive;
	Sandbox.UI.Panel _picture;
	Sandbox.UI.Panel _zoom;
	Texture _loaded;
	bool _concealed;
	bool _fixed;
	float _cropWidth;
	Sandbox.UI.Label _notice;
	SuperuserIconButton _star;
	public string Caption = "";
	public string GifUrl => _atlas ? _id : "";

	public SBChatTrayTile( SBChatView view, SBChatTrayPicker picker, string id, bool image )
	{
		_view = view;
		_picker = picker;
		_id = id;
		_image = image;
		AddClass( "sb-media" );
		AddClass( picker is null ? "inline" : "choice" );
		AddClass( image ? "picture" : "emoji" );
		if ( image )
		{
			var lower = id.ToLowerInvariant();
			_gif = lower.Contains( ".gif" ) || lower.Contains( "giphy.com/" );
			_picture = AddChild<Sandbox.UI.Panel>( "sb-media-crop" ).AddChild<Sandbox.UI.Panel>( "sb-media-surface" );
			AddClass( "pending" );
			_notice = AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( _gif ? "Loading GIF..." : "Loading image..." ), "sb-media-notice" ) );
			_notice.IsRich = false;
			if ( picker is null ) AddChild( new Sandbox.UI.Label( "[GIF]", "sb-media-badge" ) );
			var design = view.Layout.Surface;
			_fixed = design.CustomPicture && picker is null;
			if ( design.Enabled && picker is null && !_fixed ) AddClass( "natural-size" );
			if ( _fixed )
			{
				_concealed = design.Get( "collapse" ) == "true";
				AddClass( "reserved" );
				SetClass( "concealed", _concealed );
				if ( _concealed ) _notice.Text = SuperuserLocale.Text( _gif ? "Show GIF" : "Show image" );
				Style.Width = Sandbox.UI.Length.Pixels( design.ImageWidth );
				Style.MaxHeight = Sandbox.UI.Length.Pixels( design.ImageHeight );
				Style.Height = Sandbox.UI.Length.Pixels( _concealed ? 28 : design.ImageHeight );
				SBChatPaint.Apply( this, design, SBChatSurface.Picture );
			}
		}
		else
		{
			_ready = true;
			SBChatTray.DrawEmote( this, id );
		}
		if ( view.Previewing || !image ) return;
		_prefs = SBChatTrayPrefs.Read();
		Collapse();
	}

	// Create the button only on hover: a chat line or a catalog full of emoji does not need a focus target per glyph.
	void Star()
	{
		if ( _star is null )
		{
			System.Action toggle = () =>
			{
				_prefs.Toggle( _id, Caption );
				Star();
				if ( _picker is not null ) _picker.FocusSearch();
				else if ( _view.Typing ) _view.FocusInput();
			};
			_star = AddChild( new SuperuserIconButton( "star", "", "", toggle ) );
			_star.AcceptsFocus = false;
			_star.AddClass( "ui-compact sb-media-star" );
		}
		if ( _revision == _prefs.Revision ) return;
		_revision = _prefs.Revision;
		var saved = _prefs.Starred( _id );
		_star.SetIcon( saved ? "star-filled" : "star" );
		_star.Rename( SuperuserLocale.Text( saved ? "Remove from favorites" : "Add to favorites" ) );
		_star.SetClass( "saved", saved );
	}

	public void Pick()
	{
		if ( !_view.Typing ) return;
		if ( _concealed )
		{
			_concealed = false;
			RemoveClass( "concealed" );
			Style.Height = Sandbox.UI.Length.Pixels( _view.Layout.Surface.ImageHeight );
			_notice.Text = SuperuserLocale.Text( _gif ? "Loading GIF..." : "Loading image..." );
			_view.MediaResized();
			Request();
		}
		else if ( _picker is null && _ready && _image && _view.Layout.Surface.Get( "enlarge" ) == "true" )
		{
			var layer = SuperuserLayer.Open( _view, true );
			layer.RememberFocus();
			var frame = layer.AddChild<Sandbox.UI.Panel>();
			frame.Style.Width = Sandbox.UI.Length.Percent( 80 );
			frame.Style.Height = Sandbox.UI.Length.Percent( 80 );
			frame.Style.Set( "align-items", "center" );
			frame.Style.Set( "justify-content", "center" );
			_zoom = frame.AddChild<Sandbox.UI.Panel>();
			_zoom.Style.Width = Sandbox.UI.Length.Percent( 100 );
			_zoom.Style.Height = Sandbox.UI.Length.Percent( 100 );
			_zoom.Style.SetBackgroundImage( _loaded );
			_zoom.Style.Set( "background-repeat", "no-repeat" );
			_zoom.Style.Set( "background-size", _atlas ? "400% 400%" : "contain" );
			_zoom.Style.Set( "background-position", _atlas ? "left top" : "center" );
			if ( _atlas )
			{
				var width = MathF.Min( Screen.Width * 0.75f, Screen.Height );
				_zoom.Style.Width = Sandbox.UI.Length.Pixels( width * ScaleFromScreen );
				_zoom.Style.Height = Sandbox.UI.Length.Pixels( width * 0.75f * ScaleFromScreen );
			}
			System.Action close = () => { SuperuserLayer.CloseTop( _view.Parent ); _view.FocusInput(); };
			frame.AddEventListener( "onclick", close );
			_frame = -1;
		}
		else if ( _picker is null && _image ) _view.LinkMenu( _id );
		else if ( _picker is not null && _ready ) _picker.Pick( _id, _image );
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		e.StopPropagation();
		Pick();
	}

	protected override void OnRightClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnRightClick( e );
		if ( !_image || _picker is not null || !_view.Typing ) return;
		e.StopPropagation();
		_view.LinkMenu( _id );
	}

	void Collapse()
	{
		var compact = _picker is null && !_view.Typing && _gif && (!_failed || _fixed) && _prefs.Collapse;
		if ( compact == _collapsed ) return;
		_view.MediaResized();
		_collapsed = compact;
		SetClass( "collapsed", compact );
		if ( _fixed ) Style.Height = Sandbox.UI.Length.Pixels( compact || _concealed ? 28 : _view.Layout.Surface.ImageHeight );
	}

	public void Receive( Texture texture, bool oversize )
	{
		_timeout = 0f;
		if ( _picker is null && !_fixed ) _view.MediaResized();
		var design = _view.Layout.Surface;
		if ( texture is not null && (texture.Width == 960 && texture.Height == 720 ? !design.Gifs : !design.Images) ) texture = null;
		RemoveClass( "pending" );
		if ( texture is null )
		{
			_failed = true;
			if ( _fixed )
			{
				_view.MediaResized();
				RemoveClass( "reserved" );
				Style.Height = null;
				Style.Width = null;
				Style.MaxHeight = null;
				_fixed = false;
			}
			_notice.Text = SuperuserLocale.Text( oversize ? "Image exceeds the media limits." : "Image unavailable" );
			if ( _picker is null ) _notice.Text += " · " + SBWebPolicy.Host( _id );
			AddClass( "failed" );
			Collapse();
			return;
		}
		_ready = true;
		_notice.AddClass( "hidden" );
		// The worker reserves this exact geometry for sixteen 240x180 frames in row-major order.
		_atlas = texture.Width == 960 && texture.Height == 720;
		_gif = _atlas;
		SetClass( "atlas", _atlas );
		_loaded = texture;
		if ( _fixed && !_atlas && design.Get( "imageFit" ) == "Crop" ) _picture.Style.Set( "background-size", "cover" );
		_picture.Style.SetBackgroundImage( texture );
		if ( _atlas && _picker is not null && _prefs.Starred( _id ) ) Star();
		Collapse();
	}

	bool OnScreen()
	{
		if ( !IsVisible || Box.Rect.Width <= 0f ) return false;
		if ( _picker is not null ) return _picker.VisibleTile( this );
		var rect = Box.Rect;
		var viewport = _view.Box.Rect;
		return rect.Bottom > viewport.Top && rect.Top < viewport.Bottom;
	}

	// Start new messages on arrival, without waiting for a layout pass. Offscreen history
	// and picker cells use the same bounded loader, but only when scrolled into view.
	public void Request()
	{
		if ( _concealed || _collapsed || _asked || _failed || _view.Previewing ) return;
		if ( _timeout == 0f )
		{
			_guardedUrl = SBMediaClient.Url( _id, _view.Layout );
			_receive = Receive;
			_timeout = RealTime.Now + 20f;
		}
		_asked = SBChatTrayMedia.Start( this, _guardedUrl, _receive );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !_image || _view.Previewing ) return;
		if ( _view.Typing && HasHovered && (_atlas || _prefs.Starred( _id )) ) Star();
		if ( _gif ) Collapse();
		if ( _failed || _concealed ) return;
		if ( _timeout > 0f && RealTime.Now >= _timeout )
		{
			SBChatTrayMedia.Forget( this, _guardedUrl );
			Receive( null, false );
			return;
		}
		if ( _asked && _timeout > 0f ) { SBChatTrayMedia.Poll( _guardedUrl ); return; }
		if ( _collapsed || _asked && !_atlas || !OnScreen() ) return;
		if ( !_asked ) { Request(); return; }
		var design = _view.Layout.Surface;
		if ( _fixed && Box.Rect.Width != _cropWidth )
		{
			_cropWidth = Box.Rect.Width;
			var width = _cropWidth * ScaleFromScreen;
			var height = Box.Rect.Height * ScaleFromScreen;
			var crop = design.Get( "imageFit" ) == "Crop";
			var w = crop ? MathF.Max( width, height * 4 / 3 ) : MathF.Min( width, height * 4 / 3 );
			_picture.Style.Width = Sandbox.UI.Length.Pixels( w );
			_picture.Style.Height = Sandbox.UI.Length.Pixels( w * 0.75f );
			_picture.Style.Left = Sandbox.UI.Length.Pixels( (width - w) * 0.5f );
			_picture.Style.Top = Sandbox.UI.Length.Pixels( (height - w * 0.75f) * 0.5f );
		}
		var zoom = _zoom is not null && _zoom.IsValid && !_zoom.IsDeleting;
		var paused = _picker is null && design.Enabled && (!_view.Typing && design.Get( "still" ) == "true" || !zoom && design.Get( "playback" ) == "Hover" && !HasHovered);
		var frame = paused ? 0 : (int)(RealTime.Now * 8f) % 16;
		if ( _frame == frame ) return;
		_frame = frame;
		// Only the background moves. A four-times oversized child changes scroll bounds.
		_picture.Style.BackgroundPositionX = Sandbox.UI.Length.Percent( -(frame % 4) * 100f );
		_picture.Style.BackgroundPositionY = Sandbox.UI.Length.Percent( -(frame / 4) * 100f );
		if ( zoom )
		{
			_zoom.Style.BackgroundPositionX = _picture.Style.BackgroundPositionX;
			_zoom.Style.BackgroundPositionY = _picture.Style.BackgroundPositionY;
		}
	}

	public override void OnDeleted()
	{
		if ( _timeout > 0f ) SBChatTrayMedia.Forget( this, _guardedUrl );
		base.OnDeleted();
	}
}
