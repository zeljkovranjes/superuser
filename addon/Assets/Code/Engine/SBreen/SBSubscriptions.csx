/// <summary>Only this server's original owner can opt in. An account following a project elsewhere is not consent.</summary>
public sealed class SBSubscriptions
{
	float _next;
	int _index;
	bool _waiting;

	public void Tick( SuperuserHost host )
	{
		if ( _waiting || RealTime.Now < _next || SBRegistryHost.Busy() || SBRegistryHost.Paused() || !host.State.IsReady ) return;
		_next = RealTime.Now + 12f;
		var pos = 0;
		foreach ( var entry in host.State.Modules.Scripts.Projects.Values )
		{
			if ( !entry.Follow || entry.Program is null || !entry.Registry || pos++ < _index ) continue;
			_index++;
			Start( host, entry.Id, "", entry.Hash, true, null );
			return;
		}
		_index = 0;
		_next = RealTime.Now + 900f;
	}

	public void Change( SuperuserHost host, string actor, string json, System.Action<string> callback )
	{
		if ( _waiting ) throw new Exception( "A subscription update is in progress. Try again shortly." );
		var input = SuperuserJson.Parse( json );
		var id = SuperuserJson.Text( input, "id", 48, "registry" );
		if ( !SBProject.LegalId( id ) ) throw new Exception( "Invalid registry module ID." );
		var enable = input["enabled"].GetValue<bool>();
		var hash = input.ContainsKey( "hash" ) ? SuperuserJson.Text( input, "hash", 64, "registry" ) : "";
		Start( host, id, actor, hash, enable, callback );
	}

	void Start( SuperuserHost host, string id, string actor, string hash, bool enable, System.Action<string> callback )
	{
		var projects = host.State.Modules.Scripts.Projects;
		var current = projects.ContainsKey( id ) ? projects[id] : null;
		var request = new SBSubscription();
		System.Action<string> done = answer =>
		{
			_waiting = false;
			if ( callback is not null ) callback( answer );
		};
		_waiting = true;
		request.Start( host, current, id, actor, hash, enable, done );
	}
}
