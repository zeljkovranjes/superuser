/// <summary>The Sandbox implementation of one script's contact subscription. All targets come from the host's contact frame.</summary>
public sealed class SBSandboxContacts : SBContactGame
{
	SBGameContacts _game;
	SBInstance _instance;
	List<SBContactLease> _leases = new List<SBContactLease>();
	Dictionary<Guid, SBContactLease> _byOwner = new Dictionary<Guid, SBContactLease>();
	HashSet<Guid> _audience = new HashSet<Guid>();
	bool _stopped;

	public SBSandboxContacts( SBGameContacts game, SBInstance instance )
	{
		_game = game;
		_instance = instance;
	}

	public override Connection Actor( GameObject item ) => SBGameContacts.PlayerOwner( item );
	public override float Combat( Connection actor ) => _game.Combat( actor );

	public override string Family( GameObject root )
	{
		if ( root is null || !root.IsValid() || root.IsDestroyed || !root.IsRoot ) return "skip";
		var all = FindMode.EverythingInSelfAndDescendants;
		if ( root.Components.Get<Player>( all ) is not null || root.Components.Get<PlayerData>( all ) is not null ) return "skip";
		if ( root.Components.Get<Sandbox.Npcs.BaseNpc>( all ) is not null || root.Tags.Has( "npc" ) ) return "npc";
		if ( root.Components.Get<FourWheelVehicle>( all ) is not null || root.Components.Get<DrivenProp>( all ) is not null
			|| root.Components.Get<BaseChair>( all ) is not null || root.Components.Get<BaseCombatWeapon>( all ) is not null ) return "entity";
		var prop = root.Components.Get<Prop>( all );
		if ( prop is not null ) return prop.IsStatic && !root.Tags.Has( "removable" ) ? "skip" : "prop";
		if ( root.Components.Get<BuilderProp>( all ) is not null ) return "prop";
		return root.Components.Get<Ownable>( FindMode.EverythingInSelf ) is not null ? "entity" : "";
	}

	public override bool Free( Connection actor, SBContactRow issuer )
	{
		var body = Resolve( actor );
		var adapter = _game.Adapter;
		if ( body is null || issuer is null || adapter.Actions is null ) return false;
		var id = SuperuserHostState.PlayerId( actor );
		if ( id is null || id == issuer.Author || !_instance.Contacts.Granted( issuer, "admin.players.jail", id )
			|| _instance.State.Resolver.Immunity( issuer.Author ) <= _instance.State.Resolver.Immunity( id ) ) return false;
		return adapter.Actions.FreeVisitor( adapter, _instance.State, body, actor, issuer.Author );
	}

	public override bool Held( GameObject item ) => Grips( item, false );
	public override void Release( GameObject item )
	{
		if ( !_stopped && SuperuserHost.IsHostMachine() ) Grips( item, true );
	}

	bool Grips( GameObject item, bool release )
	{
		if ( item is null || !item.IsValid() || !item.IsRoot ) return false;
		var adapter = _game.Adapter;
		var count = 0;
		foreach ( var gun in adapter.Scene.GetAllComponents<Physgun>() )
		{
			if ( ++count > 256 ) break;
			if ( !gun.Enabled || !gun.IsGrabbing( item ) || gun.Network.Owner is null ) continue;
			if ( !release ) return true;
			using ( Rpc.FilterInclude( gun.Network.Owner ) ) adapter.ContactDrop( item );
		}
		count = 0;
		foreach ( var carry in adapter.Scene.GetAllComponents<PlayerCarry>() )
		{
			if ( ++count > 256 ) break;
			if ( !carry.IsCarrying || carry.Held is null || !carry.Held.IsValid() || carry.Held.Root != item || carry.Network.Owner is null ) continue;
			if ( !release ) return true;
			using ( Rpc.FilterInclude( carry.Network.Owner ) ) adapter.ContactDrop( item );
		}
		return false;
	}

	Player Resolve( Connection actor )
	{
		if ( _stopped || actor is null || actor.IsDedicatedServer || Connection.Find( actor.Id ) != actor || !SuperuserHost.IsHostMachine() || _instance.Failed ) return null;
		var adapter = _game.Adapter;
		if ( !adapter.IsValid() || adapter.GameObject.IsDestroyed || adapter.Contacts != _game || adapter.Scene.IsLoading || !_instance.State.IsReady || _instance.State.IsMigrated ) return null;
		var body = Player.FindForConnection( actor );
		return body is not null && body.IsValid() && !body.GameObject.IsDestroyed && body.Health >= 1f && body.Network.Owner == actor && body.Scene == adapter.Scene ? body : null;
	}

	SBContactLease Lease( Connection actor, Player body, bool create )
	{
		if ( _byOwner.ContainsKey( actor.Id ) )
		{
			var current = _byOwner[actor.Id];
			if ( current.Pawn.Body == body && current.Pawn.Owner == actor ) return current;
			Drop( _leases.IndexOf( current ) );
		}
		if ( !create || _leases.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) return null;
		var pawn = _game.Attach( actor, body );
		var lease = new SBContactLease { Pawn = pawn, Script = _instance };
		_leases.Add( lease );
		_byOwner[actor.Id] = lease;
		pawn.Layers.Add( lease );
		return lease;
	}

	public override void Begin( Connection actor, float dt )
	{
		var body = Resolve( actor );
		if ( body is null ) return;
		var lease = Lease( actor, body, true );
		if ( lease is not null ) lease.Reset( dt );
	}

	public override void End( Connection actor )
	{
		var body = Resolve( actor );
		if ( body is null ) { Exit( actor ); return; }
		var lease = Lease( actor, body, false );
		if ( lease is null || !lease.Inside ) return;
		var pawn = lease.Pawn;
		lease.Probe( pawn.Equipped() );
		if ( _stopped || !pawn.Current() ) return;
		pawn.Apply();
		if ( _stopped || !pawn.Current() ) return;
		// Settle after the VM returns so the game's damage callbacks can run their own attempt frames.
		if ( lease.Kill ) body.OnDamage( new DamageInfo( 1000000f, null, null ) );
		else if ( lease.Health < 0f ) body.OnDamage( new DamageInfo( MathF.Min( 5000f, -lease.Health ), null, null ) );
		else if ( lease.Health > 0f && body.Health < body.MaxHealth ) body.Health = MathF.Min( body.MaxHealth, body.Health + lease.Health );
	}

	public override void Exit( Connection actor )
	{
		if ( actor is null || !_byOwner.ContainsKey( actor.Id ) ) return;
		var layer = _byOwner[actor.Id];
		if ( layer.Pawn.Owner != actor ) return;
		layer.Reset( 0f );
		layer.Inside = false;
		if ( layer.FrozenUntil > RealTime.Now && layer.Pawn.Current() ) layer.Pawn.Apply();
		else Drop( _leases.IndexOf( layer ) );
	}

	void Drop( int i )
	{
		var layer = _leases[i];
		_leases.RemoveAt( i );
		_byOwner.Remove( layer.Pawn.Owner.Id );
		layer.Pawn.Remove( layer, _stopped );
	}

	public override void Tick( float now )
	{
		if ( _stopped ) return;
		for ( var i = _leases.Count - 1; i >= 0; i-- )
		{
			var layer = _leases[i];
			var pawn = layer.Pawn;
			if ( !pawn.Current() ) { Drop( i ); continue; }
			if ( layer.FrozenUntil <= 0f ) continue;
			var target = SuperuserHostState.PlayerId( pawn.Owner );
			if ( layer.FrozenUntil <= RealTime.Now || target is null || layer.FreezeRevision != _instance.Records.Revision
				|| !_instance.Contacts.Granted( layer.FreezeIssuer, "admin.players.freeze", target ) || _instance.State.Vanish.IsVanished( target )
				|| SBGameActions.Protected( _game.Adapter, _instance.State, pawn.Owner ) || !SBGameActions.Movable( pawn.Body, pawn.Owner ) )
			{
				layer.FrozenUntil = 0f;
				layer.FreezeIssuer = null;
				if ( !layer.Inside ) { Drop( i ); continue; }
			}
			pawn.Apply();
		}
	}

	public override void Stop()
	{
		if ( _stopped ) return;
		_stopped = true;
		while ( _leases.Count > 0 ) Drop( _leases.Count - 1 );
		var adapter = _game.Adapter;
		if ( !SuperuserHost.IsHostMachine() || !adapter.IsValid() || adapter.GameObject.IsDestroyed ) return;
		foreach ( var id in _audience )
		{
			var player = Connection.Find( id );
			if ( player is not null ) using ( Rpc.FilterInclude( player ) ) adapter.ContactMessage( _instance.Program.Id, "", "", "", 0f, "", "" );
		}
		_audience.Clear();
	}

	static float Number( SBValue value ) => (float)SuperuserArgumentParser.ReadNumber( value.Text );

	public override void Effect( Connection actor, string name, List<SBValue> args, string phase, string shape )
	{
		var body = Resolve( actor );
		if ( body is null ) return;
		var adapter = _game.Adapter;
		if ( name == "contact.freeze" )
		{
			var seconds = Number( args[0] );
			if ( phase != "attempt" || Issuer is null || !(seconds >= 0.1f && seconds <= 30f) || SBGameActions.Protected( adapter, _instance.State, actor ) || !SBContactTravel.Free( adapter, body, actor ) ) return;
			var freeze = Lease( actor, body, true );
			if ( freeze is null || freeze.Pawn.FrozenUntil > RealTime.Now ) return;
			freeze.Anchor = body.WorldPosition;
			freeze.FreezeIssuer = Issuer;
			freeze.FreezeRevision = _instance.Records.Revision;
			freeze.FrozenUntil = RealTime.Now + seconds;
			freeze.Pawn.Apply();
			return;
		}
		if ( phase != "enter" && phase != "stay" && phase != "exit" ) return;
		if ( name == "contact.sound" || name == "contact.banner" || name == "contact.outline" )
		{
			if ( _audience.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) foreach ( var id in _audience.ToList() ) if ( Connection.Find( id ) is null ) _audience.Remove( id );
			_audience.Add( actor.Id );
			if ( name == "contact.outline" )
			{
				if ( SuperuserPrefixColor.ParseHex( args[0].Text ) >= 0 ) using ( Rpc.FilterInclude( actor ) ) adapter.ContactOutline( _instance.Program.Id, shape, args[0].Text, Number( args[1] ) );
			}
			else if ( name == "contact.sound" )
			{
				var path = args[0].Text.ToLowerInvariant();
				if ( SBContactMessage.SoundPath( path ) ) using ( Rpc.FilterInclude( actor ) ) adapter.ContactMessage( _instance.Program.Id, "", "", "", 0f, path, "" );
			}
			else if ( SBContactMessage.Valid( args[0].Text, args[1].Text, args[2].Text, Number( args[3] ) ) )
				using ( Rpc.FilterInclude( actor ) ) adapter.ContactMessage( _instance.Program.Id, args[0].Text, args[1].Text, args[2].Text, Number( args[3] ), "", SBContactMessage.Options( args ) );
			return;
		}
		if ( name == "contact.travel" ) { adapter.ScriptTravel( actor, args[0].Text ); return; }
		if ( name == "contact.spawn" ) { SBContactTravel.Spawn( adapter, actor ); return; }
		if ( name == "contact.push" ) { SBContactTravel.Push( adapter, actor, body, shape ); return; }
		if ( phase == "exit" )
		{
			if ( name == "contact.kill" ) body.OnDamage( new DamageInfo( 1000000f, null, null ) );
			return;
		}
		var lease = Lease( actor, body, false );
		if ( lease is null || !lease.Inside ) return;
		switch ( name )
		{
			case "contact.kill": lease.Kill = true; break;
			case "contact.health": lease.Vital( Number( args[0] ), args.Count > 1 ? Number( args[1] ) : 0f ); break;
			case "contact.motion": lease.Motion( args[0].Text, Number( args[1] ) ); break;
			case "contact.disarm": lease.Disarm( args[0].Text, false ); break;
			case "contact.disarmExcept": lease.Disarm( args[0].Text, true ); break;
			case "contact.blockPush": lease.BlockPush = true; break;
			case "contact.ghost":
				var family = args[0].Text;
				lease.Ghost |= family == "players" ? 1 : family == "props" ? 2 : family == "vehicles" ? 4 : 0;
				break;
		}
	}
}
