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

	readonly Guid _version;
	SBPublicCache _public;
	Dictionary<string, Connection> _connections;
	Dictionary<string, string> _tickets;
	Dictionary<string, string> _names;
	HashSet<string> _hidden;
	string _vanished, _ranks;
	readonly HashSet<string> _withdrawn = new HashSet<string>();
	readonly Dictionary<string, SBPublicCell> _anonymous = new Dictionary<string, SBPublicCell>();
	readonly Dictionary<string, SBPublicCell> _escaped = new Dictionary<string, SBPublicCell>();
	readonly Dictionary<string, Connection> _unnamed = new Dictionary<string, Connection>();
	readonly List<string> _gone = new List<string>();
	double _request;
	int _localWithdrawal;
	public Dictionary<string, string> Choices;
	int _membership = -1;
	int _rosterSize = -1;

	public SBGuiLocal( SBHub hub, SBProgram program, Guid version )
	{
		_hub = hub;
		_program = program;
		_version = version;
	}

	public bool Receive( Guid version, string packet )
	{
		_public ??= new SBPublicCache( _version );
		if ( version != _version || packet is null ) return false;
		if ( packet.StartsWith( "?" ) ) { Choices = SBPublicCatalog.Read( packet ); return true; }
		return _public.Receive( version, packet );
	}

	public override int Withdrawal => _localWithdrawal + (_public is null ? 0 : _public.Withdrawal);
	public int FullWithdrawal => _public is null ? 0 : _public.FullWithdrawal;
	// An empty subject is the viewer: a HUD that binds their own values.
	public bool Withdrawn( string subject ) => _withdrawn.Count > 0 && _withdrawn.Contains( subject == "" ? SuperuserHostState.PlayerId( Connection.Local ) ?? "" : subject );
	public SBGuiLocal Authority() => _hub.Gui.Find( _program.Id )?.Reader;

	SuperuserMenuRoot _menu;
	Dictionary<string, string> _offline;

	public void Remember( SuperuserMenuRoot menu, string id, string name )
	{
		if ( menu is null || !menu.IsOpen || !menu.Allowed( "players" ) || !SuperuserSteamId.IsValid( id ) ) return;
		_menu = menu;
		_offline ??= new Dictionary<string, string>();
		if ( _offline.Count >= 64 && !_offline.ContainsKey( id ) ) _offline.Clear();
		_offline[id] = SBChatText.Clean( name, 64 );
	}

	public override string Title( string kind, string key )
	{
		if ( kind == "stat" )
		{
			if ( key == "distance" ) return "Distance";
			if ( key == "aimed" ) return "Looking at player";
			if ( key == "clear" ) return "In clear view";
			var stats = Authority()?.Choices;
			return stats is not null && stats.ContainsKey( key ) ? stats[key] : "";
		}
		if ( kind != "player" || !SuperuserSteamId.IsValid( key ) ) return "";
		if ( !_host.IsValid() ) _host = SuperuserHost.Find( _hub.Scene );
		if ( !_host.IsValid() || _host.Vanish.IsVanished( key ) ) return "";
		foreach ( var player in Connection.All )
		{
			if ( SuperuserHostState.PlayerId( player ) != key ) continue;
			return _host.Vanish.IsOnlineVanished( player ) ? "" : SBChatText.Clean( player.DisplayName, 64 );
		}
		if ( _offline is null || !_offline.ContainsKey( key ) || !_menu.IsValid() || !_menu.IsOpen || !_menu.Allowed( "players" ) ) return "";
		return _offline[key];
	}

	public void Withdraw()
	{
		_offline?.Clear();
		_menu = null;
		_public?.Clear();
		foreach ( var cell in _anonymous.Values ) cell.Clear();
		_anonymous.Clear();
		foreach ( var cell in _escaped.Values ) cell.Clear();
		_escaped.Clear();
		_unnamed.Clear();
		_connections?.Clear();
		_tickets?.Clear();
		_names?.Clear();
	}

	// Refresh only the connection-bound inputs. No roster walks, parsing or permissions in template reads.
	public bool Update()
	{
		_withdrawn.Clear();
		if ( _public is null && _anonymous.Count == 0 ) return false;
		if ( !_host.IsValid() ) _host = SuperuserHost.Find( _hub.Scene );
		if ( !_host.IsValid() ) { Withdraw(); return true; }
		if ( _hidden is null || _host.Vanished != _vanished )
		{
			_vanished = _host.Vanished;
			_hidden = SuperuserVanishList.Read( _vanished );
		}
		foreach ( var key in _unnamed.Keys )
		{
			var player = _unnamed[key];
			if ( (!player.IsActive && !player.IsHost) || Connection.Find( player.Id ) != player || _host.Vanish.IsOnlineVanished( player ) || SuperuserHostState.PlayerId( player ) is not null )
			{
				_anonymous[key].Clear();
				_escaped[key].Clear();
				_gone.Add( key );
				_withdrawn.Add( key );
				_localWithdrawal++;
			}
		}
		foreach ( var key in _gone ) { _unnamed.Remove( key ); _anonymous.Remove( key ); _escaped.Remove( key ); }
		_gone.Clear();
		if ( _public is null ) return _withdrawn.Count > 0;
		if ( _public.Missing && RealTime.NowDouble >= _request )
		{
			_request = RealTime.NowDouble + 2;
			_hub.PublicBaseline( _program.Id, _version );
		}
		if ( _tickets is not null && _public.Pending.Count > 0 )
			foreach ( var id in _tickets.Keys ) if ( _public.Pending.Contains( _tickets[id] ) ) _withdrawn.Add( id );
		var changed = _membership != _public.Membership || _rosterSize != Connection.All.Count;
		var labels = _ranks != _host.Ranks || changed;
		if ( changed )
		{
			// A disconnect can reach Connection.All before its reliable host tombstone.
			if ( _connections is not null )
				foreach ( var id in _connections.Keys )
				{
					var prior = _connections[id];
					if ( !prior.IsActive && !prior.IsHost || Connection.Find( prior.Id ) != prior ) _public.Drop( _tickets[id] );
				}
			_membership = _public.Membership;
			_rosterSize = Connection.All.Count;
			_connections ??= new Dictionary<string, Connection>();
			_tickets ??= new Dictionary<string, string>();
			_names ??= new Dictionary<string, string>();
			_connections.Clear();
			_tickets.Clear();
			_names.Clear();
			foreach ( var player in Connection.All )
			{
				if ( _connections.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) break;
				if ( !player.IsActive && !player.IsHost ) continue;
				var ticket = player.Id.ToString();
				if ( !_public.Contains( ticket ) ) continue;
				var id = SuperuserHostState.PlayerId( player );
				if ( id is null ) continue;
				_connections[id] = player;
				_tickets[id] = ticket;
			}
		}
		var tags = _host.PlayerTags;
		if ( labels ) { _ranks = _host.Ranks; tags.Read( _ranks ); }
		foreach ( var id in _connections.Keys )
		{
			var player = _connections[id];
			var ticket = _tickets[id];
			if ( !player.IsActive && !player.IsHost || Connection.Find( player.Id ) != player )
			{
				_public.Drop( ticket );
				changed = true;
				continue;
			}
			var hidden = _hidden.Contains( id ) || _host.Vanish.IsOnlineVanished( player ) || _host.Vanish.IsVanished( id );
			var transition = _public.Hide( ticket, hidden );
			if ( transition ) changed = true;
			if ( hidden ) continue;
			var name = player.DisplayName;
			if ( !_names.ContainsKey( id ) || _names[id] != name )
			{
				_names[id] = name;
				_public.Local( ticket, "id", id );
				_public.Local( ticket, "name", SBChatText.Clean( name, 64 ) );
				changed = true;
			}
			if ( !labels && !transition ) continue;
			var ink = tags.Ink( id );
			var source = tags.Source( id, false );
			_public.Local( ticket, "ink", SBChatText.Clean( ink, 256 ) );
			_public.Local( ticket, "prefix", SBChatText.Clean( source, 256 ) );
			var title = "";
			if ( source != "" )
			{
				var line = new SBTextLine( source, ink );
				var text = new StringBuilder();
				foreach ( var glyph in line.Glyphs ) text.Append( glyph.Text );
				title = SBChatText.Clean( text.ToString(), 256 );
			}
			_public.Local( ticket, "prefixTitle", title );
		}
		if ( _public.Pending.Count > 0 )
		{
			foreach ( var id in _tickets.Keys ) if ( _public.Pending.Contains( _tickets[id] ) ) _withdrawn.Add( id );
			_public.Pending.Clear();
		}
		return changed || labels || _withdrawn.Count > 0;
	}

	// A workbench shares the live app's grant, not a copy of the last authorized values.
	public override SBPublicCell Cell( string steamId, string key ) => Lookup( steamId, key, true );
	public override string Value( string steamId, string key ) => Lookup( steamId, key, false )?.Text ?? "";

	SBPublicCell Lookup( string steamId, string key, bool bind )
	{
		if ( steamId == "" ) steamId = SuperuserHostState.PlayerId( Connection.Local );
		if ( string.IsNullOrEmpty( key ) || key.Length > 129 || string.IsNullOrEmpty( steamId ) || _hub.Gui.Hidden ) return null;
		var app = _hub.Gui.Find( _program.Id );
		if ( app is null || app.Failed || app.Version != _version ) return null;
		if ( !SuperuserSteamId.IsValid( steamId ) )
		{
			if ( key != "name" && key != "styledName" && key != "styledLabel" || steamId.Length != 47 || !steamId.StartsWith( "connection:" ) ) return null;
			if ( !_host.IsValid() ) _host = SuperuserHost.Find( _hub.Scene );
			if ( !_host.IsValid() ) return null;
			foreach ( var player in Connection.All )
			{
				if ( player.IsDedicatedServer || !player.IsActive && !player.IsHost || SuperuserHostState.PlayerId( player ) is not null
					|| _host.Vanish.IsOnlineVanished( player ) || "connection:" + player.Id.ToString() != steamId ) continue;
				if ( !_anonymous.ContainsKey( steamId ) )
				{
					_anonymous[steamId] = new SBPublicCell();
					_escaped[steamId] = new SBPublicCell();
				}
				_unnamed[steamId] = player;
				var literal = SBChatText.Clean( player.DisplayName, 64 );
				_anonymous[steamId].Set( literal );
				_escaped[steamId].Set( SBPublicLabel.Escape( literal ) );
				return key == "name" ? _anonymous[steamId] : _escaped[steamId];
			}
			return null;
		}
		if ( app.Reader._public is null ) return null;
		var cache = app.Reader._public;
		var reader = app.Reader;
		if ( reader._membership != cache.Membership ) reader.Update();
		if ( reader._connections is null || !reader._connections.ContainsKey( steamId ) || !reader._host.IsValid() ) return null;
		var connection = reader._connections[steamId];
		if ( reader._host.Vanish.IsVanished( steamId ) || reader._host.Vanish.IsOnlineVanished( connection )
			|| !connection.IsActive && !connection.IsHost || Connection.Find( connection.Id ) != connection ) return null;
		var ticket = reader._tickets[steamId];
		return bind ? cache.Bind( ticket, key ) : cache.Cell( ticket, key );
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
		if ( name == "local.value" ) return SBDataValue.Text( Value( SBDataValue.Handle( args[0] ), args[1].Text ) );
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
