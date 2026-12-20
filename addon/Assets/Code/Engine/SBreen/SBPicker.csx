/// <summary>Selection is per connection. The client only sends place/undo/cancel, never coordinates.</summary>
public sealed class SBPicker
{
	SBInstance _instance;
	Connection _caller;
	string _permission;
	Guid _key;
	int _count;
	float _height;
	string _points = "";
	int _placed;
	float _until;
	float _last;

	public static SBValue Begin( SBInstance instance, string permission, List<SBValue> args )
	{
		var player = instance.Caller;
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( !instance.IsCommand || player is null || !instance.ListensAfterRun( "space.picked" ) || !SuperuserHost.IsHostMachine()
			|| host is null || host.State != instance.State || host.Adapter is null || host.Adapter.Body( player ) is null ) return SBDataValue.Bool( false );
		var count = SuperuserArgumentParser.ReadInteger( args[0].Text );
		var height = args.Count == 1 ? 128.0 : SuperuserArgumentParser.ReadNumber( args[1].Text );
		if ( count < 1 || count > SBGeometry.MaxPoints || height < 0 || height > 65536 || !double.IsFinite( height ) ) return SBDataValue.Bool( false );
		var hub = SBHub.Ensure( host );
		if ( hub.Picks.ContainsKey( player.Id ) || hub.Picks.Count >= 32 ) return SBDataValue.Bool( false );
		var pick = new SBPicker();
		pick._instance = instance;
		pick._caller = player;
		pick._permission = permission;
		pick._key = Guid.NewGuid();
		pick._count = (int)count;
		pick._height = (float)height;
		pick._until = RealTime.Now + 120f;
		hub.Picks[player.Id] = pick;
		pick.Send( hub, false );
		return SBDataValue.Bool( true );
	}

	void Send( SBHub hub, bool close )
	{
		var count = close ? 0 : _count;
		if ( Connection.Local is not null && Connection.Local.Id == _caller.Id ) hub.SetPicker( _key, count, _height, _points );
		else
		{
			using ( Rpc.FilterInclude( _caller ) ) hub.PreviewPick( _key, count, _height, _points );
		}
	}

	bool Allowed()
	{
		var actor = SuperuserHostState.PlayerId( _caller );
		var state = _instance.State;
		return actor is not null && !_instance.Failed && RealTime.Now < _until && state.IsReady && state.FindPlayer( actor ) == _caller
			&& state.Has( actor, _permission ) && state.Modules.Scripts.Active.Contains( _instance );
	}

	void End( SBHub hub )
	{
		hub.Picks.Remove( _caller.Id );
		Send( hub, true );
	}

	public static void Expire( SBHub hub, string id )
	{
		if ( hub.Picks.Count == 0 ) return;
		List<SBPicker> expired = null;
		foreach ( var session in hub.Picks.Values )
		{
			if ( id == "" ? session.Allowed() : session._instance.Program.Id != id ) continue;
			expired ??= new List<SBPicker>();
			expired.Add( session );
		}
		if ( expired is not null ) foreach ( var pick in expired ) pick.End( hub );
	}

	public static void Stop( string id )
	{
		var hub = SBHub.Find();
		if ( hub is not null ) Expire( hub, id );
	}

	public void Click( SBHub hub, Guid key, int action )
	{
		if ( _key != key ) return;
		if ( action == 0 || !Allowed() ) { End( hub ); return; }
		if ( RealTime.Now < _last + 0.08f ) return;
		_last = RealTime.Now;
		if ( action == -1 && _placed > 0 ) _points = SBGeometry.Remove( _points, --_placed );
		else if ( action == 1 )
		{
			var actor = _caller.SteamId.ToString();
			var args = new List<SBValue> { new SBValue( "player", actor ) };
			var hit = SBSpace.Call( _instance, "space.aim", args, null ).Text;
			if ( hit == "" || SBGeometry.Single( hit ) is null ) return;
			_points = SBGeometry.Append( _points, hit );
			_placed++;
			if ( _placed == _count )
			{
				End( hub );
				args.Add( SBDataValue.Text( _points ) );
				_instance.Event( "space.picked", args );
				return;
			}
		}
		else return;
		Send( hub, false );
	}
}
