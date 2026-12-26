/// <summary>
/// Client side of <see cref="SuperuserPropProtectionLoans"/>: the objects Sandbox just asked the prop hook about, for a tool,
/// the C menu or a pip. A click asks the host for access to the ones that belong to someone else, or that are lent out.
/// The request goes out before Sandbox's own, and the host decides again.
/// Sandbox also asks its ownership on this machine before it lets a player edit what sits on a wire. While the pips of a
/// wired object show, one it may change gets a claim without an owner in front, for this machine alone.
/// </summary>
public sealed class SuperuserPropProtectionReach
{
	// Sandbox refreshes the pips five times a second
	const float RecentSeconds = 0.5f;
	// A weld or a wire names an object picked some clicks ago
	const float PickedSeconds = 60f;
	const float RepeatSeconds = 1f;
	const int Maximum = 64;

	List<GameObject> _roots = new List<GameObject>();
	List<float> _asked = new List<float>();
	List<float> _picked = new List<float>();
	List<float> _sent = new List<float>();
	List<Ownable> _fronts = new List<Ownable>();
	bool _down;

	/// <summary>Sandbox may let this player change the object, as far as this machine knows.</summary>
	public void Asked( SuperuserPropProtectionNet net, GameObject root )
	{
		var now = RealTime.Now;
		var index = _roots.IndexOf( root );
		if ( index < 0 )
		{
			if ( Mine( root ) ) return;
			if ( _roots.Count >= Maximum ) Forget( now );
			if ( _roots.Count >= Maximum ) return;
			index = _roots.Count;
			_roots.Add( root );
			_asked.Add( now );
			_picked.Add( -1000f );
			_sent.Add( -1000f );
			_fronts.Add( null );
		}
		_asked[index] = now;
		if ( _fronts[index] is null && Allowed( net, root ) && root.Components.Get<ManualLink>( FindMode.EverythingInSelfAndDescendants ) is not null )
			_fronts[index] = SuperuserPropProtectionLoans.InFront( root );
		// A tool acts right after this answer, so its click can't wait for the next frame
		if ( !ToolPressed() ) return;
		_picked[index] = now;
		Request( net, index, now );
	}

	public void Step( SuperuserPropProtectionNet net )
	{
		if ( _roots.Count == 0 ) return;
		for ( var i = 0; i < _roots.Count; i++ )
			if ( _fronts[i] is not null && (RealTime.Now - _asked[i] > RecentSeconds || !Allowed( net, _roots[i] )) ) Close( i );
		var menu = SpawnMenuHost.IsOpen ? SpawnMenuHost.GetActiveMode() as ContextMenuHost : null;
		var down = ToolPressed() || (menu is not null && menu.FindRootPanel().HasActive);
		var pressed = down && !_down;
		_down = down;
		if ( !down ) return;
		var now = RealTime.Now;
		if ( pressed ) Forget( now );
		if ( menu is not null && menu.Inspector is not null )
			foreach ( var target in menu.Inspector.Selected )
			{
				var index = target.IsValid() ? _roots.IndexOf( target.Root ) : -1;
				if ( index >= 0 ) _asked[index] = now;
			}
		for ( var i = 0; i < _roots.Count; i++ )
			if ( now - _asked[i] < RecentSeconds || now - _picked[i] < PickedSeconds ) Request( net, i, now );
	}

	void Request( SuperuserPropProtectionNet net, int index, float now )
	{
		var root = _roots[index];
		if ( now - _sent[index] < RepeatSeconds || !root.IsValid() || Mine( root ) ) return;
		_sent[index] = now;
		net.RequestLoan( root );
	}

	void Forget( float now )
	{
		for ( var i = _roots.Count - 1; i >= 0; i-- )
		{
			if ( _roots[i].IsValid() && (now - _asked[i] < RecentSeconds || now - _picked[i] < PickedSeconds) ) continue;
			Close( i );
			_fronts.RemoveAt( i );
			_roots.RemoveAt( i );
			_asked.RemoveAt( i );
			_picked.RemoveAt( i );
			_sent.RemoveAt( i );
		}
	}

	/// <summary>Protection went off: this machine's own claims go with it.</summary>
	public void Clear()
	{
		for ( var i = 0; i < _roots.Count; i++ ) Close( i );
		_fronts.Clear();
		_roots.Clear();
		_asked.Clear();
		_picked.Clear();
		_sent.Clear();
	}

	void Close( int index )
	{
		var front = _fronts[index];
		_fronts[index] = null;
		if ( front is not null && front.IsValid() ) front.Destroy();
	}

	// By the owner the hook names: Sandbox's own answer comes from our claim now
	static bool Allowed( SuperuserPropProtectionNet net, GameObject root )
	{
		var hook = root.IsValid() ? SuperuserPropProtectionHook.Networked( root ) : null;
		return hook is not null && !Mine( root ) && net.MayTouch( Connection.Local, root, SuperuserPropProtectionNet.GuardToolgun, hook.Owner );
	}

	// While Snap is held Sandbox asks once, when it goes down, and then acts on that object without asking again
	static bool ToolPressed() => Input.Down( "attack1" ) || Input.Down( "attack2" ) || Input.Down( "reload" ) || Input.Down( "snap" )
		|| Input.Released( "attack1" ) || Input.Released( "attack2" );

	// Nobody's object needs no loan either: Sandbox lets anyone change it
	static bool Mine( GameObject root )
	{
		var hook = SuperuserPropProtectionHook.Networked( root );
		return hook is null || hook.Owner == "" || (!hook.Lent && hook.Owner == Connection.Local.SteamId.ToString());
	}
}
