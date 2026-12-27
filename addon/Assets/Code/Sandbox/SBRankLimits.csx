/// <summary>
/// Spawn limits per rank. Sandbox has one number for everyone and checks it itself, on the player's machine too. So a
/// rank gets more than the server's number only while Sandbox's own is raised to the highest any rank has, and from then
/// on everybody else is held to theirs here, like the ranks with less. A spawn over the limit is refused before it
/// happens where what it makes is known, else what it made is removed right after. Sandbox keeps the counts.
/// </summary>
public sealed class SBRankLimits
{
	// Sandbox's names: "sandbox.limit.props" is the setting, "#limit.props" its count and what the notice calls it
	const string Known = "props,explosives,ragdolls,constraints,balloons,thrusters,emitters,hoverballs,wheels,cameras,dynamite,lights,npcs,vehicles,builder,entities";
	const int Props = 0, Explosives = 1, Ragdolls = 2, Constraints = 3, Balloons = 4, Thrusters = 5, Emitters = 6, Hoverballs = 7;
	const int Wheels = 8, Cameras = 9, Dynamite = 10, Lights = 11, Npcs = 12, Vehicles = 13, Builder = 14, Entities = 15;
	const int Unlimited = -1;

	readonly string[] _names = Known.Split( ',' );
	readonly SuperuserSettingDefinition[] _rules = new SuperuserSettingDefinition[16];
	readonly int[] _server = new int[16];
	readonly bool[] _raised = new bool[16];
	readonly int[] _adding = new int[16];
	readonly Dictionary<Guid, int[]> _players = new Dictionary<Guid, int[]>();
	readonly List<Connection> _owners = new List<Connection>();
	readonly List<List<GameObject>> _placed = new List<List<GameObject>>();
	readonly HashSet<Guid> _settled = new HashSet<Guid>();
	SuperuserRankResolver _resolver;
	int _version = -1;
	bool _any;
	bool _adopted;

	public SBRankLimits()
	{
		for ( int i = 0; i < _names.Length; i++ ) _rules[i] = SuperuserSandboxSettingTable.Find( SuperuserSettingsFiles.LimitPrefix + _names[i] ).Definition();
	}

	public void Left( Connection player )
	{
		if ( player is not null ) _players.Remove( player.Id );
	}

	/// <summary>On the host, every frame.</summary>
	public void Update( SuperuserSandboxAdapter adapter, SuperuserSandboxSettingsCache cache, SuperuserHostState state )
	{
		if ( _placed.Count > 0 ) Settle( state );
		if ( _resolver == state.Resolver && _version == state.Settings.Version ) return;
		// Limits only count in multiplayer, and a dedicated server puts its own saved numbers back first
		if ( !Networking.IsActive || Networking.IsDedicatedServer && cache.Baseline is null ) return;
		_resolver = state.Resolver;
		_version = state.Settings.Version;
		_players.Clear();
		_any = false;
		Adopt( adapter, cache );
		var files = state.Data.Settings;
		var saved = SuperuserSettings.RankLimits( state ) ? files.Find( SuperuserSettingsFiles.GameModule ) : null;
		for ( int i = 0; i < _names.Length; i++ )
		{
			var rule = _rules[i];
			_server[i] = Number( cache.Seen.ContainsKey( rule.Key ) ? cache.Seen[rule.Key] : rule.Default );
			var top = _server[i];
			if ( saved is not null && saved.HasOverrides( rule.Key ) )
				foreach ( var rank in saved.OverrideRanks( rule.Key ) )
				{
					var value = files.GameOverride( rule, rank );
					if ( value is null ) continue;
					_any = true;
					var number = Number( value );
					if ( number < 0 ) top = Unlimited;
					else if ( top >= 0 && number > top ) top = number;
				}
			_raised[i] = top != _server[i];
			Raise( cache, rule.Key, _raised[i] ? SuperuserArgumentParser.Whole( top ) : null, SuperuserArgumentParser.Whole( _server[i] ) );
		}
		Note( adapter, cache );
	}

	static int Number( string value ) => (int)SuperuserArgumentParser.ReadInteger( value );

	static void Raise( SuperuserSandboxSettingsCache cache, string key, string wanted, string server )
	{
		var held = cache.Held.ContainsKey( key ) ? cache.Held[key] : null;
		if ( held == wanted ) return;
		if ( wanted is null ) cache.Held.Remove( key );
		else
		{
			// What the settings page and Undo go on showing
			cache.Seen[key] = server;
			cache.Held[key] = wanted;
		}
		SuperuserSandboxSettings.HoldLimit( cache, key, wanted ?? server );
	}

	// The next host only has Sandbox's raised numbers: tell it the server's
	void Note( SuperuserSandboxAdapter adapter, SuperuserSandboxSettingsCache cache )
	{
		var text = "";
		for ( int i = 0; i < _names.Length; i++ )
			if ( cache.Held.ContainsKey( _rules[i].Key ) ) text += (text == "" ? "" : ",") + _names[i] + ":" + SuperuserArgumentParser.Whole( _server[i] );
		if ( adapter.RaisedLimits != text ) adapter.RaisedLimits = text;
	}

	// Another machine raised them before this one became the host. Only then: later the note can be older than what
	// this host has seen, when a saved or changed number just replaced a raised one.
	void Adopt( SuperuserSandboxAdapter adapter, SuperuserSandboxSettingsCache cache )
	{
		if ( _adopted ) return;
		_adopted = true;
		if ( string.IsNullOrEmpty( adapter.RaisedLimits ) ) return;
		foreach ( var item in adapter.RaisedLimits.Split( ',' ) )
		{
			var colon = item.IndexOf( ':' );
			if ( colon <= 0 ) continue;
			var key = SuperuserSettingsFiles.LimitPrefix + item.Substring( 0, colon );
			cache.Seen[key] = item.Substring( colon + 1 );
			cache.Held[key] = "";
		}
	}

	/// <summary>Sandbox gets the server's own numbers back.</summary>
	public void Clear( SuperuserSandboxAdapter adapter, SuperuserSandboxSettingsCache cache )
	{
		_resolver = null;
		_version = -1;
		_any = false;
		_players.Clear();
		_owners.Clear();
		_placed.Clear();
		if ( !SuperuserHost.IsHostMachine() )
		{
			cache.Held.Clear();
			_adopted = false;
			return;
		}
		Adopt( adapter, cache );
		foreach ( var key in cache.Held.Keys.ToList() ) Raise( cache, key, null, cache.Seen[key] );
		if ( adapter.RaisedLimits != "" ) adapter.RaisedLimits = "";
	}

	// What this player is held to here, by limit; Unlimited where Sandbox's own check is enough. Null: nothing at all.
	int[] For( SuperuserHostState state, Connection player )
	{
		// As in Sandbox: only in multiplayer, and never the host
		if ( !_any || player is null || player.IsHost || !Networking.IsActive || Networking.MaxPlayers <= 1 ) return null;
		if ( _players.ContainsKey( player.Id ) ) return _players[player.Id];
		var ranks = state.Settings.Ranks( state, player );
		var limits = new int[_names.Length];
		var any = false;
		for ( int i = 0; i < _names.Length; i++ )
		{
			var value = state.Data.Settings.GameFor( _rules[i], ranks );
			limits[i] = value is not null ? Number( value ) : _raised[i] ? _server[i] : Unlimited;
			if ( limits[i] >= 0 ) any = true;
		}
		_players[player.Id] = any ? limits : null;
		return _players[player.Id];
	}

	// ---- Before

	public bool Refuses( SuperuserHostState state, Connection player, ISpawner spawner )
	{
		var limits = For( state, player );
		if ( limits is null || spawner is null ) return false;
		Reset();
		if ( spawner is DuplicatorSpawner paste )
		{
			if ( paste.Dupe is not null && paste.Dupe.Objects is not null )
				foreach ( var node in paste.Dupe.Objects ) Saved( node as JsonObject );
		}
		else if ( spawner is PropSpawner prop ) Model( prop.Model );
		else if ( spawner is MountSpawner mount ) Model( mount.Model );
		else if ( spawner is BuilderSpawner ) _adding[Builder] = 1;
		else if ( spawner.Prefab is not null && spawner.Prefab.IsValid() ) Live( spawner.Prefab );
		return Over( player, limits, 0 );
	}

	public bool RefusesTool( SuperuserHostState state, IToolActionEvents.ActionData e )
	{
		if ( e.UpdatingExisting || e.Input == ToolInput.Reload ) return false;
		var limits = For( state, e.Player );
		if ( limits is null ) return false;
		Reset();
		var tool = e.Tool;
		if ( tool is BuilderTool ) _adding[Builder] = 1;
		else if ( tool is BaseConstraintToolMode ) _adding[Constraints] = 1;
		else if ( tool is BalloonTool ) _adding[Balloons] = 1;
		else if ( tool is ThrusterTool ) _adding[Thrusters] = 1;
		else if ( tool is EmitterTool ) _adding[Emitters] = 1;
		else if ( tool is HoverballTool ) _adding[Hoverballs] = 1;
		else if ( tool is WheelTool ) _adding[Wheels] = 1;
		else if ( tool is CameraTool ) _adding[Cameras] = 1;
		else if ( tool is LightTool ) _adding[Lights] = 1;
		else if ( tool is ButtonTool ) _adding[Entities] = 1;
		else return false;
		return Over( e.Player, limits, 0 );
	}

	// ---- After

	/// <summary>Sandbox may count these only after this event, so they are looked at in the next frame.</summary>
	public void Placed( SuperuserHostState state, Connection player, List<GameObject> objects )
	{
		if ( objects is null || objects.Count == 0 || For( state, player ) is null ) return;
		_owners.Add( player );
		_placed.Add( objects.ToList() );
	}

	// Newest first, and one batch a player each frame: what it frees is only off Sandbox's count once it's gone
	void Settle( SuperuserHostState state )
	{
		_settled.Clear();
		for ( int i = _placed.Count - 1; i >= 0; i-- )
		{
			var player = _owners[i];
			if ( _settled.Contains( player.Id ) ) continue;
			var objects = _placed[i];
			_owners.RemoveAt( i );
			_placed.RemoveAt( i );
			var limits = For( state, player );
			if ( limits is null ) continue;
			Reset();
			foreach ( var item in objects )
				if ( item is not null && item.IsValid() && !item.IsDestroyed ) Live( item );
			if ( !Over( player, limits, 1 ) ) continue;
			_settled.Add( player.Id );
			foreach ( var item in objects )
				if ( item is not null && item.IsValid() && !item.IsDestroyed ) item.Destroy();
		}
	}

	// ---- Counting, by the rules of Sandbox's LimitsSystem, which scripts can't ask

	void Reset()
	{
		for ( int i = 0; i < _adding.Length; i++ ) _adding[i] = 0;
	}

	bool Over( Connection player, int[] limits, int counted )
	{
		var data = PlayerData.For( player );
		if ( data is null ) return false;
		for ( int i = 0; i < limits.Length; i++ )
		{
			if ( limits[i] < 0 || _adding[i] == 0 ) continue;
			var key = "#limit." + _names[i];
			var count = data.SpawnCounts.ContainsKey( key ) ? data.SpawnCounts[key] : 0;
			if ( count + (counted > 0 ? 0 : _adding[i]) <= limits[i] ) continue;
			var words = new Dictionary<string, string>();
			words["category"] = key;
			words["limit"] = SuperuserArgumentParser.Whole( limits[i] );
			Notices.SendLocalizedNotice( player, "block", Color.Red, "#limit.reached", words, 3f );
			return true;
		}
		return false;
	}

	void Model( Model model )
	{
		_adding[Props]++;
		if ( model is null ) return;
		if ( model.Data is not null && model.Data.Explosive ) _adding[Explosives]++;
		if ( model.Physics is not null && model.Physics.Parts is not null && model.Physics.Parts.Count > 1 ) _adding[Ragdolls]++;
	}

	void Live( GameObject root )
	{
		foreach ( var item in root.GetAllObjects( false ) )
		{
			var parts = item.Components;
			var own = false;
			var prop = parts.Get<Prop>( FindMode.EverythingInSelf );
			if ( prop is not null ) { Model( prop.Model ); own = true; }
			if ( item.Tags.Has( "constraint" ) ) { _adding[Constraints]++; own = true; }
			foreach ( var part in parts.GetAll<Component>( FindMode.EverythingInSelf ) )
			{
				var kind = Kind( part );
				if ( kind < 0 ) continue;
				_adding[kind]++;
				own = true;
			}
			if ( item == root && !own ) _adding[Entities]++;
		}
	}

	static int Kind( Component part )
	{
		if ( part is BuilderProp ) return Builder;
		if ( part is BalloonEntity ) return Balloons;
		if ( part is ThrusterEntity ) return Thrusters;
		if ( part is EmitterEntity ) return Emitters;
		if ( part is HoverballEntity ) return Hoverballs;
		if ( part is WheelEntity ) return Wheels;
		if ( part is CameraEntity ) return Cameras;
		if ( part is DynamiteEntity ) return Dynamite;
		if ( part is PointLightEntity || part is SpotLightEntity ) return Lights;
		if ( part is Sandbox.Npcs.BaseNpc ) return Npcs;
		return part is FourWheelVehicle ? Vehicles : -1;
	}

	// A paste, from its saved text. Models, prefabs and what else only shows once it stands is caught afterwards.
	void Saved( JsonObject item )
	{
		if ( item is null ) return;
		if ( item["Components"] is JsonArray parts )
			foreach ( var part in parts )
			{
				var name = (part as JsonObject)?["__type"]?.ToString() ?? "";
				switch ( name.Substring( name.LastIndexOf( '.' ) + 1 ) )
				{
					case "Prop": _adding[Props]++; break;
					case "BuilderProp": _adding[Builder]++; break;
					case "BalloonEntity": _adding[Balloons]++; break;
					case "ThrusterEntity": _adding[Thrusters]++; break;
					case "EmitterEntity": _adding[Emitters]++; break;
					case "HoverballEntity": _adding[Hoverballs]++; break;
					case "WheelEntity": _adding[Wheels]++; break;
					case "CameraEntity": _adding[Cameras]++; break;
					case "DynamiteEntity": _adding[Dynamite]++; break;
					case "PointLightEntity":
					case "SpotLightEntity": _adding[Lights]++; break;
					case "FourWheelVehicle": _adding[Vehicles]++; break;
				}
			}
		if ( item["Children"] is JsonArray children )
			foreach ( var child in children ) Saved( child as JsonObject );
	}
}
