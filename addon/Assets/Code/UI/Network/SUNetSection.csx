/// <summary>
/// The Network page: linking this server when it isn't, else a status strip over four tabs. It always shows the network as this
/// server knows it, also while the menu shows another server.
/// </summary>
public sealed class SUNetSection : SuperuserMenuSection
{
	Sandbox.UI.Panel _body;
	SUNetSetup _setup;
	Sandbox.UI.Panel _linked;
	SUNetStrip _strip;
	SuperuserSegmented _tabs;
	SUNetServers _servers;
	SUNetBans _bans;
	SUNetStaffTab _staff;
	SUNetOptions _options;
	SuperuserMenuData _data;
	int _version = -1;
	int _job = -1;
	string _jobState = "";
	List<int> _secrets = new List<int>();

	public override string Id() => "network";
	public override string Title() => SuperuserLocale.Text( "Network" );
	public override string Icon() => "globe";
	public override int Order() => 57;
	public override string Permission() => SuperuserPermissions.NetworkManage;
	public override float PopWidth() => 900f;
	public override float PopHeight() => 600f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.StyleSheet.Load( "/Code/UI/Network/SUNet.scss" );
		_setup = body.AddChild( new SUNetSetup( this ) );
		_linked = body.AddChild<Sandbox.UI.Panel>( "net-linked hidden" );
		_strip = _linked.AddChild( new SUNetStrip( this ) );
		var nav = _linked.AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_tabs.Add( "servers", SuperuserLocale.Text( "Servers" ), "", "" );
		_tabs.Add( "bans", SuperuserLocale.Text( "Network Bans & History" ), "", "" );
		_tabs.Add( "staff", SuperuserLocale.Text( "Network Staff" ), "", "" );
		_tabs.Add( "options", SuperuserLocale.Text( "Sync & Settings" ), "", "" );
		_servers = _linked.AddChild( new SUNetServers( this ) );
		_bans = _linked.AddChild( new SUNetBans( this ) );
		_staff = _linked.AddChild( new SUNetStaffTab( this ) );
		_options = _linked.AddChild( new SUNetOptions( this ) );
		_tabs.Set( "servers", false );
		System.Action<string> change = tab => { Tab(); };
		_tabs.Changed = change;
		Tab();
	}

	void Tab()
	{
		_servers.SetClass( "hidden", _tabs.Value != "servers" );
		_bans.SetClass( "hidden", _tabs.Value != "bans" );
		_staff.SetClass( "hidden", _tabs.Value != "staff" );
		_options.SetClass( "hidden", _tabs.Value != "options" );
		_version = -1;
	}

	public override void Open( string key )
	{
		if ( _tabs is null || key != "servers" && key != "bans" && key != "staff" && key != "options" ) return;
		_tabs.Set( key, false );
		Tab();
	}

	public override void Shown()
	{
		_data = SuperuserMenuSections.Local( _body );
		_version = -1;
		// What was answered before this page was opened isn't news
		_job = _data.Network.JobNumber;
		_jobState = _data.Network.JobState;
	}

	public override void Hidden()
	{
		_setup.Forget();
		_servers.CloseLook();
		if ( _data is null ) return;
		foreach ( var list in new string[] { "network.bans", "network.staff" } ) _data.ForgetPages( list );
	}

	public SuperuserMenuData Data => _data;
	public SUNetClient Network => _data.Network;
	public Sandbox.UI.Panel Body => _body;

	/// <summary>Whether they may do more than look at the server list.</summary>
	public bool MayManage => _data.Has( SuperuserPermissions.NetworkManage );

	public override void Update()
	{
		if ( _data is null ) return;
		// A command with the pairing secret leaves nothing of it behind in the menu
		for ( var i = _secrets.Count - 1; i >= 0; i-- )
		{
			var sent = _data.Result( _secrets[i] );
			if ( sent is not null && !sent.Sent ) continue;
			if ( sent is not null ) sent.Command = "network";
			_secrets.RemoveAt( i );
		}
		if ( _version == _data.Version() ) return;
		_version = _data.Version();
		var network = Network;
		var linked = network.IsLinked;
		_setup.SetClass( "hidden", linked );
		_linked.SetClass( "hidden", !linked );
		if ( _job != network.JobNumber || _jobState != network.JobState )
		{
			_job = network.JobNumber;
			_jobState = network.JobState;
			if ( (_jobState == "ok" || _jobState == "failed") && network.JobText != "" ) SuperuserToasts.Show( _body, network.JobText, _jobState == "ok" ? "ok" : "error", "", null );
		}
		if ( !linked )
		{
			_setup.Refresh();
			return;
		}
		_strip.Refresh();
		if ( _tabs.Value == "servers" ) _servers.Refresh();
		else if ( _tabs.Value == "bans" ) _bans.Refresh();
		else if ( _tabs.Value == "staff" ) _staff.Refresh();
		else _options.Refresh();
	}

	/// <summary>Runs a command on the server this player is on; the answer shows in the status strip.</summary>
	public int Run( string line, string done )
	{
		var root = SuperuserMenuSections.Root( _body );
		if ( root is null ) return 0;
		// The menu may show another server: this is still about the one they are on
		return _data == root.Data ? root.Change( line, done, "" ) : _data.Run( line );
	}

	/// <summary>Like <see cref="Run"/>, for a line that holds the pairing secret.</summary>
	public int RunSecret( string line )
	{
		var request = _data.Run( line );
		if ( request != 0 ) _secrets.Add( request );
		return request;
	}

	/// <summary>Asks for the pairing secret, typed again for every owner action, and what comes with it.</summary>
	public void AskSecret( SuperuserModal modal, string label, string kind, System.Func<string, string> line )
	{
		SUNetWords.Text( modal.Body, "Pairing secret", "net-label" );
		var row = modal.Body.AddChild<Sandbox.UI.Panel>( "key-reveal" );
		var secret = row.AddChild( new SuperuserSecretField() );
		row.AddChild( new SuperuserRevealButton( secret ) );
		secret.Placeholder = SuperuserLocale.Text( "Typed again each time and never kept" );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		var request = 0;
		System.Action submit = () =>
		{
			if ( request != 0 ) return;
			if ( secret.Secret.Length < 16 )
			{
				secret.AddClass( "invalid" );
				secret.Focus();
				return;
			}
			request = RunSecret( line( SuperuserMenuLines.Quote( secret.Secret ) ) );
			secret.Forget();
			modal.Close();
		};
		modal.AddAction( label, kind, submit );
		secret.Focus();
	}
}
