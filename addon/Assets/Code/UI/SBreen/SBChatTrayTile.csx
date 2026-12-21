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
			_star.AddClass( "sb-media-star" );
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
		if ( _picker is null && _image ) _view.LinkMenu( _id );
		else if ( _picker is not null && _ready ) _picker.Pick( _id, _image );
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		e.StopPropagation();
		Pick();
	}

	void Collapse()
	{
		var compact = _picker is null && !_view.Typing && _gif && !_failed && _prefs.Collapse;
		if ( compact == _collapsed ) return;
		_view.MediaResized();
		_collapsed = compact;
		SetClass( "collapsed", compact );
	}

	public void Receive( Texture texture, bool oversize )
	{
		_timeout = 0f;
		if ( _picker is null ) _view.MediaResized();
		RemoveClass( "pending" );
		if ( texture is null )
		{
			_failed = true;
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
		if ( _collapsed || _asked || _failed || _view.Previewing ) return;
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
		if ( _failed ) return;
		if ( _gif ) Collapse();
		if ( _timeout > 0f && RealTime.Now >= _timeout )
		{
			SBChatTrayMedia.Forget( this, _guardedUrl );
			Receive( null, false );
			return;
		}
		if ( _asked && _timeout > 0f ) { SBChatTrayMedia.Poll( _guardedUrl ); return; }
		if ( _collapsed || _asked && !_atlas || !OnScreen() ) return;
		if ( !_asked ) { Request(); return; }
		var frame = (int)(RealTime.Now * 8f) % 16;
		if ( _frame == frame ) return;
		_frame = frame;
		// Only the background moves. A four-times oversized child changes scroll bounds.
		_picture.Style.BackgroundPositionX = Sandbox.UI.Length.Percent( -(frame % 4) * 100f );
		_picture.Style.BackgroundPositionY = Sandbox.UI.Length.Percent( -(frame / 4) * 100f );
	}

	public override void OnDeleted()
	{
		if ( _timeout > 0f ) SBChatTrayMedia.Forget( this, _guardedUrl );
		base.OnDeleted();
	}
}
