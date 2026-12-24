/// <summary>Local to one menu client. A host can advertise a public catalog, never choose the endpoint,
/// viewer or device key. Only a successful signed poll promotes a pending link to a saved session.</summary>
public sealed class SBSteamAccount
{
	const int Lifetime = 30 * 24 * 60 * 60;
	const string SignIn = "Sign in with Steam";
	public bool Indexed { get; private set; }
	public bool PublicHost { get; private set; }
	public bool SignedIn => _device is not null;
	public int Revision { get; private set; }
	SBRegistryHost _device;
	string _viewer = "";
	long _expires;
	double _nextCheck;
	string Path => "superuser/private/registry-steam-" + _viewer + ".cfg";

	SuperuserModal _modal;
	Sandbox.UI.Panel _parent;
	Sandbox.UI.Label _message;
	SuperuserRemoteLink _pair;
	string _id;
	string _pendingKey;
	double _deadline;
	double _pollAt;
	double _retryAt;

	public static SuperuserButton Button( Sandbox.UI.Panel bar )
	{
		System.Action start = () =>
		{
			var hub = SBHub.Find();
			if ( hub is not null && SBClient.Allowed( bar ) ) hub.Client.Steam.Begin( bar );
		};
		return bar.AddChild( new SuperuserButton( SignIn, "secondary hidden", start ) );
	}

	public void Use( JsonObject index )
	{
		var catalog = SuperuserMenuHostRows.Bool( index, "publicCatalog" );
		if ( !Indexed || catalog != PublicHost )
		{
			Reset();
			Indexed = true;
			PublicHost = catalog;
		}
		if ( PublicHost ) Refresh();
	}

	public void Reset()
	{
		Close();
		CancelRequest();
		_device = null;
		_viewer = "";
		Indexed = false;
		PublicHost = false;
		Revision++;
	}

	// Check again before signing, not just when the account UI was built. Never replay a click
	// from one user as another user, even if both have remembered accounts on this computer.
	public bool Refresh()
	{
		_nextCheck = RealTime.NowDouble + 1;
		var viewer = SuperuserHost.HasLocalPlayer() ? Game.SteamId.ToString() : "";
		if ( !SBRegistryWire.Identified( viewer ) ) viewer = "";
		if ( _viewer == viewer )
		{
			if ( !SignedIn || !_device.SignInRequired && _expires > SuperuserUtc.Seconds( DateTime.UtcNow ) ) return false;
			new SuperuserRemoteDisk().Delete( Path );
			_device = null;
			Revision++;
			return true;
		}
		Close();
		_device = null;
		_viewer = viewer;
		Revision++;
		if ( viewer == "" ) return true;
		var disk = new SuperuserRemoteDisk();
		var text = disk.Read( Path );
		if ( text is null ) return true;
		try
		{
			var saved = SuperuserJson.Parse( text );
			var now = SuperuserUtc.Seconds( DateTime.UtcNow );
			_expires = SuperuserJson.Long( saved, "expires", "registry" );
			if ( _expires > now && _expires <= now + Lifetime && saved["steam"].GetValue<string>() == viewer )
				_device = SBRegistryHost.Device( viewer, saved["key"].GetValue<string>() );
		}
		catch ( Exception ) { /* A malformed session is private, including any JSON diagnostics. */ }
		if ( !SignedIn ) disk.Delete( Path );
		return true;
	}

	public void Request( string op, string json, System.Action<string> result ) => _device.DeviceRequest( op, json, result );

	public void CancelRequest()
	{
		if ( SignedIn ) _device.CancelDevice();
	}

	void Begin( Sandbox.UI.Panel parent )
	{
		if ( !PublicHost || SignedIn || _modal is not null ) return;
		Refresh();
		if ( SignedIn ) return;
		if ( _viewer == "" || RealTime.NowDouble < _retryAt )
		{
			SuperuserToasts.Show( parent, _viewer == "" ? "Sign in to Steam first." : "Wait a few seconds before starting another sign-in.", "error", "", null );
			return;
		}
		_retryAt = RealTime.NowDouble + 10;
		_deadline = RealTime.NowDouble + 300;
		_parent = parent;
		_modal = SuperuserModal.Open( parent, "sm", SignIn, "Registry · " + _viewer );
		_message = _modal.Body.AddChild( new Sandbox.UI.Label( "Requesting a sign-in code…", "modal-text" ) );
		System.Action cancel = _modal.Close;
		_modal.AddAction( "Cancel", "ghost", cancel );
		System.Action closed = ClearPair;
		_modal.Layer.Closed = closed;
		_pair = new SuperuserRemoteLink( SBRegistryHost.DefaultUrl, null, SuperuserHostState.SharedRequests() );
		var request = new SuperuserRemoteRequest();
		request.Op = "steam-start";
		request.Query = "steam=" + _viewer;
		_pair.Send( request );
	}

	void ClearPair()
	{
		if ( _pair is not null ) _pair.Clear();
		_pair = null;
		_id = null;
		_pendingKey = null;
		_pollAt = 0;
		_message = null;
		_parent = null;
		_modal = null;
	}

	void Close()
	{
		if ( _modal is null ) return;
		if ( _modal.IsValid() ) _modal.Close();
		if ( _modal is not null ) ClearPair();
	}

	void ShowCode( JsonObject reply )
	{
		var id = reply["device"].GetValue<string>();
		var key = reply["key"].GetValue<string>();
		var code = reply["code"].GetValue<string>();
		if ( !SuperuserNetworkHash.IsHex( id ) || !SBRegistryWire.Digest( key ) || !SuperuserSteamId.IsDigits( code ) || code.Length != 6 )
			throw new Exception( "Invalid Steam challenge." );
		_id = id;
		_pendingKey = key;
		_pair = new SuperuserRemoteLink( SBRegistryHost.DefaultUrl, new SuperuserRemoteNativeText().Utf8( key ), SuperuserHostState.SharedRequests() );
		_message.Text = "Your code: " + code + "\n\nOnly approve the matching code for your Steam account. Enter credentials only on Steam. This code expires in 5 minutes. This device will stay signed in for 30 days.";
		System.Action open = () =>
		{
			if ( _id != id || _viewer != Game.SteamId.ToString() || RealTime.NowDouble >= _deadline || !SBClient.Allowed( _parent ) ) return;
			Game.Overlay.OpenUrl( SBRegistryHost.DefaultUrl + "/steam/link?device=" + id );
			if ( _pollAt == 0 ) _pollAt = RealTime.NowDouble + 4;
		};
		_modal.AddAction( "Continue to Steam", "primary", open );
	}

	void Linked()
	{
		_device = SBRegistryHost.Device( _viewer, _pendingKey );
		_expires = SuperuserUtc.Seconds( DateTime.UtcNow ) + Lifetime;
		var saved = new JsonObject();
		saved["steam"] = JsonValue.Create( _viewer );
		saved["expires"] = JsonValue.Create( _expires );
		saved["key"] = JsonValue.Create( _pendingKey );
		var stored = SuperuserRemoteDisk.Put( Path, saved.ToJsonString() ) is null;
		Revision++;
		SuperuserToasts.Show( _parent, stored ? "Signed in to the Registry with Steam." : "Signed in, but this device could not save the session.", stored ? "ok" : "info", "", null );
		Close();
	}

	public void Tick( bool personal )
	{
		if ( !PublicHost ) return;
		if ( personal ) { _device.TickDevice(); return; }
		var now = RealTime.NowDouble;
		if ( now >= _nextCheck ) Refresh();
		if ( _modal is null ) return;
		if ( !_modal.IsValid() || !_parent.IsValid() || !SBClient.Allowed( _parent ) || _viewer != Game.SteamId.ToString() ) { Close(); return; }
		if ( now >= _deadline )
		{
			SuperuserToasts.Show( _parent, "The code expired. Sign in again for a new code.", "error", "", null );
			Close();
			return;
		}
		try
		{
			_pair.Tick( RealTime.Now );
			var response = _pair.Next();
			if ( response is not null )
			{
				var reply = SuperuserJson.Parse( response.Answer );
				if ( !reply["ok"].GetValue<bool>() ) throw new Exception( "Steam sign-in refused." );
				if ( _id is null ) ShowCode( reply );
				else if ( reply["linked"].GetValue<bool>() ) Linked();
				else _pollAt = now + 4;
				return;
			}
			if ( _pollAt == 0 || now < _pollAt || _pair.Busy != 0 ) return;
			var request = new SuperuserRemoteRequest();
			request.Op = "steam-poll";
			request.Query = "device=" + _id;
			_pair.Send( request );
		}
		catch ( Exception )
		{
			SuperuserToasts.Show( _parent, "Steam sign-in could not be confirmed. Check your account and try again.", "error", "", null );
			Close();
		}
	}
}
