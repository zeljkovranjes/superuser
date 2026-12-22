/// <summary>One asynchronous catalog review per server. A local subscription is explicit consent,
/// never inferred from an account's settings on another server.</summary>
public sealed class SBSubscriptions
{
	float _next;
	int _index;
	SBSubscription _active;
	bool Waiting => _active is not null && !_active.Expired;
	public bool Separate;
	public HashSet<string> Checked = new HashSet<string>();

	public void Tick( SuperuserHost host )
	{
		if ( Waiting || RealTime.Now < _next || SBRegistryHost.Busy() || SBRegistryHost.Paused() || !host.State.IsReady || host.State.IsMigrated ) return;
		_next = RealTime.Now + 12f;
		var ids = new List<string>();
		string probe = null;
		foreach ( var entry in host.State.Modules.Scripts.Projects.Values )
		{
			if ( !entry.Registry ) continue;
			if ( !Checked.Contains( entry.Id ) && (probe is null || string.CompareOrdinal( entry.Id, probe ) < 0) ) probe = entry.Id;
			if ( entry.Follow && entry.Program is not null ) ids.Add( entry.Id );
		}
		ids.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		if ( _index < ids.Count || probe is not null )
		{
			var input = new JsonObject();
			var id = _index < ids.Count ? ids[_index++] : probe;
			Checked.Add( id );
			input["id"] = JsonValue.Create( id );
			Start( host, "", "update", input, null );
			return;
		}
		_index = 0;
		Separate = false;
		Checked.Clear();
		_next = RealTime.Now + 900f;
	}

	public void Change( SuperuserHost host, string actor, string op, string json, System.Action<string> callback )
	{
		if ( Waiting ) throw new Exception( "A module update is in progress. Try again shortly." );
		if ( actor == "" ) throw new Exception( "Owner access required." );
		Start( host, actor, op, SuperuserJson.Parse( json ), callback );
	}

	void Start( SuperuserHost host, string actor, string op, JsonObject input, System.Action<string> callback )
	{
		var request = new SBSubscription();
		System.Action<string> done = answer =>
		{
			if ( _active != request ) return;
			_active = null;
			if ( callback is not null ) callback( answer );
		};
		_active = request;
		request.Start( host, actor, op, input, done );
	}
}
