/// <summary>Consent is per picture. A Markdown URL is never a texture source, even after an upstream failure.</summary>
public sealed class SBMarkdownPicture : Sandbox.UI.Panel
{
	string _proxy;
	Sandbox.UI.Label _notice;
	Sandbox.UI.Panel _sheet;
	System.Action<Texture, bool> _receive;
	float _until;
	bool _sent;
	int _frame = -1;

	public SBMarkdownPicture( string url, List<string> approved )
	{
		AddClass( "md-picture" );
		_notice = SBRegistryRow.Plain( this, "sb-site-link sb-link-action md-image-action", "Show image · " + SBWebPolicy.DocumentHost( url ) );
		_notice.Tooltip = url;
		System.Action load = () =>
		{
			if ( _proxy is not null || !IsVisible ) return;
			_proxy = SBMediaClient.DocumentUrl( url, approved );
			_receive = Receive;
			_until = RealTime.Now + 20f;
			_notice.RemoveClass( "sb-link-action" );
			_notice.Text = "Loading image…";
		};
		_notice.AddEventListener( "onclick", load );
	}

	void Receive( Texture texture, bool oversize )
	{
		_until = 0f;
		if ( texture is null )
		{
			_notice.Text = oversize ? "Image exceeds the 2 MiB or resolution limit." : "Image unavailable";
			return;
		}
		_notice.Style.Display = Sandbox.UI.DisplayMode.None;
		var holder = AddChild<Sandbox.UI.Panel>( "md-picture-crop" );
		var picture = holder.AddChild<Sandbox.UI.Panel>( "md-picture-surface" );
		if ( texture.Width == 960 && texture.Height == 720 )
		{
			// Reserved proxy layout: sixteen 240 × 180 frames. Respect reduced motion.
			picture.AddClass( "atlas" );
			holder.AddClass( "animated" );
			if ( !SuperuserMotion.Calm( this ) ) _sheet = picture;
		}
		picture.Style.SetBackgroundImage( texture );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _until > 0f )
		{
			if ( RealTime.Now >= _until )
			{
				SBChatTrayMedia.Forget( this, _proxy );
				Receive( null, false );
			}
			else if ( _sent ) SBChatTrayMedia.Poll( _proxy );
			else if ( IsVisible ) _sent = SBChatTrayMedia.Start( this, _proxy, _receive );
		}
		if ( _sheet is null || !IsVisible ) return;
		var frame = (int)(RealTime.Now * 8f) % 16;
		if ( frame == _frame ) return;
		_frame = frame;
		_sheet.Style.Left = Sandbox.UI.Length.Percent( -(frame % 4) * 100f );
		_sheet.Style.Top = Sandbox.UI.Length.Percent( -(frame / 4) * 100f );
	}

	public override void OnDeleted()
	{
		if ( _until > 0f ) SBChatTrayMedia.Forget( this, _proxy );
		base.OnDeleted();
	}
}
