/// <summary>One public Workshop lookup per host, shared only by callers who asked for it.</summary>
public sealed class SuperuserVersionCheck
{
	const string Installed = "Superuser " + SuperuserMenuParts.SuperuserVersion;
	SuperuserRemoteLink _link;
	List<Connection> _waiting = new List<Connection>();
	string _reply;
	float _until;

	public SuperuserCommandResult Request( Connection caller )
	{
		if ( _reply is not null && RealTime.Now < _until ) return SuperuserCommandResult.Success( _reply );
		if ( _link is null )
		{
			_link = new SuperuserRemoteLink( SBRegistryHost.DefaultUrl, null, SuperuserHostState.SharedRequests() );
			_link.Send( new SuperuserRemoteRequest { Op = "version", Query = "public=1" } );
		}
		if ( !_waiting.Contains( caller ) ) _waiting.Add( caller );
		return SuperuserCommandResult.Success( Installed + " installed. Checking Steam Workshop..." );
	}

	public void Tick( SuperuserHost host )
	{
		if ( _link is null ) return;
		_link.Tick( RealTime.Now );
		var result = _link.Next();
		if ( result is null ) return;
		_link = null;
		var latest = Release( result.Answer );
		_until = RealTime.Now + (latest == "" ? 30f : 300f);
		_reply = Describe( latest );
		foreach ( var caller in _waiting )
		{
			if ( caller is null ) Log.Info( _reply );
			else if ( caller.IsActive || caller.IsHost ) host.SendNotice( caller, _reply );
		}
		_waiting.Clear();
	}

	static string Release( string answer )
	{
		if ( string.IsNullOrEmpty( answer ) || answer.Length > 256 ) return "";
		try
		{
			var json = SuperuserJson.Parse( answer );
			if ( !json["ok"].GetValue<bool>() ) return "";
			var version = SuperuserJson.Text( json, "version", 20, "Workshop release" );
			return SBRegistryWire.Version( version ) ? version : "";
		}
		catch ( Exception ) { return ""; }
	}

	static string Describe( string latest )
	{
		if ( latest == "" ) return Installed + " installed. Latest Workshop version unavailable.";
		if ( latest == SuperuserMenuParts.SuperuserVersion ) return Installed + " is up to date on Steam Workshop.";
		var status = SBRegistryWire.Newer( latest, SuperuserMenuParts.SuperuserVersion ) ? "Update available." : "Ahead of Workshop.";
		return Installed + " installed. Latest on Steam Workshop: " + latest + ". " + status;
	}

	public void Stop()
	{
		_link?.Clear();
		_link = null;
		_waiting.Clear();
	}
}
