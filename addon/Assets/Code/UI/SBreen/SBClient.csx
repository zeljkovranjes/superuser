/// <summary>One in-flight transfer per client. A reply cannot complete a newer request or cross a host migration.</summary>
public sealed class SBClient
{
	int _serial;
	int _next;
	int _parts;
	double _deadline;
	StringBuilder _text;
	System.Action<string> _callback;
	double _registryRetry;
	bool _personal;
	bool _inventory;
	public SBSteamAccount Steam { get; private set; } = new SBSteamAccount();
	public bool RegistryPaused => RealTime.NowDouble < _registryRetry;

	public static bool Unavailable( JsonObject reply )
	{
		if ( reply["retryAfter"] is null ) return false;
		var hub = SBHub.Find();
		if ( hub is not null ) hub.Client._registryRetry = RealTime.NowDouble + Math.Clamp( reply["retryAfter"].GetValue<int>(), 1, 60 );
		return true;
	}

	public static bool Busy()
	{
		var hub = SBHub.Find();
		return hub is not null && hub.Client._callback is not null;
	}
	/// <summary>Its requests always go to the server the player is on, so never while the menu shows another one.</summary>
	public static bool Allowed( Sandbox.UI.Panel panel )
	{
		var data = SuperuserMenuSections.Data( panel );
		return data.IsOwner() && data.Remote is null;
	}

	public static void Send( string op, string json, System.Action<string> result )
	{
		var hub = SBHub.Find();
		if ( hub is null ) { result( SBHub.Failure( "Waiting for the host." ) ); return; }
		hub.Client.Start( hub, op, json, result );
	}

	void Start( SBHub hub, string op, string json, System.Action<string> result )
	{
		// Inventory is a polled read. A foreground action can take its slot; advancing the
		// serial below drops the old reply and the picker can request the page again.
		var busy = _callback is not null && (!_inventory || op == "inventory");
		if ( busy || string.IsNullOrEmpty( json ) || json.Length > SBHub.Chunk * SBHub.MaxParts )
		{
			result.Invoke( SBHub.Failure( busy ? "Another request is in progress." : "Request exceeds the transfer limit." ) );
			return;
		}
		// No menu RPC can start a device exchange. Installation and automatic updates always
		// belong to this server, which independently checks its own registry and release pin.
		if ( op.StartsWith( "registry." ) )
		{
			if ( !Steam.Indexed || Steam.PublicHost && Steam.Refresh() )
			{
				result( SBHub.Failure( "Registry account changed. Reopen the Registry." ) );
				return;
			}
			if ( Steam.PublicHost && op != "registry.install" && op != "registry.subscribe" )
			{
				_personal = Steam.SignedIn;
				if ( !_personal && !SBRegistryWire.PublicRead( op ) )
				{
					result( SBHub.Failure( "Sign in with Steam to use this action." ) );
					return;
				}
			}
		}
		_serial++;
		_inventory = op == "inventory";
		_callback = result;
		_deadline = RealTime.NowDouble + 90.0;
		if ( _personal )
		{
			System.Action<string> done = Finish;
			Steam.Request( op, json, done );
			return;
		}
		_next = 0;
		_text = new StringBuilder();
		var parts = SBHub.Pieces( json );
		if ( parts.Count > SBHub.MaxParts ) { Finish( SBHub.Failure( "Request exceeds the transfer limit." ) ); return; }
		for ( int i = 0; i < parts.Count; i++ ) hub.Ask( op, _serial, i, parts.Count, parts[i] );
	}

	public void Receive( int serial, int index, int count, string text )
	{
		if ( _personal || _callback is null || serial != _serial || index != _next || count < 1 || count > SBHub.MaxParts || text is null || text.Length > SBHub.Chunk ) return;
		if ( index == 0 ) _parts = count;
		if ( count != _parts ) return;
		_next++;
		_text.Append( text );
		if ( _next == count ) Finish( _text.ToString() );
	}

	public void Cancel()
	{
		_registryRetry = 0;
		Steam.Reset();
		if ( _callback is not null ) Finish( SBHub.Failure( "Module service disconnected." ) );
	}

	public void Tick()
	{
		if ( _callback is not null && RealTime.NowDouble > _deadline )
		{
			if ( _personal ) Steam.CancelRequest();
			Finish( SBHub.Failure( "The module service timed out." ) );
			return;
		}
		Steam.Tick( _personal );
	}

	void Finish( string text )
	{
		var done = _callback;
		if ( _personal && Steam.PublicHost ) Steam.Refresh();
		_personal = false;
		_callback = null;
		_text = null;
		done.Invoke( text );
	}
}
