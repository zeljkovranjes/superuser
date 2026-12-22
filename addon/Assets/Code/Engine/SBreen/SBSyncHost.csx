/// <summary>Snapshot on join or GUI mount. Use connection IDs for cursors, not just a reconnecting Steam ID.
/// Sample the actual rank, grants and visibility again for each recipient before building a packet.</summary>
public sealed class SBSyncHost
{
	SBInstance _script;
	public SBSyncFeed Feed;
	double _next;
	int _first;
	List<string> _online = new List<string>();
	List<string> _visible = new List<string>();
	HashSet<string> _seen = new HashSet<string>();
	List<string> _stale = new List<string>();
	string _allStamp;
	string _visibleStamp;

	public SBSyncHost( SBInstance script )
	{
		_script = script;
		Feed = new SBSyncFeed( script.Program.Data );
	}

	public void Mounted( Connection player )
	{
		var id = SuperuserHostState.PlayerId( player );
		if ( id is not null && _script.State.FindPlayer( id ) == player ) Feed.Views.Remove( id );
	}

	void Roster()
	{
		var state = _script.State;
		_online.Clear();
		_visible.Clear();
		_seen.Clear();
		foreach ( var player in state.Players() )
		{
			var id = SuperuserHostState.PlayerId( player );
			if ( id is null || state.FindPlayer( id ) != player || !_seen.Add( id ) ) continue;
			_online.Add( id );
			if ( !state.Vanish.IsVanished( id ) ) _visible.Add( id );
			if ( _online.Count >= SBSyncView.MaximumPlayers ) break;
		}
		_allStamp = string.Join( ",", _online );
		_visibleStamp = _online.Count == _visible.Count ? _allStamp : string.Join( ",", _visible );
		_stale.Clear();
		foreach ( var id in Feed.Tickets.Keys ) if ( !_seen.Contains( id ) ) _stale.Add( id );
		foreach ( var id in _stale ) Feed.Disconnect( id );
	}

	void Audience( SBSyncView view )
	{
		var state = _script.State;
		var id = view.Viewer;
		var staff = state.IsStaff( id );
		var owner = state.Resolver.RankGroup( id ) == SuperuserGroup.OwnerId;
		var all = state.Vanish.MayFind( state, id );
		var stamp = all ? _allStamp : _visibleStamp;
		var changed = view.Staff != staff || view.Owner != owner || view.Stamp != stamp;
		foreach ( var key in Feed.Permissions )
		{
			var granted = SBDataValue.LocalPermission( _script.Program, key ) && state.Has( id, key );
			if ( granted ? view.Permissions.Add( key ) : view.Permissions.Remove( key ) ) changed = true;
		}
		if ( !changed ) return;
		view.Stamp = stamp;
		view.Staff = staff;
		view.Owner = owner;
		view.Subjects.Clear();
		foreach ( var subject in all ? _online : _visible ) view.Subjects.Add( subject );
		view.Subjects.Add( id );
		view.Refresh( Feed );
	}

	public void Tick( double now )
	{
		if ( now < _next || !_script.State.IsReady || !SuperuserHost.IsHostMachine() ) return;
		_next = now + 0.1;
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || host.State != _script.State || !_script.State.Modules.Scripts.Active.Contains( _script ) ) return;
		var hub = SBHub.Ensure( host );
		if ( hub is null ) return;
		Roster();
		for ( var n = 0; n < Math.Min( 16, _online.Count ); n++ )
		{
			if ( _first >= _online.Count ) _first = 0;
			var id = _online[_first++];
			var player = _script.State.FindPlayer( id );
			if ( player is null || SuperuserHostState.PlayerId( player ) != id ) continue;
			Feed.Connect( id, player.Id );
			if ( !Feed.Views.ContainsKey( id ) )
			{
				Feed.Views[id] = new SBSyncView { Viewer = id, Ticket = player.Id };
				Send( hub, player, "" );
			}
			var view = Feed.Views[id];
			Audience( view );
			var packet = view.Packet( Feed );
			if ( packet is not null ) Send( hub, player, packet );
		}
	}

	void Send( SBHub hub, Connection player, string packet )
	{
		var module = _script.Program.Id;
		if ( player == Connection.Local ) hub.Sync.Receive( module, packet );
		else using ( Rpc.FilterInclude( player ) ) hub.ReceiveSync( module, packet );
	}

	public void Stop()
	{
		var hub = SBHub.Find();
		if ( hub is null || !SuperuserHost.IsHostMachine() ) return;
		foreach ( var id in Feed.Views.Keys )
		{
			var player = _script.State.FindPlayer( id );
			if ( player is not null && Feed.Views[id].Ticket == player.Id ) Send( hub, player, "" );
		}
		Feed.Views.Clear();
		Feed.Tickets.Clear();
		Feed.Personal.Clear();
		Feed.Shared.Clear();
	}
}
