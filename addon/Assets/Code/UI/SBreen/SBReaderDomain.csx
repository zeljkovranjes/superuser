/// <summary>Check only a draft's host, never send the path, load the URL, or grant trust.</summary>
public sealed class SBReaderDomain : Sandbox.UI.Panel
{
	readonly SuperuserChip _badge;
	readonly SuperuserButton _manage;
	readonly bool _preview;
	string _host;
	Guid _request;
	double _after;
	double _expires;
	public bool Trusted { get; private set; }
	public System.Action ManageRequested;

	public SBReaderDomain( bool preview )
	{
		_preview = preview;
		AddClass( "sb-site-actions" );
		Style.Set( "flex-wrap", "wrap" );
		Style.Set( "align-items", "center" );
		_badge = SuperuserStatusBadge.Add( this, "Enter a public HTTPS URL", "muted" );
		System.Action request = () => { if ( ManageRequested is not null ) ManageRequested(); else Manage(); };
		_manage = AddChild( new SuperuserButton( "Add to Core Whitelist", "ghost", request ) );
		_manage.AddClass( "hidden" );
	}

	public void Manage()
	{
		var root = SuperuserMenuSections.Root( this );
		if ( root is not null && root.Allowed( "settings" ) ) root.Go( "settings", SBTrustedList.Key );
	}

	public void Show( string url )
	{
		var host = SBWebPolicy.DocumentHost( url ?? "" );
		if ( host == _host ) return;
		_host = host;
		_request = Guid.Empty;
		Trusted = false;
		_manage.AddClass( "hidden" );
		_after = 0;
		_badge.Tooltip = host;
		if ( host == "" ) _badge.Set( "Enter a public HTTPS URL", "warn" );
		else if ( _preview ) _badge.Set( "Preview only", "muted" );
		else
		{
			_badge.Set( "Checking domain", "muted" );
			_after = RealTime.NowDouble + 0.25;
		}
	}

	// A server setting can change while the URL field stays untouched. Never request the full whitelist.
	public void PolicyChanged()
	{
		if ( _preview || string.IsNullOrEmpty( _host ) ) return;
		_request = Guid.Empty;
		_after = RealTime.NowDouble + 0.25;
	}

	public override void Tick()
	{
		base.Tick();
		if ( !IsVisible ) return;
		var now = RealTime.NowDouble;
		if ( _after != 0 && now >= _after )
		{
			_after = 0;
			_expires = now + 5;
			_request = Guid.NewGuid();
			var hub = SBHub.Find();
			if ( hub is not null ) hub.Web.Inspect( hub, this, _request, _host );
		}
		if ( _request != Guid.Empty && now >= _expires )
		{
			_badge.Set( "Domain check unavailable", "warn" );
			_request = Guid.Empty;
		}
	}

	public void Reply( Guid ticket, bool allowed, bool manage )
	{
		if ( ticket != _request || ticket == Guid.Empty ) return;
		_request = Guid.Empty;
		Trusted = allowed;
		_badge.Set( allowed ? "Whitelisted" : manage ? "Not whitelisted" : "Ask an owner to whitelist", allowed ? "ok" : "warn" );
		_manage.SetClass( "hidden", allowed || !manage );
	}
}
