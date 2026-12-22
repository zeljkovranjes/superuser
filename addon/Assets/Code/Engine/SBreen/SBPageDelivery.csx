public sealed class SBPageDelivery
{
	readonly Dictionary<Guid, SBPageTicket> _pages = new Dictionary<Guid, SBPageTicket>();
	readonly Dictionary<SuperuserRemoteRequest, SBPageRequest> _pending = new Dictionary<SuperuserRemoteRequest, SBPageRequest>();
	readonly SuperuserRateLimiter _opens = new SuperuserRateLimiter( 4, 1 );
	readonly SBWindowLimit _global = new SBWindowLimit( 48, 60 );
	SBRegistryHost _relay;
	SBDocumentScreen _screen;
	string _current;
	SuperuserRemoteNativeText _text;

	public void Clear()
	{
		_relay?.Link.Clear();
		_relay = null;
		_pages.Clear();
		_pending.Clear();
		Close( _current );
	}

	void Close( string id )
	{
		if ( id != _current ) return;
		if ( _screen is not null && _screen.IsValid() ) _screen.Close();
		_screen = null;
		_current = null;
	}

	public void Disconnect( Connection client )
	{
		_pages.Remove( client.Id );
		_opens.Forget( client.Id.ToString() );
	}

	void Revoke( SBHub hub, SBPageTicket entry )
	{
		_pages.Remove( entry.Client.Id );
		if ( entry.Client == Connection.Local ) Close( entry.Id );
		else using ( Rpc.FilterInclude( entry.Client ) ) hub.OfferPage( entry.Id, "" );
	}

	public void Stop( SBHub hub, SBInstance script )
	{
		if ( _pages.Count == 0 ) return;
		foreach ( var entry in _pages.Values.ToList() )
			if ( entry.Script == script && !script.Enabled( entry.Gate ) ) Revoke( hub, entry );
	}

	public void PolicyChanged( SBHub hub, string domains )
	{
		if ( _pages.Count == 0 ) return;
		foreach ( var entry in _pages.Values.ToList() )
		{
			if ( Revoked( entry.Urls, domains ) || Revoked( entry.Images, domains ) ) Revoke( hub, entry );
		}
	}

	static bool Revoked( List<string> urls, string domains )
	{
		foreach ( var url in urls )
			if ( url != "" && url != "-" && !SBPageBundle.Allowed( url, domains ) ) return true;
		return false;
	}

	public bool Send( SBHub hub, SBInstance script, Connection player, SBPageBundle bundle )
	{
		if ( player is null || !_opens.Allow( player.Id.ToString(), RealTime.NowDouble, 1 ) ) return false;
		var key = script.Program.Id + ".reader_style";
		var registry = script.State.Settings.Registry;
		var definition = registry.Definition( key );
		bundle.Style = null;
		if ( definition is not null && definition.Module == script.Program.Id && definition.Document && definition.Kind == "text" )
		{
			try { bundle.Style = SBReaderStyle.Read( registry.Value( key ) ); }
			catch ( Exception ) { bundle.Style = null; }
		}
		bundle.DismissKey = SBReaderDismiss.Key( script, bundle );
		if ( script.Program.Grants.Contains( "ui.web_view" ) ) bundle.AdmitImages( SBTrustedDomains.Read( script.State ) );
		var payload = bundle.Encode();
		if ( payload.Length > SBPageBundle.MaximumPacket ) return false;
		var entry = new SBPageTicket { Client = player, Script = script, Gate = script.Gate, Urls = bundle.Urls, Images = bundle.Images, Expiry = RealTime.NowDouble + 600 };
		_pages[player.Id] = entry;
		if ( player == Connection.Local ) Receive( hub, entry.Id, payload );
		else using ( Rpc.FilterInclude( player ) ) hub.OfferPage( entry.Id, payload );
		return true;
	}

	public void Receive( SBHub hub, string token, string packet )
	{
		if ( !SuperuserHost.HasLocalPlayer() || token is null || token.Length != 36 || SBHub.Find() != hub
			|| hub.GameObject.Network.Owner is not null || SuperuserHost.IsEditing( hub.Scene ) ) return;
		if ( packet == "" ) { Close( token ); return; }
		SBPageBundle data;
		try { data = SBPageBundle.Decode( packet ); }
		catch ( Exception ) { return; }
		if ( data is null || data.Automatic && data.DismissKey != "" && SBReaderDismiss.Skips( data.DismissKey ) ) return;
		// The scene may predate installation of the optional reader input system.
		Close( _current );
		_current = token;
		_screen = SBDocumentScreen.Open( hub, token, data );
	}

	public void Request( SBHub hub, string token, int index )
	{
		if ( _current != token || _screen is null || !_screen.IsValid() ) return;
		if ( SuperuserHost.IsHostMachine() ) Fetch( hub, Connection.Local, token, index );
		else hub.RequestPage( token, index );
	}

	public void Fetch( SBHub hub, Connection client, string token, int index )
	{
		if ( !SuperuserHost.IsHostMachine() || client is null || token is null || token.Length != 36 || index < 0 || index >= SBPageBundle.MaximumTabs
			|| hub.GameObject.Network.Owner is not null || !_pages.ContainsKey( client.Id ) ) return;
		var entry = _pages[client.Id];
		if ( entry.Client != client || entry.Id != token || index >= entry.Urls.Count || entry.Expiry < RealTime.NowDouble || (entry.Used & (1 << index)) != 0 ) return;
		entry.Used |= 1 << index;
		var request = new SBPageRequest { Script = entry.Script, Gate = entry.Gate, Page = entry, Index = index, Url = entry.Urls[index] };
		if ( !entry.Script.Program.Grants.Contains( "ui.web_view" ) || !Read( request, "GET" ) ) Reply( hub, request, "", "" );
	}

	public bool Read( SBPageRequest request, string method )
	{
		var script = request.Script;
		var state = script.State;
		if ( !SuperuserHost.IsHostMachine() || !state.IsReady || state.IsMigrated || !script.Enabled( request.Gate ) || !state.Modules.Scripts.Active.Contains( script )
			|| request.Page is null && !script.Program.Grants.Contains( "http.read" ) || _pending.Count >= 8
			|| !SBPageBundle.Allowed( request.Url, SBTrustedDomains.Read( state ) ) || !script.AdmitRead() || !_global.Allow( RealTime.NowDouble ) ) return false;
		try { _relay ??= SBRegistryHost.Transport(); }
		catch ( Exception ) { return false; }
		_text ??= new SuperuserRemoteNativeText();
		var call = new SuperuserRemoteRequest { Op = "document", Query = "id=" + script.Program.Id + "&method=" + method + "&url=" + _text.Text64( request.Url ) + "&a=" + _relay.Selector };
		_pending.Add( call, request );
		if ( !script.Starting ) _relay.Link.Send( call );
		return true;
	}

	// Read already checked access and reserved queue space. No relay call leaves the host before commit.
	public void FinishStart( SBInstance script, bool accepted )
	{
		if ( _pending.Count == 0 ) return;
		foreach ( var call in _pending.Keys.ToList() )
		{
			if ( _pending[call].Script != script ) continue;
			if ( accepted ) _relay.Link.Send( call );
			else _pending.Remove( call );
		}
		if ( _pending.Count == 0 ) _relay = null;
	}

	public void Deliver( string token, int index, string text, string format )
	{
		if ( token == _current && _screen is not null && _screen.IsValid() ) _screen.Deliver( token, index, text, format );
	}

	void Reply( SBHub hub, SBPageRequest request, string text, string format )
	{
		var page = request.Page;
		if ( !_pages.ContainsKey( page.Client.Id ) || _pages[page.Client.Id] != page ) return;
		if ( page.Client == Connection.Local ) Deliver( page.Id, request.Index, text, format );
		else using ( Rpc.FilterInclude( page.Client ) ) hub.PageResult( page.Id, request.Index, text, format );
	}

	public void Tick( SBHub hub )
	{
		if ( _pending.Count == 0 ) return;
		if ( !SuperuserHost.IsHostMachine() ) { Clear(); return; }
		var link = _relay.Link;
		link.Tick( RealTime.Now );
		var call = link.Next();
		if ( call is null ) return;
		var request = _pending[call];
		_pending.Remove( call );
		if ( _pending.Count == 0 ) _relay = null;
		var script = request.Script;
		if ( !script.Enabled( request.Gate ) || script.State.IsMigrated || !script.State.Modules.Scripts.Active.Contains( script ) ) return;
		var status = 0;
		var body = "";
		var format = "";
		if ( SBPageBundle.Allowed( request.Url, SBTrustedDomains.Read( script.State ) ) && !string.IsNullOrEmpty( call.Answer ) && call.Answer.Length <= 30000 )
		{
			try
			{
				var reply = SuperuserJson.Parse( call.Answer );
				if ( reply["ok"].GetValue<bool>() )
				{
					var code = SuperuserJson.Long( reply, "status", "document" );
					var kind = SuperuserJson.Text( reply, "format", 8, "document" );
					if ( code >= 200 && code < 300 && (kind == "html" || kind == "text" || kind == "markdown" || kind == "json") )
					{
						body = SuperuserJson.Text( reply, "content", 4096, "document" );
						format = kind;
						status = (int)code;
					}
				}
			}
			catch ( Exception ) { status = 0; }
		}
		if ( request.Page is not null ) Reply( hub, request, status == 0 ? "" : body, format );
		else script.Observer( "http.response", new List<SBValue> { SBDataValue.Text( request.Key ), SBDataValue.Int( status ), SBDataValue.Text( format ), SBDataValue.Text( body ) } );
	}
}
