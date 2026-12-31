/// <summary>The card of a server that isn't linked: the address, the pairing secret, and how to host the backend.</summary>
public sealed class SUNetSetup : Sandbox.UI.Panel
{
	const string Guide = "https://github.com/zeljkovranjes/superuser/blob/main/services/network/README.md";
	const string CloudflareGuide = "https://github.com/zeljkovranjes/superuser/blob/main/services/network/cloudflare/README.md";
	const string SelfHostedGuide = "https://github.com/zeljkovranjes/superuser/blob/main/services/network/selfhosted/README.md";

	SUNetSection _section;
	SuperuserTextField _address;
	SuperuserSecretField _secret;
	SuperuserToggle _local;
	SuperuserToggle _remote;
	SuperuserButton _link;
	Sandbox.UI.Label _result;
	Sandbox.UI.Panel _form;
	Sandbox.UI.Panel _wait;
	Sandbox.UI.Label _code;
	Sandbox.UI.Label _waitText;
	SuperuserButton _open;
	Sandbox.UI.Panel _guide;
	Sandbox.UI.Label _chevron;
	int _request;

	public SUNetSetup( SUNetSection section )
	{
		_section = section;
		AddClass( "net-setup superuser-scroll" );
		var card = AddChild<Sandbox.UI.Panel>( "net-card ui-card" );
		SuperuserIcons.Add( card, "globe" ).AddClass( "net-card-icon" );
		SUNetWords.Text( card, "Link your servers", "net-card-title" );
		SUNetWords.Text( card, "Link your servers and manage bans and staff for all of them in one place.", "net-card-text" );
		_form = card.AddChild<Sandbox.UI.Panel>( "net-form" );
		SUNetWords.Text( _form, "Network URL", "net-label" );
		_address = SuperuserSearchInput.Plain( _form, "https://network.example.workers.dev", "", 200 );
		SUNetWords.Text( _form, "Pairing Secret", "net-label" );
		var secret = _form.AddChild<Sandbox.UI.Panel>( "key-reveal" );
		_secret = secret.AddChild( new SuperuserSecretField() );
		_secret.Placeholder = SuperuserLocale.Text( "The PAIRING_SECRET of your backend" );
		secret.AddChild( new SuperuserRevealButton( _secret ) );
		SUNetWords.Text( _form, "Only starts the link. You then sign in with your own Steam account, and everything you change for the whole network later is confirmed with it too.", "net-hint" );
		_remote = SUNetOptions.Toggle( _form, _section, SUNetSettings.Remote, "Remote management", "Your network staff can manage this server from the others. Off isolates it: only bans and ranks sync." );
		_local = SUNetOptions.Toggle( _form, _section, SUNetSettings.AllowLocal, "Allow Local/LAN Network Host", "For a backend on this machine or your own network. Other addresses than localhost also need the server started with -allowlocalhttp." );
		System.Action link = Link;
		_link = SUNetWords.Button( _form, "Verify with Steam & Link Server", "primary net-wide", link );
		_wait = card.AddChild<Sandbox.UI.Panel>( "net-wait hidden" );
		_waitText = SUNetWords.Text( _wait, "", "net-card-text" );
		_code = SUNetWords.Text( _wait, "", "net-code" );
		var actions = _wait.AddChild<Sandbox.UI.Panel>( "net-actions ui-footer" );
		System.Action cancel = () => { _section.Run( "network unlink", "Cancelled." ); };
		SUNetWords.Button( actions, "Cancel", "secondary", cancel );
		System.Action open = () => { SUNetClient.Show( _section.Network.JobUrl ); };
		_open = SUNetWords.Button( actions, "Open Sign-In Page", "primary", open );
		_result = SUNetWords.Text( card, "", "net-hint error hidden" );

		System.Action toggle = () =>
		{
			var show = _guide.HasClass( "hidden" );
			_guide.SetClass( "hidden", !show );
			SuperuserIcons.Set( _chevron, show ? "chevron-down" : "chevron-right" );
		};
		var fold = SUNetWords.Button( card, "Self-Hosting Guide", "ghost net-fold", toggle );
		_chevron = SuperuserIcons.Add( fold, "chevron-right" );
		fold.SetChildIndex( _chevron, 0 );
		_guide = card.AddChild<Sandbox.UI.Panel>( "net-guide hidden" );
		SUNetWords.Text( _guide, "The backend is yours: a small program that keeps the shared bans and ranks. Pick one of two ways to run it, then enter its address above.", "net-hint" );
		Way( "Cloudflare (free, no server needed)", "cd services/network/cloudflare\nnpx wrangler d1 create superuser-network\nnpx wrangler secret put OWNER_STEAM_ID\nnpx wrangler secret put PAIRING_SECRET\nnpx wrangler deploy", CloudflareGuide );
		Way( "Docker (your own machine or VPS)", "cd services/network/selfhosted\ncp .env.example .env\ndocker compose up -d", SelfHostedGuide );
		System.Action guide = () => { Game.Overlay.OpenUrl( Guide ); };
		SUNetWords.Button( _guide, "Open the full guide", "secondary", guide );
	}

	void Way( string title, string commands, string url )
	{
		var head = _guide.AddChild<Sandbox.UI.Panel>( "net-way" );
		SUNetWords.Text( head, title, "net-label" );
		System.Action open = () => { Game.Overlay.OpenUrl( url ); };
		SUNetWords.Button( head, "Steps", "ghost", open );
		_guide.AddChild( new Sandbox.UI.Label( commands, "net-commands" ) );
	}

	void Say( string text )
	{
		_result.Text = text;
		_result.SetClass( "hidden", text == "" );
	}

	void Link()
	{
		var url = (_address.Text ?? "").Trim();
		var problem = SUNetAddress.Problem( url, _local.Value );
		_address.SetClass( "invalid", problem is not null );
		_secret.SetClass( "invalid", _secret.Secret.Length < 16 );
		if ( problem is not null || _secret.Secret.Length < 16 )
		{
			Say( SuperuserLocale.Text( problem ?? "The pairing secret has at least 16 characters." ) );
			return;
		}
		Say( "" );
		_request = _section.RunSecret( "network link " + SuperuserMenuLines.Quote( url ) + " " + SuperuserMenuLines.Quote( _secret.Secret ) );
		_secret.Forget();
	}

	/// <summary>The page closed: a typed secret doesn't stay in it.</summary>
	public void Forget() => _secret.Forget();

	public void Refresh()
	{
		var network = _section.Network;
		var owner = _section.Data.IsOwner();
		var pairing = network.State == SUNetSync.Pairing;
		_form.SetClass( "hidden", pairing );
		_wait.SetClass( "hidden", !pairing );
		_link.SetEnabled( owner, SuperuserLocale.Text( "Only this server's owners can link it." ) );
		SUNetOptions.Bind( _local, _section, SUNetSettings.AllowLocal );
		SUNetOptions.Bind( _remote, _section, SUNetSettings.Remote );
		if ( pairing )
		{
			var ready = network.JobUrl != "";
			_waitText.Text = SuperuserLocale.Text( ready ? "Check that the page in the Steam overlay shows this code, then sign in as the network owner." : "Asking the network…" );
			_code.Text = network.JobCode;
			_code.SetClass( "hidden", !ready );
			_open.SetClass( "hidden", !ready );
			Say( "" );
			return;
		}
		var result = _request == 0 ? null : _section.Data.Result( _request );
		if ( result is not null && result.State == "failed" ) Say( result.Text );
		else if ( network.JobKind == "link" && network.JobState == "failed" ) Say( network.JobText );
	}
}
