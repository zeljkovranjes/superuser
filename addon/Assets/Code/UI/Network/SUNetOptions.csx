/// <summary>Tab 4: how the backend is hosted and how often servers ask it, the main server, and this server's own switches.</summary>
public sealed class SUNetOptions : Sandbox.UI.Panel
{
	const long DayMs = 86400000L;
	SUNetSection _section;
	SuperuserSegmented _mode;
	Sandbox.UI.Label _estimate;
	Sandbox.UI.Panel _meter;
	Sandbox.UI.Panel _fill;
	Sandbox.UI.Label _used;
	SuperuserTextField _budget;
	SuperuserTextField _poll;
	Sandbox.UI.Panel _budgetRow;
	SuperuserDropdown _main;
	SuperuserToggle _confirmAll;
	SuperuserButton _save;
	Sandbox.UI.Label _service;
	List<SuperuserToggle> _toggles = new List<SuperuserToggle>();
	List<string> _keys = new List<string>();
	SuperuserButton _unlink;
	string _shown = "";
	bool _edited;

	public SUNetOptions( SUNetSection section )
	{
		_section = section;
		AddClass( "net-tab net-options superuser-scroll hidden" );
		var hosting = Group( "Hosting" );
		SUNetWords.Text( hosting, "Host Mode", "net-label" );
		_mode = hosting.AddChild( new SuperuserSegmented() );
		foreach ( var mode in new string[] { "cf_free", "cf_paid", "self_hosted" } ) _mode.Add( mode, SuperuserLocale.Text( SUNetWords.Mode( mode ) ), "", "" );
		System.Action<string> pick = mode =>
		{
			_edited = true;
			_poll.Text = (SUNetRules.DefaultPollMs( mode ) / 1000.0).ToString( "0.#" );
			_budget.Text = SUNetRules.DefaultBudget( mode ).ToString();
			Estimate();
		};
		_mode.Changed = pick;
		_estimate = SUNetWords.Text( hosting, "", "net-hint net-estimate" );
		_meter = hosting.AddChild<Sandbox.UI.Panel>( "net-meter" );
		_fill = _meter.AddChild<Sandbox.UI.Panel>( "net-meter-bar" ).AddChild<Sandbox.UI.Panel>( "net-meter-fill" );
		_used = SUNetWords.Text( _meter, "", "net-hint" );
		var limits = hosting.AddChild<Sandbox.UI.Panel>( "net-fields" );
		_poll = Field( limits, "Poll interval (seconds)", 6 );
		_budgetRow = Field( limits, "Requests per day", 9 ).Parent;
		_budget = _budgetRow.GetChild( 1, false ) as SuperuserTextField;
		SUNetWords.Text( hosting, "Main Server", "net-label" );
		_main = hosting.AddChild( new SuperuserDropdown() );
		System.Action<string> main = id => { _edited = true; Estimate(); };
		_main.Changed = main;
		SUNetWords.Text( hosting, "Network ranks are given and removed there, and its ranks decide who may punish on the whole network and manage other servers.", "net-hint" );
		var row = hosting.AddChild<Sandbox.UI.Panel>( "net-toggle" );
		_confirmAll = row.AddChild( new SuperuserToggle() );
		var words = row.AddChild<Sandbox.UI.Panel>( "net-toggle-words" );
		SUNetWords.Text( words, "Confirm every remote action", "net-toggle-name" );
		SUNetWords.Text( words, "Ask for the Steam confirmation page for each remote kick and message too, not only for restarts, maps, modules, settings and ranks.", "net-hint" );
		System.Action<bool> all = on => { _edited = true; Estimate(); };
		_confirmAll.Changed = all;
		var actions = hosting.AddChild<Sandbox.UI.Panel>( "net-actions ui-footer" );
		_service = SUNetWords.Text( actions, "", "net-hint net-service" );
		System.Action save = Save;
		_save = SUNetWords.Button( actions, "Save for the Network", "primary", save );

		var security = Group( "Security & Local Options" );
		Local( security, SUNetSettings.AllowLocal, "Allow Local/LAN Network Host", "Let the network's address be on this machine or your own network, over plain http. Other addresses than localhost also need the server started with -allowlocalhttp." );
		Local( security, SUNetSettings.Remote, "Remote management", "Other linked servers can look at this one and send it commands. Off isolates it: only its name and whether it is online are shared. Bans and ranks still sync." );
		Local( security, SUNetSettings.ConfirmLocal, "Confirm local actions with Steam", "Restarts, map changes and module switches on this server also need the page in the Steam overlay. For mistakes and misused staff accounts. It can't protect a server that is itself hacked." );
		Local( security, SUNetSettings.Restarts, "My host starts this server again", "Superuser can only stop a server. Turn this on once you know that systemd, Docker or your game panel starts it again by itself. Restart is offered only then." );
		var leave = security.AddChild<Sandbox.UI.Panel>( "net-actions ui-footer" );
		System.Action unlink = Unlink;
		_unlink = SUNetWords.Button( leave, "Unlink This Server", "destructive", unlink );
	}

	Sandbox.UI.Panel Group( string title )
	{
		SuperuserSectionHeader.Add( this, SuperuserLocale.Text( title ) );
		return AddChild<Sandbox.UI.Panel>( "net-group ui-card" );
	}

	SuperuserTextField Field( Sandbox.UI.Panel parent, string label, int most )
	{
		var box = parent.AddChild<Sandbox.UI.Panel>( "net-field" );
		SUNetWords.Text( box, label, "net-hint" );
		var field = SuperuserSearchInput.Plain( box, "", "", most );
		System.Func<string, bool> typed = key => { _edited = true; return false; };
		field.Keys = typed;
		return field;
	}

	void Local( Sandbox.UI.Panel parent, string key, string title, string about )
	{
		_toggles.Add( Toggle( parent, _section, key, title, about ) );
		_keys.Add( key );
	}

	/// <summary>A switch for one of this server's own network settings, which only its owners change.</summary>
	public static SuperuserToggle Toggle( Sandbox.UI.Panel parent, SUNetSection section, string key, string title, string about )
	{
		var row = parent.AddChild<Sandbox.UI.Panel>( "net-toggle" );
		var toggle = row.AddChild( new SuperuserToggle() );
		var words = row.AddChild<Sandbox.UI.Panel>( "net-toggle-words" );
		SUNetWords.Text( words, title, "net-toggle-name" );
		SUNetWords.Text( words, about, "net-hint" );
		System.Action<bool> change = on => { section.Run( "set " + key + " " + (on ? "true" : "false"), "" ); };
		toggle.Changed = change;
		return toggle;
	}

	public static void Bind( SuperuserToggle toggle, SUNetSection section, string key )
	{
		foreach ( var setting in section.Data.Settings() )
			if ( setting.Key == key ) toggle.Set( setting.Value == "true", false );
		toggle.SetClass( "disabled", !section.Data.IsOwner() );
	}

	public void Refresh()
	{
		var network = _section.Network;
		for ( var i = 0; i < _toggles.Count; i++ ) Bind( _toggles[i], _section, _keys[i] );
		_unlink.SetEnabled( _section.Data.IsOwner(), SuperuserLocale.Text( "Only this server's owners can do that." ) );
		_service.Text = network.Service + (network.Address == "" ? "" : "  ·  " + network.Address);
		var text = network.Mode + network.Budget + network.BasePollMs + network.Main + network.ConfirmAll + network.Servers.Count;
		foreach ( var server in network.Servers ) text += server.Name;
		if ( text != _shown )
		{
			_shown = text;
			_edited = false;
			_mode.Set( network.Mode, false );
			_poll.Text = (network.BasePollMs / 1000.0).ToString( "0.#" );
			_budget.Text = network.Budget.ToString();
			_confirmAll.Set( network.ConfirmAll, false );
			_main.ClearChoices();
			foreach ( var server in network.Servers ) _main.Add( server.Id, server.Name );
			_main.Set( network.Main, false );
		}
		Estimate();
	}

	public override void Tick()
	{
		base.Tick();
		if ( IsVisible && _edited && Time.Now % 0.5f < Time.Delta ) Estimate();
	}

	long PollMs() => SuperuserArgumentParser.IsNumber( (_poll.Text ?? "").Trim() ) ? (long)(SuperuserArgumentParser.ReadNumber( _poll.Text.Trim() ) * 1000.0) : 0;
	long Budget() => SuperuserArgumentParser.IsInteger( (_budget.Text ?? "").Trim() ) ? SuperuserArgumentParser.ReadInteger( _budget.Text.Trim() ) : 0;

	// What the chosen numbers mean for the servers linked now, all of them full of players the whole day
	void Estimate()
	{
		var network = _section.Network;
		var servers = Math.Max( 1, network.Servers.Count );
		var self = _mode.Value == "self_hosted";
		_budgetRow.SetClass( "hidden", self );
		var poll = SUNetRules.PollMs( _mode.Value, PollMs(), Budget(), servers );
		if ( poll <= 0 ) poll = 1000;
		var daily = servers * DayMs / poll;
		_estimate.Text = $"{servers} linked servers: each asks every {SUNetWords.Interval( poll )} while players are on it, about {daily:N0} requests a day at most." + (self ? "" : $" An empty server asks every 2 minutes.");
		_meter.SetClass( "hidden", self || _mode.Value != network.Mode );
		if ( network.Budget > 0 )
		{
			var share = Math.Clamp( network.Used * 100.0 / network.Budget, 0.0, 100.0 );
			_fill.Style.Width = Sandbox.UI.Length.Percent( (float)share );
			_fill.SetClass( "high", share >= 80.0 );
			_used.Text = $"{network.Used:N0} of {network.Budget:N0} requests used today" + (share >= 80.0 ? ". Servers ask less often until midnight UTC." : "");
		}
		var why = !_section.Network.IsNetworkOwner ? "Only the network owner can do that." : !network.Online ? "The network can't be reached." : Changed() == "" ? "Nothing changed." : "";
		_save.SetEnabled( why == "", SuperuserLocale.Text( why ) );
	}

	// What differs, as /network config reads it: "host_mode=cf_paid,base_poll_ms=5000"
	string Changed()
	{
		var network = _section.Network;
		var changes = new List<string>();
		var mode = _mode.Value != network.Mode;
		if ( mode ) changes.Add( "host_mode=" + _mode.Value );
		if ( PollMs() > 0 && (mode || PollMs() != network.BasePollMs) ) changes.Add( "base_poll_ms=" + PollMs() );
		if ( _mode.Value != "self_hosted" && Budget() > 0 && (mode || Budget() != network.Budget) ) changes.Add( "daily_budget=" + Budget() );
		if ( _main.Value != network.Main && _main.Value != "" ) changes.Add( "main_server_id=" + _main.Value );
		if ( _confirmAll.Value != network.ConfirmAll ) changes.Add( "confirm_all=" + (_confirmAll.Value ? "true" : "false") );
		return string.Join( ",", changes );
	}

	void Save()
	{
		var change = Changed();
		if ( change == "" ) return;
		var modal = SuperuserModal.Open( _section.Body, "sm", SuperuserLocale.Text( "Save for the Network" ), "" );
		modal.StyleSheet.Load( "/Code/UI/Network/SUNet.scss" );
		SUNetWords.Text( modal.Body, "This changes it for every linked server.", "modal-text" );
		System.Func<string> line = () => "network config " + change;
		_section.AskOwner( modal, SuperuserLocale.Text( "Save" ), "primary", line );
	}

	void Unlink()
	{
		System.Action yes = () => { _section.Run( "network unlink", "" ); };
		SuperuserModal.Confirm( _section.Body, SuperuserLocale.Text( "Unlink This Server" ) + "?", SuperuserLocale.Text( "Bans, gags and ranks of the other servers stop counting here. What was made here stays, here and on the network." ), SuperuserLocale.Text( "Unlink" ), yes );
	}
}
