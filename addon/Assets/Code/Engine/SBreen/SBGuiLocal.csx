/// <summary>Sample only on a read. Roster and game samples are shared across surfaces in one frame.</summary>
public sealed class SBGuiLocal : SBHost
{
	SBHub _hub;
	SuperuserHost _host;
	SBProgram _program;
	SBHudReadout _hud;
	SBRosterGame _roster;
	SBGuiReadout _data = new SBGuiReadout();
	double _sample = -1, _people = -1;
	bool _live;

	public SBGuiLocal( SBHub hub, SBProgram program )
	{
		_hub = hub;
		_program = program;
	}

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		if ( name.StartsWith( "sync." ) ) return _hub.Sync.Call( _program, name, args, SuperuserHostState.PlayerId( Connection.Local ) ?? "" );
		var now = _hub.Gui.FrameStart;
		if ( name == "local.time" ) return SBDataValue.Number( now );
		if ( name == "local.fps" ) return SBDataValue.Number( RealTime.Delta > 0f ? 1.0 / RealTime.Delta : 0 );
		if ( name == "local.screenWidth" ) return SBDataValue.Int( (int)Screen.Width );
		if ( name == "local.screenHeight" ) return SBDataValue.Int( (int)Screen.Height );
		if ( name == "local.ping" && args.Count == 0 ) return SBDataValue.Int( Connection.Local is null ? 0 : (int)MathF.Ceiling( Connection.Local.Ping ) );
		if ( name == "local.id" ) return _data.Call( name, args, named );
		if ( _host is null || !_host.IsValid() ) _host = SuperuserHost.Find( _hub.Scene );
		if ( name == "local.players" || name == "local.at" || args.Count > 0 )
		{
			if ( now != _people ) { _people = now; Roster(); }
		}
		else
		{
			if ( now != _sample ) { _sample = now; Sample(); }
			if ( _live && !_hud.Available( name ) ) throw new Exception( name + " is not available in this game." );
		}
		return _data.Call( name, args, named );
	}

	void Sample()
	{
		_hud ??= _host?.Adapter?.ScriptHud() ?? new SBHudGeneric();
		_live = _hud.Local( _hub.Scene );
		var live = _live;
		_data.Health = live ? _hud.Health : 0;
		_data.Armor = live ? _hud.Armor : 0;
		_data.Ammo = live ? _hud.Ammo : 0;
		_data.Clip = live ? _hud.Clip : 0;
		_data.Reserve = live ? _hud.Reserve : 0;
		_data.Weapon = live ? SBChatText.Clean( _hud.Weapon ?? "", 96 ) : "";
		_data.Speed = live && float.IsFinite( _hud.Speed ) ? _hud.Speed : 0;
		_data.Position = live ? SBMotion.Encode( _hud.Position ) : "";
		_data.LookingAt = "";
		if ( !live || _host is null || string.IsNullOrEmpty( _hud.LookingAt ) ) return;
		foreach ( var player in Connection.All )
			if ( SuperuserHostState.PlayerId( player ) == _hud.LookingAt && !_host.Vanish.IsOnlineVanished( player ) ) _data.LookingAt = _hud.LookingAt;
	}

	void Roster()
	{
		_data.Count = 0;
		if ( _host is null ) return;
		_roster ??= _host.Adapter?.ScriptRoster() ?? new SBRosterGame();
		_roster.Collect( _host.Scene );
		var tags = _host.PlayerTags;
		tags.Read( _host.Ranks );
		foreach ( var player in Connection.All )
		{
			if ( _data.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			var id = SuperuserHostState.PlayerId( player );
			if ( id is null || _host.Vanish.IsOnlineVanished( player ) ) continue;
			if ( _data.Count == _data.Players.Count ) _data.Players.Add( new SBGuiPlayer() );
			var row = _data.Players[_data.Count++];
			_roster.Read( _host, player );
			row.Id = id;
			row.Name = SBChatText.Clean( player.DisplayName, 64 );
			row.Rank = tags.Title( id );
			row.Team = _roster.Team;
			row.Ping = (int)MathF.Ceiling( player.Ping );
			row.Kills = _roster.Kills;
			row.Deaths = _roster.Deaths;
		}
	}
}
