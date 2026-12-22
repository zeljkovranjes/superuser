/// <summary>External addons on one player's machine: the HUD panels the host lists for this player, and the requests waiting for an answer.</summary>
public sealed class SuperuserAddonClient
{
	const float WaitSeconds = 15f;
	const float CheckSeconds = 1f;
	const int MaximumWaiting = 64;

	Dictionary<string, System.Action<bool, string>> _waiting = new Dictionary<string, System.Action<bool, string>>();
	Dictionary<string, float> _askedAt = new Dictionary<string, float>();
	string _views = "";
	string _shown = "";
	SuperuserAddonHud _hud;
	System.Action _canary;
	float _checkedAt;

	public void Ask( SuperuserHost host, string route, string body, System.Action<bool, string> answered )
	{
		if ( _waiting.Count >= MaximumWaiting )
		{
			if ( answered is not null ) answered( false, SuperuserLocale.Text( "Too many requests. Wait a moment." ) );
			return;
		}
		var id = Guid.NewGuid().ToString();
		if ( answered is not null )
		{
			_waiting[id] = answered;
			_askedAt[id] = RealTime.Now;
		}
		host.AddonAsk( id, route ?? "", body ?? "" );
	}

	public void Answered( string id, bool ok, string text )
	{
		if ( id is null || !_waiting.ContainsKey( id ) ) return;
		var answered = _waiting[id];
		_waiting.Remove( id );
		_askedAt.Remove( id );
		try { answered( ok, text ?? "" ); }
		catch ( Exception e ) { Log.Warning( "Superuser: an addon failed on the server's answer: " + e.Message ); }
	}

	public void Show( string views ) => _views = views ?? "";

	public void Update( SuperuserHost host )
	{
		if ( _views != _shown ) Mount( host );
		if ( RealTime.Now - _checkedAt < CheckSeconds ) return;
		_checkedAt = RealTime.Now;
		if ( _canary is null || !SuperuserUiSystem.CurrentCallback( _canary ) )
		{
			// After a script reload the old callbacks and panels can't be called: the HUD is made again
			var stale = _canary is not null;
			_canary = () => { };
			if ( stale )
			{
				_waiting.Clear();
				_askedAt.Clear();
				Mount( host );
			}
		}
		if ( _askedAt.Count == 0 ) return;
		foreach ( var id in _askedAt.Keys.ToList() )
			if ( RealTime.Now - _askedAt[id] > WaitSeconds ) Answered( id, false, SuperuserLocale.Text( "The server didn't answer." ) );
	}

	void Mount( SuperuserHost host )
	{
		_shown = _views;
		Remove();
		if ( _shown != "" && SuperuserHost.HasLocalPlayer() ) _hud = SuperuserAddonHud.Create( host.Scene, _shown );
	}

	void Remove()
	{
		if ( _hud is not null && _hud.IsValid() ) _hud.GameObject.Destroy();
		_hud = null;
	}

	public void Clear()
	{
		_views = "";
		_shown = "";
		Remove();
		// Every question gets an answer
		foreach ( var id in _waiting.Keys.ToList() ) Answered( id, false, SuperuserLocale.Text( "The server didn't answer." ) );
	}
}
