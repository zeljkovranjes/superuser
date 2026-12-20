/// <summary>
/// The host's watch over where players are, a few players a frame (<see cref="PerFrame"/>) so a full server costs the
/// same each frame: entry (moved back to where they last stood outside), vehicles coming in, entry and exit messages
/// and titles, damage over time and noclip. Nothing runs while no area does anything.
/// </summary>
public sealed class SuperuserAreasPresence
{
	const int PerFrame = 16;
	const int MostPlayers = 1024;
	const float TellSeconds = 3f;
	const float HurtSeconds = 1f;
	// How far past an area's edge a player is put who has no earlier spot outside it
	const float ExitMargin = 48f;

	Dictionary<Guid, SuperuserAreaPresence> _players = new Dictionary<Guid, SuperuserAreaPresence>();
	List<Connection> _queue = new List<Connection>();
	List<string> _noclip = new List<string>();
	// Players whose weapon in hand may not be used where they stand: their machines hold its trigger
	List<string> _nofire = new List<string>();
	int _cursor;
	bool _noclipChanged;

	public void Clear()
	{
		_players.Clear();
		_queue.Clear();
		_cursor = 0;
		_noclipChanged = _noclip.Count > 0 || _nofire.Count > 0;
		_noclip.Clear();
		_nofire.Clear();
	}

	/// <summary>Nothing is watched any more: noclip and weapons are given back to everyone they were kept from.</summary>
	public void Rest( SuperuserAreasNet net )
	{
		if ( _noclip.Count == 0 && _nofire.Count == 0 && !_noclipChanged ) return;
		Clear();
		_noclipChanged = false;
		net.NoNoclip = "";
		net.NoFire = "";
	}

	public void Left( Connection player )
	{
		if ( player is null ) return;
		_players.Remove( player.Id );
		var id = SuperuserHostState.PlayerId( player );
		if ( id is not null && _noclip.Remove( id ) ) _noclipChanged = true;
		if ( id is not null && _nofire.Remove( id ) ) _noclipChanged = true;
	}

	SuperuserAreaPresence Of( Connection player )
	{
		if ( _players.ContainsKey( player.Id ) ) return _players[player.Id];
		var state = new SuperuserAreaPresence();
		if ( _players.Count < MostPlayers ) _players[player.Id] = state;
		return state;
	}

	public void Tick( Scene scene, SuperuserAreasNet net, SuperuserAreas areas )
	{
		if ( _cursor >= _queue.Count )
		{
			_queue.Clear();
			foreach ( var connection in Connection.All )
				if ( _queue.Count < MostPlayers ) _queue.Add( connection );
			_cursor = 0;
			if ( _noclipChanged )
			{
				_noclipChanged = false;
				net.NoNoclip = string.Join( ",", _noclip );
				net.NoFire = string.Join( ",", _nofire );
			}
		}
		var host = SuperuserHost.Find( scene );
		var adapter = host is null ? null : host.Adapter;
		if ( adapter is null ) return;
		for ( var done = 0; done < PerFrame && _cursor < _queue.Count; done++ )
		{
			Connection player = _queue[_cursor++];
			if ( player is null ) continue;
			var body = adapter.Body( player );
			if ( body is null || !body.IsValid() || !body.Enabled ) continue;
			Check( net, areas, adapter, player, body );
		}
	}

	// The area whose rule of this kind decides here, when it applies to this player
	static SuperuserAreaVolume Rule( SuperuserAreas areas, int kind, Vector3 at, List<string> ranks, string team )
	{
		var volume = areas.Set.Winner( kind, at.x, at.y, at.z );
		return volume is not null && volume.Rules.Active( kind ).Applies( ranks, team ) ? volume : null;
	}

	void Check( SuperuserAreasNet net, SuperuserAreas areas, SuperuserGameAdapter adapter, Connection player, GameObject body )
	{
		var state = Of( player );
		var at = body.WorldPosition;
		var ranks = Superuser.DirectRanksOf( player );
		var team = areas.TeamOf( player );
		var bypass = areas.Bypasses( player, ranks );
		if ( bypass )
		{
			state.HasAllowed = false;
			state.Brought = false;
		}
		else if ( Entry( net, areas, player, body, state, at, ranks, team ) ) return;
		if ( !bypass && adapter.IsSeated( player ) ) Vehicle( areas, player, body, state, at, ranks, team );
		else state.HasVehicle = false;
		var current = areas.Set.Winner( -1, at.x, at.y, at.z );
		var name = current is null ? "" : current.Name;
		if ( name != state.Inside )
		{
			Leaving( areas, player, state.Inside, ranks, team );
			state.Inside = name;
			if ( current is not null ) Entering( net, player, current, ranks, team );
		}
		var damage = bypass ? null : Rule( areas, SuperuserAreaRules.Damage, at, ranks, team );
		if ( damage is not null && RealTime.Now >= state.HurtAt && areas.GameSupport is not null )
		{
			state.HurtAt = RealTime.Now + HurtSeconds;
			areas.GameSupport.Hurt( body, damage.Rules.Active( SuperuserAreaRules.Damage ).Amount );
		}
		Noclip( player, !bypass && Rule( areas, SuperuserAreaRules.Noclip, at, ranks, team ) is not null );
		Fire( player, !bypass && Firing( areas, state, body, at, ranks, team ) );
	}

	// The weapon in hand may not be used here: a weapons rule with "use" that lists it (or all weapons)
	static bool Firing( SuperuserAreas areas, SuperuserAreaPresence state, GameObject body, Vector3 at, List<string> ranks, string team )
	{
		var volume = Rule( areas, SuperuserAreaRules.Weapons, at, ranks, team );
		if ( volume is null || areas.GameSupport is null ) return false;
		var rule = volume.Rules.Active( SuperuserAreaRules.Weapons );
		if ( !rule.Use ) return false;
		var held = areas.GameSupport.Weapon( body );
		if ( held is null ) return false;
		if ( rule.ListMode == "all" ) return true;
		if ( state.WeaponId != held.Id )
		{
			state.WeaponId = held.Id;
			state.WeaponName = areas.GameSupport.WeaponName( held );
			state.WeaponPath = held.PrefabInstanceSource ?? "";
		}
		return rule.Restricts( state.WeaponName, state.WeaponPath );
	}

	void Fire( Connection player, bool blocked )
	{
		var state = Of( player );
		if ( state.NoFire == blocked ) return;
		state.NoFire = blocked;
		var id = SuperuserHostState.PlayerId( player );
		if ( id is null ) return;
		if ( blocked && !_nofire.Contains( id ) ) _nofire.Add( id );
		else if ( !blocked ) _nofire.Remove( id );
		_noclipChanged = true;
	}

	// True when the player was sent back out of an area they may not enter
	bool Entry( SuperuserAreasNet net, SuperuserAreas areas, Connection player, GameObject body, SuperuserAreaPresence state, Vector3 at, List<string> ranks, string team )
	{
		var entry = Rule( areas, SuperuserAreaRules.Entry, at, ranks, team );
		if ( entry is null )
		{
			state.Allowed = at;
			state.HasAllowed = true;
			state.Brought = false;
			return false;
		}
		if ( entry.Rules.Active( SuperuserAreaRules.Entry ).Carry && (state.Brought || (areas.GameSupport is not null && areas.GameSupport.Held( body ))) )
		{
			state.Brought = true;
			return false;
		}
		// Back to where they last stood outside. Spawned inside, or the rule came on around them: out across the nearest edge
		var back = state.Allowed;
		if ( !state.HasAllowed || entry.Contains( back.x, back.y, back.z ) )
		{
			entry.Out( at.x, at.y, ExitMargin );
			back = new Vector3( entry.OutX, entry.OutY, at.z );
		}

		net.SendMove( player, back );
		Tell( player, state, "entry", "You can't go into " + entry.Name + "." );
		return true;
	}

	// In or on a vehicle: an area that keeps vehicles out puts it back where it was outside
	void Vehicle( SuperuserAreas areas, Connection player, GameObject body, SuperuserAreaPresence state, Vector3 at, List<string> ranks, string team )
	{
		var vehicle = body.Root;
		if ( vehicle is null || !vehicle.IsValid() || vehicle.Id == body.Id ) return;
		var rule = Rule( areas, SuperuserAreaRules.Vehicles, at, ranks, team );
		if ( rule is null || !rule.Rules.Active( SuperuserAreaRules.Vehicles ).Enter )
		{
			state.VehicleAllowed = vehicle.WorldPosition;
			state.HasVehicle = true;
			return;
		}
		if ( state.HasVehicle )
		{
			vehicle.WorldPosition = state.VehicleAllowed;
			vehicle.Transform.ClearInterpolation();
			var physics = vehicle.Components.Get<Rigidbody>( FindMode.EnabledInSelfAndDescendants );
			if ( physics is not null ) physics.Velocity = Vector3.Zero;
			Superuser.Moved( player );
		}
		Tell( player, state, "vehicle", "Vehicles can't go into " + rule.Name + "." );
	}

	void Entering( SuperuserAreasNet net, Connection player, SuperuserAreaVolume area, List<string> ranks, string team )
	{
		if ( area.Message != "" ) Superuser.Notify( player, area.Message );
		var notify = area.Rules.Active( SuperuserAreaRules.Notify );
		if ( notify is null || !notify.Applies( ranks, team ) || area.Title == "" ) return;
		net.SendWelcome( player, area.Title, area.Subtitle );
	}

	static void Leaving( SuperuserAreas areas, Connection player, string name, List<string> ranks, string team )
	{
		if ( name == "" ) return;
		var area = areas.Set.Named( name );
		var notify = area is null ? null : area.Rules.Active( SuperuserAreaRules.Notify );
		if ( notify is null || !area.Enabled || area.Exit == "" || !notify.Applies( ranks, team ) ) return;
		Superuser.Notify( player, area.Exit );
	}

	void Noclip( Connection player, bool blocked )
	{
		var state = Of( player );
		if ( state.NoNoclip == blocked ) return;
		state.NoNoclip = blocked;
		var id = SuperuserHostState.PlayerId( player );
		if ( id is null ) return;
		if ( blocked && !_noclip.Contains( id ) ) _noclip.Add( id );
		else if ( !blocked ) _noclip.Remove( id );
		_noclipChanged = true;
	}

	/// <summary>Combat has a separate cooldown: a burst of denied hits can't drown out an entry warning.</summary>
	public static void Tell( Connection player, SuperuserAreaPresence state, string what, string text )
	{
		var combat = what == "combat";
		if ( RealTime.Now - (combat ? state.CombatAt : state.ToldAt) < TellSeconds ) return;
		if ( combat ) state.CombatAt = RealTime.Now;
		else state.ToldAt = RealTime.Now;
		Superuser.Notify( player, text );
	}

	public bool GripBlocked( Connection holder, Guid root )
	{
		if ( !_players.ContainsKey( holder.Id ) ) return false;
		var state = _players[holder.Id];
		return state.ReleaseAt > RealTime.Now && state.BlockedGrip == root;
	}

	/// <summary>A player's state for an event elsewhere (for its notice timing).</summary>
	public SuperuserAreaPresence For( Connection player ) => Of( player );
}
