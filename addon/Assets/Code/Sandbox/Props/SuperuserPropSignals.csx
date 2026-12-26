/// <summary>
/// Host-side audit of saved and live contraptions. Sandbox and Wirebox both accept connections outside the
/// spawn hooks. Their RPCs have no cancellable per-port hook: disconnect existing routes, not the endpoints.
/// </summary>
public sealed class SuperuserPropSignals
{
	const int Budget = 128;
	const float Interval = 0.2f;

	SuperuserHostState _host;
	SuperuserPropProtectionState _state;
	SuperuserPropProtectionSettings _settings;
	SuperuserPipPolicy _policy = new SuperuserPipPolicy();
	SuperuserPipPorts _ports;
	Dictionary<string, ManualLink> _carriers = new Dictionary<string, ManualLink>();
	Dictionary<string, int> _kept = new Dictionary<string, int>();
	const string ComponentPort = "$component";
	bool _inputs, _lighting, _tracking;
	Dictionary<string, bool> _refused = new Dictionary<string, bool>();
	Dictionary<string, int> _lights = new Dictionary<string, int>();
	Dictionary<Guid, string> _accepted = new Dictionary<Guid, string>();
	List<object> _page = new List<object>( Budget );
	float _next;
	bool _wirebox;
	int _stage = -1;
	int _offset, _index, _port;
	int _wire = -1;

	// One scan for Core and any installed prop policies. Never create or enable a protection module here.
	public void Step( Scene scene, SuperuserHostState host )
	{
		var registry = host.Settings.Registry;
		if ( _stage >= 0 && (_host != host || _policy.Active != SuperuserPipPolicy.Enabled( registry )
			|| (_state is not null && (!_state.Running || _state.Settings != _settings))) )
		{
			_stage = -1;
			_next = 0;
		}
		if ( _stage < 0 )
		{
			if ( RealTime.Now < _next )
			{
				if ( _ports is not null ) _ports.Discover( scene );
				return;
			}
			_next = RealTime.Now + Interval;
			_host = host;
			var net = SuperuserPropProtectionNet.Find( scene );
			_state = net is not null && net.IsRunning ? net.State : null;
			_settings = _state is null ? null : _state.Settings;
			_inputs = _settings is not null && _settings.Listening( "wire.input" );
			_lighting = _settings is not null && _settings.Listening( "world.light" );
			_tracking = _settings is not null && _settings.Listening( "world.tracking" );
			_policy.Begin( registry );
			_carriers.Clear();
			_page.Clear();
			_index = 0;
			_port = 0;
			_wire = -1;
			if ( _inputs || _policy.Active ) _ports ??= new SuperuserPipPorts();
			else _ports = null;
			if ( _ports is null && !_lighting && !_tracking ) return;
			_wirebox = (_inputs || _lighting || _tracking) && TypeLibrary.GetType( "WireNode" ) is not null;
			_stage = _ports is not null ? 0 : 6;
			_offset = 0;
			_lights.Clear();
			_accepted.Clear();
		}
		if ( _ports is not null ) _ports.Discover( scene );
		_refused.Clear();
		int budget = Budget;
		while ( budget > 0 )
		{
			if ( _index >= _page.Count && !NextPage( scene ) ) return;
			budget--;
			var item = _page[_index] as Component;
			if ( _page[_index] is GameObject go )
			{
				if ( go.IsValid() && !go.IsDestroyed )
				{
					budget = CheckNode( go, null, budget );
					if ( _wire >= 0 ) continue;
				}
			}
			else if ( Live( item ) && item.Active )
			{
				if ( _stage == 0 && item is ManualLink pair ) CheckPair( pair );
				else if ( _stage == 6 && item is CameraEntity camera ) CheckCamera( camera );
				else if ( _stage == 5 && item is TVEntity tv ) CheckDisplay( tv );
				else if ( _stage <= 4 || _stage == 10 )
				{
					var names = _ports.Outputs( item );
					if ( _port < names.Count )
					{
						budget = CheckOutput( item, names[_port], budget );
						if ( _wire >= 0 || ++_port < names.Count ) continue;
					}
				}
				else
				{
					if ( _inputs && _wirebox ) budget = CheckNode( item.GameObject.Root, item, budget );
					if ( _wire >= 0 ) continue;
					if ( _lighting && (item is PointLightEntity || item is SpotLightEntity) ) CheckLight( item );
				}
			}
			_index++;
			_port = 0;
			_wire = -1;
		}
	}

	// Snapshot one page, never retain an engine enumeration lock across frames. A single output can span
	// several updates. Keep its reverse cursor and each owner's light total until all indexes are drained.
	bool NextPage( Scene scene )
	{
		_index = 0;
		_page.Clear();
		while ( true )
		{
			if ( _offset < 0 )
			{
				_stage++;
				_offset = 0;
			}
			IEnumerable<object> items = null;
			switch ( _stage )
			{
				case 0: items = scene.GetAllComponents<ManualLink>(); break;
				case 1: items = scene.GetAllComponents<ButtonEntity>(); break;
				case 2: items = scene.GetAllComponents<SeatSignals>(); break;
				case 3: items = scene.GetAllComponents<MotorEntity>(); break;
				case 4: items = scene.GetAllComponents<LengthConstraintEntity>(); break;
				case 5: items = scene.GetAllComponents<TVEntity>(); break;
				case 6: if ( _tracking ) items = scene.GetAllComponents<CameraEntity>(); break;
				// WirePorts.ResolveOwner adds adapters to untagged Sandbox roots. The game's powered
				// devices, WeaponControls and the actual guns all implement IPlayerControllable.
				case 7:
					if ( _inputs && _wirebox ) items = scene.GetAllComponents<IPlayerControllable>();
					else if ( _lighting ) items = scene.GetAllComponents<PointLightEntity>();
					break;
				case 8:
					if ( _lighting && (!_inputs || !_wirebox) ) items = scene.GetAllComponents<SpotLightEntity>();
					break;
				case 9: if ( _wirebox ) items = scene.FindAllWithTag( "wire" ); break;
				case 10: if ( _ports is not null ) items = _ports.Additional(); break;
				default: _stage = -1; return false;
			}
			if ( items is not null )
			{
				if ( _offset > 0 ) items = items.Skip( _offset );
				_page.AddRange( items.Take( Budget ) );
			}
			_offset = _page.Count < Budget ? -1 : _offset + _page.Count;
			if ( _page.Count > 0 ) return true;
		}
	}

	static bool Live( Component item ) => item.IsValid() && !item.GameObject.IsDestroyed;

	// Never infer authorship from physics/network authority. WirePlacementTool.SpawnDevice sets Ownable but
	// reports no created objects. Read it only as a fallback; don't adopt, transfer or edit a creator record.
	string Owner( GameObject go )
	{
		var root = go.Root;
		var player = go.Components.Get<Player>( FindMode.Enabled | FindMode.Disabled | FindMode.InSelf | FindMode.InAncestors );
		if ( player is not null )
		{
			var connection = player.Network.Owner;
			return connection is not null && !connection.IsDedicatedServer ? connection.SteamId.ToString() : null;
		}
		if ( !SuperuserPropProtectionProps.Trackable( root ) || root.Tags.Has( "npc" ) ) return null;
		var record = _state is null ? null : _state.Props.Get( root );
		if ( record is not null && record.IsOwned ) return record.Owner;
		var ownable = go.Components.Get<Ownable>( FindMode.Enabled | FindMode.Disabled | FindMode.InSelf | FindMode.InAncestors );
		var owner = ownable is null ? null : ownable.Owner;
		return owner is not null && !owner.IsDedicatedServer ? owner.SteamId.ToString() : null;
	}

	// As in SignalSystem.CanDrive, use the source's owner. No wire records who clicked it. Only police a
	// player-owned receiver, using its rank if the source has none; an unowned map device is never a target.
	bool Refuses( Component source, Component target, string input )
	{
		if ( !_inputs || !Live( target ) || string.IsNullOrEmpty( input ) ) return false;
		var kind = target.ToString();
		// Wirebox1..8 relay native outputs to the bridge, not to the user's actual input. Keep the relay.
		if ( kind == "WireSandboxAdapter" ) return false;
		var owner = Owner( target.GameObject );
		if ( owner is null ) return false;
		// A malformed saved connection must not overflow the VM when a handler builds "device.input".
		if ( input.Length > SBVm.MaximumText - kind.Length - 1 ) return false;
		var actor = Live( source ) ? Owner( source.GameObject ) ?? owner : owner;
		var player = target.Components.Get<Player>( FindMode.Enabled | FindMode.Disabled | FindMode.InSelf | FindMode.InAncestors ) is not null;
		var authorized = _state.ToolAuthorized( actor, owner );
		var port = input.ToLowerInvariant();
		// Scope reuse to this frame's budget. Both endpoint rights and the actor's rank can change between pages.
		var key = $"{actor}:{player}:{authorized}:{kind.Length}:{kind}{port}";
		if ( _refused.ContainsKey( key ) ) return _refused[key];
		var decision = _state.Settings.Decide( "wire.input", actor, "", new List<SBValue>
		{
			SBDataValue.Text( kind ), SBDataValue.Text( port ), SBDataValue.Bool( player ), SBDataValue.Bool( authorized )
		} );
		_refused[key] = decision.Denied;
		return decision.Denied;
	}

	static bool Same( string a, string b ) => string.Equals( a, b, System.StringComparison.OrdinalIgnoreCase );

	// Only the two reciprocal carrier children created by ManualLink.CreatePair. OnDestroy releases the input,
	// publishes the changed output and destroys the other child. Never remove a wire endpoint or a plain weld.
	static bool Carrier( ManualLink pair, Component source, Component target )
	{
		if ( !Live( pair ) || !Live( source ) || !Live( target ) || !pair.Body.IsValid() || pair.Body.IsDestroyed ) return false;
		if ( pair.SignalSource != source || pair.SignalTarget != target || pair.Body == pair.GameObject ) return false;
		if ( pair.GameObject.Parent != source.GameObject.Root || pair.Body.Parent != target.GameObject.Root ) return false;
		if ( pair.GameObject == source.GameObject || pair.Body == target.GameObject || pair.Body == source.GameObject || pair.GameObject == target.GameObject ) return false;
		var other = pair.Body.Components.Get<ManualLink>( true );
		return other is not null && other.Body == pair.GameObject && other.SignalSource == source && other.SignalTarget == target
			&& other.SignalInputId == pair.SignalInputId && other.SignalOutputId == pair.SignalOutputId;
	}

	static string OutputKey( Component source, string output ) => source.Id.ToString() + ":" + output.ToLowerInvariant();
	static string Route( string output, Component target, string input ) => output + ":" + target.Id.ToString() + ":" + input.ToLowerInvariant();

	void CheckPair( ManualLink pair )
	{
		var source = pair.SignalSource;
		var target = pair.SignalTarget;
		if ( !Carrier( pair, source, target ) ) return;
		var input = pair.SignalInputId;
		var output = pair.SignalOutputId;
		if ( !SuperuserPipPolicy.Port( input ) || !SuperuserPipPolicy.Port( output ) )
		{
			if ( _policy.Active && (Owner( source.GameObject ) is not null || Owner( target.GameObject ) is not null) ) pair.GameObject.Destroy();
			return;
		}
		var key = OutputKey( source, output );
		var route = Route( key, target, input );
		// Component references and presence links have no SignalOutput list. Charge those here, and
		// charge ordinary signals when their live output (including its modifiers) is examined.
		if ( Denied( source, target, input, key, route, null, Same( output, ComponentPort ) ) )
		{
			pair.GameObject.Destroy();
			return;
		}
		_carriers[route] = pair;
	}

	bool Granted( string actor, string owner )
	{
		if ( _state is not null && _state.Settings.BuddiesOn && _state.Buddies.Allows( owner, actor, _state.Settings.BuddyShare, "tool" ) ) return true;
		if ( _host.Resolver is null || _host.FindPlayer( actor ) is null ) return false;
		return _host.Resolver.MayAct( actor, SuperuserPipPolicy.CrossOwner, owner ).IsAllowed
			|| (_state is not null && _host.Resolver.MayAct( actor, SuperuserPropProtectionState.Bypass, owner ).IsAllowed);
	}

	bool Denied( Component source, Component target, string input, string key, string route, SignalConnection wire, bool charge )
	{
		if ( Refuses( source, target, input ) ) return true;
		if ( !_policy.Active ) return false;
		var actor = Owner( source.GameObject );
		var owner = Owner( target.GameObject );
		if ( actor is null && owner is null ) return false;
		var granted = _policy.ProtectOwners && actor is not null && owner is not null && actor != owner && Granted( actor, owner );
		if ( !_policy.MayDrive( actor, owner, granted ) ) return true;
		if ( !charge ) return false;
		var nodes = wire is null ? null : wire.MidPips;
		if ( !_policy.StartWire( nodes is null ? 0 : nodes.Count ) ) return true;
		if ( nodes is not null )
		{
			foreach ( var entry in nodes )
			{
				var node = entry.Value;
				if ( node is null || !_policy.Node( node.Id, node.Position, node is DelayMidPip delay ? delay.Seconds : 0f ) ) return true;
			}
		}
		if ( !_policy.Admit( actor ?? owner, key, route ) ) return true;
		if ( actor is not null && owner is not null && actor != owner && _state is not null && _state.Settings.GuardToolgun && wire is not null )
			_state.Loans.Share( _state, source );
		return false;
	}

	// Welded and same-root wires have no ManualLink. Keep the original list: delayed MidPip deliveries check
	// membership in that exact list. Do not reset the output (its other destinations still have a held state).
	int CheckOutput( Component source, string name, int budget )
	{
		var output = TypeLibrary.GetPropertyValue( source, name ) as SignalOutput;
		if ( output is null || output.Connections is null )
		{
			_wire = -1;
			return budget;
		}
		var wires = output.Connections;
		if ( _wire < 0 || _wire >= wires.Count )
		{
			_kept.Clear();
			_wire = wires.Count - 1;
		}
		if ( _wire < 0 ) return budget;
		var key = OutputKey( source, name );
		bool changed = false;
		while ( budget > 0 && _wire >= 0 )
		{
			var index = _wire--;
			var wire = wires[index];
			budget--;
			if ( wire is null || !Live( wire.Target ) || !SuperuserPipPolicy.Port( wire.Input ) )
			{
				if ( !_policy.Active || Owner( source.GameObject ) is null ) continue;
				wires.RemoveAt( index );
				changed = true;
				continue;
			}
			var route = Route( key, wire.Target, wire.Input );
			// Distinguish an actual duplicate entry from the same route revisited on a moving page.
			// Do not release the retained wire or destroy its carrier when pruning just the duplicate.
			if ( _kept.ContainsKey( route ) )
			{
				var n = _kept[route];
				if ( n > index && n < wires.Count && wires[n] is not null && wires[n].Target == wire.Target && Same( wires[n].Input, wire.Input ) )
				{
					wires.RemoveAt( index );
					_kept[route] = n - 1;
					changed = true;
					continue;
				}
			}
			if ( !Denied( source, wire.Target, wire.Input, key, route, wire, true ) )
			{
				if ( _policy.Counted( route ) ) _kept[route] = index;
				continue;
			}
			var pair = _carriers.ContainsKey( route ) ? _carriers[route] : null;
			if ( Carrier( pair, source, wire.Target ) && Same( pair.SignalOutputId, name ) && Same( pair.SignalInputId, wire.Input ) )
			{
				pair.GameObject.Destroy();
				continue;
			}
			wires.RemoveAt( index );
			Release( wire.Target, wire.Input );
			changed = true;
		}
		if ( changed && source.Network.Active ) source.GameObject.Network.Refresh( source );
		return budget;
	}

	// Mirror the release edge of SignalSystem.SetConnectedInternal for latched inputs only. Sending a pulse
	// instead, or pushing zero through an inverter, could activate exactly the device being disconnected.
	static void Release( Component target, string input )
	{
		if ( target is PointLightEntity point )
		{
			if ( Same( input, "Toggle" ) ) point.ToggleSignal( false );
			if ( Same( input, "On" ) ) point.On = false;
		}
		if ( target is SpotLightEntity spot && Same( input, "On" ) && spot.On ) spot.On = false;
		if ( target is TVEntity tv && Same( input, "On" ) ) tv.On = false;
		if ( target is EmitterEntity emitter )
		{
			if ( Same( input, "ManualOn" ) ) emitter.ManualOn = false;
			if ( Same( input, "HoldInput" ) ) emitter.HoldSignal( false );
		}
		if ( target is MotorEntity motor && (Same( input, "Forward" ) || Same( input, "Reverse" )) ) motor.ForwardSignal( 0f );
		if ( target is ThrusterEntity thruster && (Same( input, "Activate" ) || Same( input, "Reverse" )) ) thruster.ActivateSignal( 0f );
		if ( target is LengthConstraintEntity hydraulic && Same( input, "Activate" ) ) hydraulic.ActivateSignal( new SignalEvent( 0f, false, false, true, null ) );
		if ( target is WheelEntity wheel )
		{
			if ( Same( input, "TurnLeft" ) || Same( input, "TurnRight" ) ) wheel.TurnLeftSignal( 0f );
			else if ( Same( input, "Forward" ) || Same( input, "Reverse" ) || Same( input, "Brake" ) ) wheel.ForwardSignal( 0f );
		}
	}

	void CheckDisplay( TVEntity tv )
	{
		if ( !Live( tv.Display ) ) return;
		var key = OutputKey( tv.Display, ComponentPort );
		var route = Route( key, tv, "Display" );
		if ( _carriers.ContainsKey( route ) && Carrier( _carriers[route], tv.Display, tv ) ) return;
		if ( !Denied( tv.Display, tv, "Display", key, route, null, true ) ) return;
		tv.Display = null;
		if ( tv.Network.Active ) tv.GameObject.Network.Refresh( tv );
	}

	void CheckCamera( CameraEntity camera )
	{
		if ( !camera.Tracking || camera.TrackingTarget == CameraTrackingTarget.Owner
			|| camera.TrackingTarget == CameraTrackingTarget.NearestNpc || !DenyTracking( camera, camera.ToString() ) ) return;
		if ( camera.TrackingTarget == CameraTrackingTarget.NearestPlayer ) camera.Tracking = false;
		else camera.TrackingTarget = CameraTrackingTarget.NearestNpc;
		if ( camera.Network.Active ) camera.GameObject.Network.Refresh( camera );
	}

	bool DenyTracking( Component device, string kind )
	{
		var owner = Owner( device.GameObject );
		return owner is not null && _state.Settings.Decide( "world.tracking", owner, "",
			new List<SBValue> { SBDataValue.Text( kind ) } ).Denied;
	}

	SBPropDecision LightDecision( string owner, Component device, string kind, bool active )
	{
		// A moving index may revisit a light on a later page. Replace the earlier observation, including
		// a device turned off or reassigned in the meantime. The count never includes this light itself.
		if ( _accepted.ContainsKey( device.Id ) )
		{
			var previous = _accepted[device.Id];
			_lights[previous] = _lights[previous] - 1;
			_accepted.Remove( device.Id );
		}
		var count = _lights.ContainsKey( owner ) ? _lights[owner] : 0;
		var decision = _state.Settings.Decide( "world.light", owner, "", new List<SBValue>
		{
			SBDataValue.Text( kind ), SBDataValue.Int( count ), SBDataValue.Bool( active )
		} );
		if ( active && !decision.Denied )
		{
			_lights[owner] = count + 1;
			_accepted[device.Id] = owner;
		}
		return decision;
	}

	void CheckLight( Component light )
	{
		var owner = Owner( light.GameObject );
		if ( owner is null ) return;
		if ( light is PointLightEntity point )
		{
			var decision = LightDecision( owner, light, light.ToString(), point.On );
			if ( decision.Maximum > 0 && !(point.Radius <= decision.Maximum) ) point.Radius = decision.Maximum;
			if ( decision.Denied && point.On ) point.On = false;
		}
		if ( light is SpotLightEntity spot )
		{
			var decision = LightDecision( owner, light, light.ToString(), spot.On );
			if ( decision.Maximum > 0 && !(spot.Radius <= decision.Maximum) ) spot.Radius = decision.Maximum;
			if ( decision.Denied && spot.On ) spot.On = false;
		}
	}

	// Breen dispatches even an object-typed node as Sandbox.Component. Narrow only behind the optional type
	// check, never in a declaration. WireNode.Unlink zeros the input, dirties visuals and invalidates
	// WireSystem's cached routes. Editing Links alone would leave the old circuit live.
	static void Unlink( Component node, string input )
	{
		if ( TypeLibrary.GetType( "WireNode" ) is null ) return;
		if ( node is WireNode wire ) wire.Unlink( input );
	}

	int CheckNode( GameObject go, Component native, int budget )
	{
		foreach ( var node in go.Components.GetAll<Component>( FindMode.Enabled | FindMode.InSelf ) )
		{
			if ( node.ToString() != "WireNode" ) continue;
			var device = TypeLibrary.GetPropertyValue( node, "Device" ) as Component;
			if ( !Live( device ) ) continue;
			var kind = device.ToString();
			if ( (kind == "WireSandboxAdapter") != (native is not null) ) continue;
			if ( _inputs ) budget = CheckLinks( node, device, native, budget );
			if ( _wire < 0 && native is null && (_lighting || _tracking) ) Configure( node, device, kind );
			return budget;
		}
		_wire = -1;
		return budget;
	}

	int CheckLinks( Component node, Component device, Component native, int budget )
	{
		var links = TypeLibrary.GetPropertyValue( node, "Links" ) as IReadOnlyList<object>;
		if ( links is null )
		{
			_wire = -1;
			return budget;
		}
		if ( _wire < 0 || _wire >= links.Count ) _wire = links.Count - 1;
		while ( budget > 0 && _wire >= 0 )
		{
			var link = links[_wire--];
			budget--;
			if ( link is null ) continue;
			var input = TypeLibrary.GetPropertyValue( link, "Input" ) as string;
			if ( string.IsNullOrEmpty( input ) ) continue;
			var port = native is null ? input : AdapterInput( native.ToString(), input );
			if ( port is null ) continue;
			var source = TypeLibrary.GetPropertyValue( link, "Source" ) as Component;
			if ( Refuses( source, native ?? device, port ) ) Unlink( node, input );
		}
		return budget;
	}

	// wirebridge.csx prefixes colliding labels with the component title from wiremeta.csx. Never translate a
	// Wirebox device's own ports (notably WireDetonator.Trigger); these aliases apply to the bridge only.
	public static string AdapterInput( string kind, string input )
	{
		if ( input.Contains( ' ' ) )
		{
			var prefix = BridgeTitle( kind ) + " ";
			if ( input.StartsWith( prefix ) ) input = input.Substring( prefix.Length );
		}
		// A root can contain several different devices. An unprefixed Motor.Toggle on the same root as
		// a point light must not be mistaken for the light's Trigger, even though their native IDs match.
		if ( kind == "PointLightEntity" || kind == "SpotLightEntity" )
		{
			if ( input == "On" ) return "On";
			if ( input == "Turn On" ) return "TurnOn";
			if ( input == "Turn Off" ) return "TurnOff";
			if ( input == (kind == "PointLightEntity" ? "Trigger" : "Toggle") ) return "Toggle";
			return null;
		}
		if ( kind == "EmitterEntity" )
		{
			if ( input == "Manual On" ) return "ManualOn";
			if ( input == "Toggle Input" ) return "ToggleInput";
			if ( input == "Hold Input" ) return "HoldInput";
			return null;
		}
		if ( kind == "WheelEntity" )
		{
			if ( input == "Turn Left" ) return "TurnLeft";
			if ( input == "Turn Right" ) return "TurnRight";
			return input == "Forward" || input == "Reverse" || input == "Brake" ? input : null;
		}
		if ( kind == "DynamiteEntity" ) return input == "Activate" ? input : null;
		if ( kind == "ThrusterEntity" ) return input == "Activate" || input == "Reverse" ? input : null;
		if ( kind == "MotorEntity" ) return input == "Forward" || input == "Reverse" || input == "Toggle" ? input : null;
		if ( kind == "HoverballEntity" ) return input == "Up" || input == "Down" || input == "Toggle" ? input : null;
		if ( kind == "LengthConstraintEntity" ) return input == "Push" || input == "Pull" || input == "Toggle" || input == "Activate" ? input : null;
		if ( kind == "Physgun" && input == "Extend" ) return "ExtendInput";
		if ( kind == "Physgun" && input == "Retract" ) return "RetractInput";
		if ( kind != "WeaponControls" && kind != "Physgun" && kind != "Toolgun" && !kind.EndsWith( "Weapon" ) ) return null;
		if ( input == "Shoot" ) return "ShootInput";
		if ( input == "Secondary" ) return "SecondaryInput";
		return null;
	}

	static string BridgeTitle( string kind )
	{
		switch ( kind )
		{
			case "PointLightEntity": return "Point Light";
			case "SpotLightEntity": return "Spotlight";
			case "MotorEntity": return "Motor Entity";
			case "LengthConstraintEntity": return "Length Constraint Entity";
			case "WheelEntity": return "Wheel Entity";
			case "HoverballEntity": return "Hoverball Entity";
			case "ThrusterEntity": return "Thruster Entity";
			case "DynamiteEntity": return "Dynamite";
			case "EmitterEntity": return "Emitter";
			case "WeaponControls": return "Weapon Controls";
			case "CameraWeapon": return "Camera";
			case "Colt1911Weapon": return "Heritage .45";
			case "CrowbarWeapon": return "Crowbar";
			case "FistsWeapon": return "Fists";
			case "M4a1Weapon": return "AR-4";
			case "Mp5Weapon": return "SG-5";
			case "Physgun": return "Physics Gun";
			case "RevolverWeapon": return "Ironwood .357";
			case "RpgWeapon": return "Ashford R-7";
			case "ShotgunWeapon": return "Spaghelli M4";
			case "SniperWeapon": return "M700";
			case "UspWeapon": return "UP-45";
		}
		return kind;
	}

	void Configure( Component node, Component device, string kind )
	{
		if ( kind == "WireRanger" || kind == "WireTargetFinder" )
		{
			if ( !_tracking || !DenyTracking( device, kind ) ) return;
			DisableTracking( node, device, kind );
			return;
		}
		if ( !_lighting || (kind != "WireLight" && kind != "WireLamp") ) return;
		var owner = Owner( device.GameObject );
		if ( owner is null ) return;
		// The rendered children are local, hidden and not networked. Count the synchronized device instead.
		var light = kind == "WireLight";
		var active = light
			? TypeLibrary.GetPropertyValue( device, "On" ) is float level && level > 0f
			: TypeLibrary.GetPropertyValue( device, "IsOn" ) is bool on && on;
		var decision = LightDecision( owner, device, kind, active );
		if ( decision.Maximum > 0 ) ClampRange( node, device, light, decision.Maximum );
		if ( active && decision.Denied )
		{
			if ( light ) TypeLibrary.SetProperty( device, "On", 0f );
			else TypeLibrary.SetProperty( device, "IsOn", false );
		}
	}

	static void DisableTracking( Component node, Component device, string kind )
	{
		if ( kind == "WireRanger" )
		{
			if ( TypeLibrary.GetPropertyValue( device, "IgnorePlayers" ) is bool ignore && !ignore ) TypeLibrary.SetProperty( device, "IgnorePlayers", true );
			return;
		}
		if ( TypeLibrary.GetPropertyValue( device, "Players" ) is bool players && players ) TypeLibrary.SetProperty( device, "Players", false );
		// Changing Players alone doesn't release a previously acquired target while Hold is high.
		var entity = PortValue( node, "Outputs", "Entity", "Entity" ) as GameObject;
		if ( entity.IsValid() && entity.Components.Get<Player>( true ) is not null
			&& PortValue( node, "Inputs", "Hold", "Number" ) is double held && held > 0 ) Unlink( node, "Hold" );
	}

	static void ClampRange( Component node, Component device, bool light, float cap )
	{
		var range = light ? "Radius" : "Distance";
		if ( TypeLibrary.GetPropertyValue( device, range ) is float value && !(value <= cap) ) TypeLibrary.SetProperty( device, range, cap );
		// The synchronized live input wins over the editable property in WireOnUpdate.
		var driven = light ? "RadiusInput" : "DistanceInput";
		if ( TypeLibrary.GetPropertyValue( device, driven ) is float reach && !(reach <= cap) )
		{
			Unlink( node, range );
			if ( TypeLibrary.GetPropertyValue( device, driven ) is float remaining && !(remaining <= cap) ) TypeLibrary.SetProperty( device, driven, cap );
		}
	}

	static object PortValue( Component node, string list, string name, string field )
	{
		var ports = TypeLibrary.GetPropertyValue( node, list ) as IReadOnlyList<object>;
		if ( ports is null ) return null;
		foreach ( var port in ports )
		{
			if ( TypeLibrary.GetPropertyValue( port, "Name" ) as string != name ) continue;
			var value = TypeLibrary.GetPropertyValue( port, "Value" );
			return value is null ? null : TypeLibrary.GetPropertyValue( value, field );
		}
		return null;
	}
}
