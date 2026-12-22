/// <summary>Host-side player leases shared across scripts. Requests carry gestures, never a player, command or position.</summary>
public sealed class SBGameInteractions : SBInteractions
{
	SuperuserSandboxAdapter _adapter;
	SuperuserHost _host;
	SuperuserHostState _state;
	SuperuserRateLimiter _requests = new SuperuserRateLimiter( 10, 7 );
	SuperuserRateLimiter _actions = new SuperuserRateLimiter( 4, 1 );
	Dictionary<Guid, SBPlayerLease> _byTarget = new Dictionary<Guid, SBPlayerLease>();
	Dictionary<Guid, SBPlayerLease> _held = new Dictionary<Guid, SBPlayerLease>();
	List<SBPlayerLease> _leases = new List<SBPlayerLease>();
	List<SBSession> _groups = new List<SBSession>();
	List<SBPlayerLease> _landings = new List<SBPlayerLease>();
	Connection _actor;
	Player _target;
	Vector3 _point;
	string _gesture;
	string _pull;
	bool _consumed;
	float _review;
	SuperuserRankResolver _resolver;

	public SBGameInteractions( SuperuserSandboxAdapter adapter )
	{
		_adapter = adapter;
		_host = SuperuserHost.Find( adapter.Scene );
		_state = _host.State;
	}

	SBPlayerLease Find( Connection player ) => player is not null && _byTarget.ContainsKey( player.Id ) ? _byTarget[player.Id] : null;
	public bool Busy( Connection player ) => Find( player ) is not null;
	public bool Disarmed( Connection player ) => Find( player )?.Disarm == true;
	public override bool PrivateChat() => _adapter.VoiceGroups != "";
	public override SBSession Channel( Connection player )
	{
		var group = Find( player )?.Group;
		return group is not null && group.Isolate ? group : null;
	}

	void Voice()
	{
		var channels = new List<string>();
		foreach ( var group in _groups )
		{
			if ( !group.Isolate ) continue;
			var ids = new List<string>();
			foreach ( var member in group.Members ) ids.Add( member.Id.ToString() );
			channels.Add( string.Join( ",", ids ) );
		}
		_adapter.VoiceGroups = string.Join( ";", channels );
	}

	public bool PreventDamage( Component.IDamageable.DamageEvent e, Player victim )
	{
		if ( _leases.Count == 0 && _landings.Count == 0 ) return false;
		var attacker = SBGameContacts.Source( e );
		if ( Disarmed( attacker ) ) return true;
		if ( victim is null ) return false;
		var lease = Find( victim.Network.Owner );
		if ( lease is not null && lease.Body == victim && lease.Protect ) return true;
		if ( e.DamageInfo is null || !e.DamageInfo.Tags.Has( "fall" ) ) return false;
		if ( lease is not null && lease.Body == victim && lease.Cushion ) return true;
		for ( int i = _landings.Count - 1; i >= 0; i-- )
		{
			if ( _landings[i].Body != victim || RealTime.Now >= _landings[i].Until ) continue;
			_landings.RemoveAt( i );
			return true;
		}
		return false;
	}

	bool Present( Connection player )
	{
		var id = SuperuserHostState.PlayerId( player );
		return id is not null && _state.FindPlayer( id ) == player && Connection.Find( player.Id ) == player && !_state.Vanish.IsVanished( id );
	}

	bool May( Connection actor, Connection target, string permission, string native )
	{
		if ( actor == target || !Present( actor ) || !Present( target ) || SBGameActions.Protected( _adapter, _state, target ) ) return false;
		var by = actor.SteamId.ToString();
		var to = target.SteamId.ToString();
		var ranks = _state.Resolver;
		return ranks.Immunity( by ) > ranks.TargetImmunity( to ) && ranks.MayAct( by, permission, to ).IsAllowed && ranks.MayAct( by, native, to ).IsAllowed;
	}

	bool Alive( Player player, Connection owner ) => SBContactTravel.Free( _adapter, player, owner ) && player.Scene == _adapter.Scene && SBLeaseSpace.Supported( player );
	bool Authority( SBPlayerLease lease )
	{
		if ( !lease.Script.Enabled( lease.Gate ) || !lease.Current() || !Present( lease.Owner ) || !Alive( lease.Body, lease.Target )
			|| !Alive( lease.OwnerBody, lease.Owner ) || Player.FindForConnection( lease.Owner ) != lease.OwnerBody ) return false;
		if ( _state.Resolver.RankGroup( lease.Owner.SteamId.ToString() ) != lease.OwnerRank || _state.Resolver.RankGroup( lease.Target.SteamId.ToString() ) != lease.TargetRank ) return false;
		if ( lease.Group is null ) return May( lease.Owner, lease.Target, lease.Permission, "admin.players.freeze" )
			&& (!lease.Pin || May( lease.Owner, lease.Target, lease.PinPermission, "admin.players.freeze" ));
		var actor = lease.Owner.SteamId.ToString();
		if ( !_state.Has( actor, "admin.players.teleport" ) || !_state.Has( actor, "admin.players.bring" ) || !_state.Has( actor, lease.Group.Permission ) ) return false;
		return lease.Target == lease.Owner || May( lease.Owner, lease.Target, lease.Permission, "admin.players.bring" );
	}

	void Attach( SBPlayerLease lease )
	{
		for ( int i = _landings.Count - 1; i >= 0; i-- ) if ( _landings[i].Target == lease.Target ) _landings.RemoveAt( i );
		_byTarget.Add( lease.Target.Id, lease );
		_leases.Add( lease );
		if ( lease.Dragging ) _held.Add( lease.Owner.Id, lease );
		if ( lease.Group is not null ) lease.Group.Members.Add( lease.Target );
		lease.Enforce( _adapter, RealTime.Now );
		Superuser.Moved( lease.Target );
	}

	void Release( SBPlayerLease lease, bool move, bool landing )
	{
		_byTarget.Remove( lease.Target.Id );
		_leases.Remove( lease );
		if ( lease.Dragging ) _held.Remove( lease.Owner.Id );
		if ( lease.Group is not null ) lease.Group.Members.Remove( lease.Target );
		if ( landing && lease.Cushion && lease.Current() )
		{
			lease.Until = RealTime.Now + 12f;
			lease.Next = RealTime.Now + 0.35f;
			_landings.Add( lease );
		}
		lease.Restore( _adapter, move );
	}

	void Record( SBPlayerLease lease, string action, string reason )
	{
		_state.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, lease.Owner.SteamId.ToString(), lease.Owner.DisplayName,
			action, "[sBreen: " + lease.Script.Program.Id + "] " + reason, new List<string> { lease.Target.SteamId.ToString() }, "success", "" );
	}

	void End( SBSession group, bool move )
	{
		SBSessionHud.Stop( group );
		_groups.Remove( group );
		for ( int i = group.Members.Count - 1; i >= 0; i-- ) Release( Find( group.Members[i] ), move, false );
		Voice();
	}

	void Revoke( SBPlayerLease lease, string reason )
	{
		var group = lease.Group;
		if ( group is null )
		{
			Release( lease, !_adapter.Scene.IsLoading, false );
			Record( lease, "grip.release", reason );
		}
		else if ( lease.Owner == lease.Target )
		{
			End( group, !_adapter.Scene.IsLoading );
			Record( lease, "session.end", reason );
		}
		else
		{
			Release( lease, !_adapter.Scene.IsLoading, false );
			Voice();
			SBSessionHud.Refresh( group );
			Record( lease, "session.remove", reason );
		}
	}

	public override void Leave( Connection who )
	{
		for ( int i = _leases.Count - 1; i >= 0; i-- )
		{
			if ( i >= _leases.Count ) continue;
			var lease = _leases[i];
			if ( lease.Target == who || lease.Owner == who && lease.Group is null ) Revoke( lease, "disconnect" );
		}
		for ( int i = _landings.Count - 1; i >= 0; i-- ) if ( _landings[i].Target == who || _landings[i].Owner == who ) _landings.RemoveAt( i );
	}

	public override void Stop( SBInstance script ) => Reset( script, true );
	public override void Refresh( SBInstance script ) => Reset( script, false );

	void Reset( SBInstance script, bool stopping )
	{
		for ( int i = _groups.Count - 1; i >= 0; i-- )
		{
			var group = _groups[i];
			if ( group.Script != script ) continue;
			if ( stopping || script.Reconfigured( group.Gate ) ) Revoke( Find( group.Owner ), "component changed" );
			else SBSessionHud.Refresh( group );
		}
		for ( int i = _leases.Count - 1; i >= 0; i-- )
		{
			var lease = _leases[i];
			if ( lease.Script == script && lease.Group is null && (stopping || script.Reconfigured( lease.Gate )) ) Revoke( lease, "component changed" );
		}
		for ( int i = _landings.Count - 1; i >= 0; i-- )
			if ( _landings[i].Script == script && (stopping || script.Reconfigured( _landings[i].Gate )) ) _landings.RemoveAt( i );
		Bind( stopping ? script : null );
	}

	public void Bind( SBInstance skip )
	{
		var active = false;
		foreach ( var script in _state.Modules.Scripts.Active ) if ( script != skip && script.ListensAfterRun( "grip.input" ) ) { active = true; break; }
		_adapter.PlayerGestures = active;
	}

	public void Update()
	{
		if ( _landings.Count == 0 && _leases.Count == 0 && _groups.Count == 0 ) return;
		var now = RealTime.Now;
		var changed = _resolver != _state.Resolver || _hudSettings != _state.Settings.Version;
		_hudSettings = _state.Settings.Version;
		var review = changed || now >= _review;
		if ( review ) { _review = now + 0.25f; _resolver = _state.Resolver; }
		for ( int i = _landings.Count - 1; i >= 0; i-- )
		{
			var item = _landings[i];
			if ( !item.Current() || now >= item.Until || now > item.Next && item.Body.Controller.IsOnGround ) _landings.RemoveAt( i );
		}
		for ( int i = _leases.Count - 1; i >= 0; i-- )
		{
			if ( i >= _leases.Count ) continue;
			var lease = _leases[i];
			if ( _adapter.Scene.IsLoading || _state.IsMigrated || !lease.Current() || review && !Authority( lease ) ) { Revoke( lease, "access or spawn changed" ); continue; }
			if ( lease.Dragging )
			{
				if ( now >= lease.Until || !Equipped( lease.OwnerBody, lease.Owner ) ) { Drop( lease ); continue; }
				SBLeaseSpace.Follow( lease, MathF.Min( 0.1f, RealTime.Delta ) );
			}
			lease.Enforce( _adapter, now );
		}
		if ( changed ) foreach ( var group in _groups ) SBSessionHud.Refresh( group );
	}

	int _hudSettings = -1;

	static bool Equipped( Player player, Connection owner )
	{
		if ( !SBGameActions.Movable( player, owner ) ) return false;
		var inventory = player.GetComponent<PlayerInventory>();
		var gun = inventory is null ? null : inventory.ActiveWeapon as Physgun;
		return gun is not null && gun.IsValid() && gun.Enabled && gun.Network.Owner == owner && !gun._state.IsValid();
	}

	void Drop( SBPlayerLease lease )
	{
		Release( lease, false, true );
		Record( lease, "grip.drop", "released" );
		lease.Script.Event( "grip.input", new List<SBValue> { new SBValue( "player", lease.Owner.SteamId.ToString() ),
			new SBValue( "player", lease.Target.SteamId.ToString() ), SBDataValue.Text( "drop" ) } );
	}

	// Input codes: 0 release, 1 grab, 2 secondary, 3 reload, 4 heartbeat, 5/6 shorten/extend.
	public void Gesture( Connection caller, int code )
	{
		if ( !_adapter.PlayerGestures || _state.IsMigrated || !_state.IsReady || _adapter.Scene.IsLoading || !SuperuserHost.IsHostMachine()
			|| code < 0 || code > 6 || !Present( caller ) || _actor is not null ) return;
		var held = _held.ContainsKey( caller.Id ) ? _held[caller.Id] : null;
		if ( code == 0 ) { if ( held is not null ) Drop( held ); return; }
		var key = caller.Id.ToString();
		if ( !_requests.Allow( key, RealTime.NowDouble, 1 ) ) return;
		var player = Player.FindForConnection( caller );
		if ( !Equipped( player, caller ) || Busy( caller ) ) return;
		if ( held is not null && (!Authority( held ) || RealTime.Now >= held.Until) ) { Revoke( held, "expired" ); return; }
		if ( code >= 4 )
		{
			if ( held is null ) return;
			held.Until = RealTime.Now + 1.25f;
			if ( code != 4 ) held.Distance = Math.Clamp( held.Distance + (code == 5 ? -48f : 48f), 48f, held.Reach );
			return;
		}
		if ( code == 1 && held is not null || code == 3 && held is null || !_actions.Allow( key, RealTime.NowDouble, 1 ) ) return;
		var aim = held is null ? SBLeaseSpace.Aim( player ) : null;
		if ( aim is not null ) _point = aim.Point;
		var body = held is null ? aim?.Target : held.Body;
		if ( body is null || body == player || !Present( body.Network.Owner ) || !Alive( body, body.Network.Owner ) ) return;
		var target = body.Network.Owner;
		if ( held is null && _state.Modules.Grabbing( _state, _adapter, caller, body.GameObject, false ) ) return;
		_actor = caller;
		_target = body;
		_gesture = code == 1 ? "grab" : code == 2 ? "secondary" : "reload";
		_consumed = false;
		_pull = null;
		try
		{
			var args = new List<SBValue> { new SBValue( "player", caller.SteamId.ToString() ), new SBValue( "player", target.SteamId.ToString() ), SBDataValue.Text( _gesture ) };
			foreach ( var module in _state.Modules.Scripts.Active )
			{
				if ( held is not null && held.Script != module || !module.Listens( "grip.input" ) ) continue;
				module.Event( "grip.input", args );
				if ( _consumed ) break;
			}
		}
		finally { _actor = null; _target = null; }
		if ( _pull is null || held is null || held != Find( target ) || !held.Dragging || !Authority( held ) ) return;
		// Enter the ordinary audited dispatcher after the VM has returned. The gesture does not grant authority.
		var result = SuperuserCommandRunner.Run( _state, _host, caller, _pull + " " + target.SteamId );
		if ( result.Outcome != "success" ) _state.Notify( _host, caller, result.Message );
	}

	bool Grip( SBInstance script, string name, List<SBValue> args )
	{
		if ( _actor is null || _target is null || _consumed || !script.Enabled( script.Gate ) ) return false;
		var target = _target.Network.Owner;
		var current = Find( target );
		if ( current is not null && (current.Owner != _actor || current.Script != script || current.Group is not null || !Authority( current )) ) return false;
		if ( name == "grip.pull" )
		{
			if ( current is null || !current.Dragging || _gesture != "reload" ) return false;
			foreach ( var command in script.Program.Commands )
			{
				if ( command.Name != args[0].Text || command.SessionAction != "session.start" || !script.Enabled( command.Gate ) ) continue;
				if ( !May( _actor, target, command.Perm, "admin.players.bring" ) || !_state.Has( _actor.SteamId.ToString(), "admin.players.teleport" ) ) return false;
				_pull = command.QualifiedName;
				_consumed = true;
				return true;
			}
			return false;
		}
		if ( name == "grip.release" )
		{
			if ( current is null || !current.Pin || _gesture != "secondary" ) return false;
			_consumed = true;
			Release( current, false, true );
			Record( current, name, "unpin" );
			return true;
		}
		if ( name != "grip.hold" && name != "grip.pin" ) return false;
		var permission = args[0].Text;
		if ( !SBDataValue.LocalPermission( script.Program, permission ) || !May( _actor, target, permission, "admin.players.freeze" ) ) return false;
		SBPlayerLease next;
		if ( name == "grip.hold" )
		{
			if ( _gesture != "grab" || current is not null || _held.ContainsKey( target.Id ) || _held.ContainsKey( _actor.Id ) ) return false;
			var range = SuperuserArgumentParser.ReadInteger( args[1].Text );
			next = new SBPlayerLease( script, _actor, _target, permission );
			next.Distance = next.OwnerBody.EyeTransform.Position.Distance( _point );
			if ( range < 48 || range > 4096 || next.Distance > range ) return false;
			next.Reach = range;
			next.Offset = next.Origin - _point;
			next.Until = RealTime.Now + 1.25f;
			next.Protect = args[2].Text == "true";
			next.Disarm = args[3].Text == "true";
			next.Cushion = args[4].Text == "true";
			next.Brake = args[5].Text == "true";
		}
		else
		{
			if ( current is null || !current.Dragging || _gesture != "secondary" ) return false;
			next = current;
		}
		var audit = Guid.NewGuid().ToString();
		var actor = _actor.SteamId.ToString();
		var targets = new List<string> { target.SteamId.ToString() };
		var summary = "[sBreen: " + script.Program.Id + "] " + permission;
		var intent = _state.Audit( audit, SuperuserAuditStage.Intent, actor, _actor.DisplayName, name, summary, targets, "", "" );
		if ( intent is null ) return false;
		_state.Journal.Begin( intent );
		try
		{
			if ( _state.Journal.WriteIntent( _state.Store ) is not null ) return false;
			if ( current is null ) Attach( next );
			else
			{
				_held.Remove( _actor.Id );
				next.Pin = true;
				next.PinPermission = permission;
				next.Protect = args[1].Text == "true";
				next.Next = 0f;
				next.Enforce( _adapter, RealTime.Now );
			}
			_consumed = true;
			return true;
		}
		finally
		{
			_state.Journal.End( _state.Store, _state.Audit( audit, SuperuserAuditStage.Outcome, actor, _actor.DisplayName, name, summary, targets, _consumed ? "success" : "failed", "" ) );
		}
	}

	static SBValue Deny( string reason )
	{
		Superuser.Refuse( "denied", reason );
		return SBDataValue.Bool( false );
	}

	public override SBValue Call( SBInstance script, string name, List<SBValue> args, string permission )
	{
		if ( !SuperuserHost.IsHostMachine() || _host.State != _state || _state != script.State || !_state.IsReady || _state.IsMigrated
			|| _adapter.Scene.IsLoading || !_state.Modules.Scripts.Active.Contains( script ) )
			return script.IsCommand ? Deny( "Player interactions are not available on this host." ) : SBDataValue.Bool( false );
		if ( name.StartsWith( "grip." ) ) return SBDataValue.Bool( Grip( script, name, args ) );
		var caller = script.Caller;
		if ( !script.IsCommand || !Present( caller ) || _state.Invocation is null || _state.Invocation.Caller != caller || _state.Invocation.Refusal != ""
			|| !SBDataValue.LocalPermission( script.Program, permission ) || !_state.Has( caller.SteamId.ToString(), permission ) ) return Deny( "An authorized, visible caller is required." );
		var own = Find( caller );
		var group = own?.Group;
		if ( group is not null && (group.Script != script || group.Owner != caller || !Authority( own )) ) group = null;
		if ( name == "session.includes" ) return SBDataValue.Bool( group is not null && args[0].Text == caller.SteamId.ToString() && script.Named( args[1] )
			&& group.Members.Contains( _state.FindPlayer( SBDataValue.Handle( args[1] ) ) ) );
		if ( name == "session.hud" ) return SBSessionHud.Call( script, name, args, group );
		if ( name != "session.start" && group is null ) return Deny( "You have no active group here." );
		if ( name == "session.end" )
		{
			foreach ( var member in group.Members ) if ( member != caller ) Superuser.Target( member.SteamId.ToString() );
			End( group, group.ReturnAll );
			return SBDataValue.Bool( true );
		}
		if ( !script.Named( args[0] ) ) return Deny( "Select the participant explicitly." );
		var target = _state.FindPlayer( SBDataValue.Handle( args[0] ) );
		if ( !May( caller, target, permission, "admin.players.bring" ) || !_state.Has( caller.SteamId.ToString(), "admin.players.teleport" ) )
			return Deny( "Check Bring, Teleport, player visibility and immunity." );
		var active = Find( target );
		if ( name == "session.remove" )
		{
			if ( active is null || active.Group != group ) return Deny( "That player is not in your group." );
			Release( active, args[1].Text == "true", false );
			Voice();
			SBSessionHud.Refresh( group );
			return SBDataValue.Bool( true );
		}
		var create = name == "session.start";
		if ( create && own is not null || !create && name != "session.add" || _held.ContainsKey( target.Id ) ) return Deny( "A player is already occupied." );
		if ( active is not null && (!create || active.Script != script || active.Owner != caller || !active.Dragging || !Authority( active ))
			|| active is null && _held.ContainsKey( caller.Id ) ) return Deny( "A player is already held or in a group." );
		var player = Player.FindForConnection( caller );
		var body = Player.FindForConnection( target );
		if ( !Alive( player, caller ) || !Alive( body, target ) ) return Deny( "Both players must be alive, on foot and free." );
		if ( create )
		{
			var point = args[1].Text;
			var center = player.WorldPosition;
			if ( point != "" )
			{
				var p = SBGeometry.Single( point );
				if ( p is null ) return Deny( "Invalid group point." );
				center = new Vector3( (float)p.X( 0 ), (float)p.Y( 0 ), (float)p.Z( 0 ) );
			}
			var clear = SBLeaseSpace.Landing( player, center, null );
			if ( clear is null ) return Deny( "No clear landing for the group leader." );
			var spot = clear.Point;
			foreach ( var other in _groups ) if ( other.Center.Distance( spot ) < 640f ) return Deny( "Another group occupies this location." );
			group = new SBSession { Script = script, Gate = script.Gate, Permission = permission, Owner = caller, Center = spot,
				Started = RealTime.Now, ReturnAll = args[2].Text == "true", Isolate = args[3].Text == "true",
				Protect = args.Count < 5 || args[4].Text == "true", Disarm = args.Count < 6 || args[5].Text == "true" };
		}
		if ( group.Members.Count > SuperuserInvocation.MaximumTargets ) return Deny( "The group is full." );
		var landing = SBLeaseSpace.Landing( body, group.Center, _leases );
		if ( landing is null ) return Deny( "No clear landing for that participant." );
		var entrant = new SBPlayerLease( script, caller, body, permission ) { Group = group, Protect = group.Protect, Disarm = group.Disarm, Anchor = landing.Point };
		if ( active is not null )
		{
			entrant.Origin = active.Origin;
			entrant.Facing = active.Facing;
			Release( active, false, false );
		}
		if ( create )
		{
			_groups.Add( group );
			Attach( new SBPlayerLease( script, caller, player, permission ) { Group = group, Protect = group.Protect, Disarm = group.Disarm, Anchor = group.Center } );
		}
		Attach( entrant );
		Voice();
		if ( !create ) SBSessionHud.Refresh( group );
		return SBDataValue.Bool( true );
	}
}
