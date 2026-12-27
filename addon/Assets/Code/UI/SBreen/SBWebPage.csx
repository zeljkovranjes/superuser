/// <summary>
/// One website page from a domain the owner trusts, drawn by Steam's browser. s&box refuses private networks, files, bare
/// addresses and Steam's own sites on every navigation, but not another public site, and we only hear of it afterwards. So the page closes once it has
/// left its site, and it never gets the keyboard: nobody can type a password into a copied login form.
/// </summary>
public sealed class SBWebPage : Sandbox.UI.WebPanel
{
	const float WaitSeconds = 15f;
	const float ClickSeconds = 2f;

	readonly string _host;
	SuperuserStatusMark _wait;
	float _start;
	float _deadline;
	float _clicked = -100f;
	bool _ended;
	bool _returning;

	public string Address { get; private set; }

	/// <summary>It didn't load, or went to another site by itself.</summary>
	public System.Action Failed;

	/// <summary>The player followed a link to another site. The page itself goes back to its address.</summary>
	public System.Action<string> Left;

	public SBWebPage( string address, string host, float delay )
	{
		Address = address;
		_host = host;
		_start = RealTime.Now + delay;
		AcceptsFocus = false;
		AddClass( "document-web" );
		Wait();
	}

	void Wait()
	{
		_deadline = 0f;
		RemoveClass( "ready" );
		_wait ??= SuperuserStatusMark.Waiting( this, "document-web-wait" );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		if ( e.MouseButton == MouseButtons.Left ) base.OnMouseDown( e );
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		if ( e.MouseButton != MouseButtons.Left ) return;
		_clicked = RealTime.Now;
		base.OnMouseUp( e );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _ended ) return;
		var now = RealTime.Now;
		if ( _deadline == 0f )
		{
			if ( now < _start ) return;
			_deadline = now + WaitSeconds;
			Url = Address;
			return;
		}
		if ( _wait is not null )
		{
			// The first drawn frame of the browser becomes this panel's background
			if ( SBWebPolicy.Stays( Url, _host ) && Style.BackgroundImage is not null )
			{
				_wait.Delete( true );
				_wait = null;
				_returning = false;
				AddClass( "ready" );
			}
			else if ( now >= _deadline || !_returning && Elsewhere() ) End();
			return;
		}
		if ( SBWebPolicy.Stays( Url, _host ) ) return;
		if ( now - _clicked > ClickSeconds ) { End(); return; }
		var target = Url;
		_clicked = -100f;
		_returning = true;
		Wait();
		if ( Left is not null ) Left( target );
	}

	// Before its first page the browser has no address, or an empty page's
	bool Elsewhere() => !string.IsNullOrEmpty( Url ) && !Url.StartsWith( "about:" ) && !SBWebPolicy.Stays( Url, _host );

	void End()
	{
		_ended = true;
		if ( Failed is not null ) Failed();
	}
}
