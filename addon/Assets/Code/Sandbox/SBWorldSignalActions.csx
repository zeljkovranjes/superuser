/// <summary>Invoked after a successful command only. An observed key is never proof of authority.</summary>
public static class SBWorldSignalActions
{
	static SuperuserCommandResult Denied() => SuperuserCommandResult.Refused( "denied", "The player or object is protected, unavailable or not owned by that player." );

	public static SuperuserCommandResult Execute( SBWorldSignalSandbox view, string name, List<SBValue> args, Connection caller, string permission )
	{
		var state = view.Script.State;
		var actor = view.Id( caller );
		var target = view.Who( args[0] );
		var id = view.Id( target );
		if ( actor == "" || id == "" || target == caller || state.Vanish.IsVanished( actor ) || state.Vanish.IsVanished( id )
			|| SBGameActions.Protected( view.Adapter, state, target ) || !SBDataValue.LocalPermission( view.Script.Program, permission ) ) return Denied();
		var native = name.StartsWith( "scene." ) ? SuperuserPermissions.ScriptProps : "admin.players.freeze";
		var ranks = state.Resolver;
		if ( ranks.Immunity( actor ) <= ranks.TargetImmunity( id ) || !ranks.MayAct( actor, permission, id ).IsAllowed
			|| !ranks.MayAct( actor, native, id ).IsAllowed || !ranks.MayAct( actor, SuperuserPermissions.ModulesManage, id ).IsAllowed ) return Denied();
		var subject = args.Count > 1 ? view.Objects.Resolve( args[1].Text ) : null;
		SuperuserCommandResult result;
		if ( name == "combat.remove" ) result = Remove( target, subject );
		else if ( name == "vehicle.stop" )
		{
			if ( !state.Has( actor, SuperuserPermissions.SettingsEdit ) ) return Denied();
			result = SBWorldSignalDrive.Begin( view, target );
		}
		else result = ObjectAction( view, target, subject, name, args );
		if ( result.Outcome == "success" ) state.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, actor, caller.DisplayName, name,
			"[sBreen: " + view.Script.Program.Id + "] " + result.Message, new List<string> { id }, "success", "" );
		return result;
	}

	static SuperuserCommandResult Remove( Connection target, GameObject go )
	{
		var player = Player.FindForConnection( target );
		if ( go is null || player is null || !player.IsValid() || player.Network.Owner != target ) return Denied();
		var inventory = player.GetComponent<PlayerInventory>();
		var gun = go.GetComponent<BaseCombatWeapon>( true );
		if ( gun is null || inventory is null || gun.Inventory != inventory || gun.GameObject != go || gun.Network.Owner != target ) return Denied();
		var label = SBWorldSignalSandbox.Label( go.Name );
		inventory.Remove( gun );
		if ( gun.IsValid() && !go.IsDestroyed && gun.Inventory == inventory ) return SuperuserCommandResult.Refused( "conflict", "The inventory refused removal." );
		return SuperuserCommandResult.Success( "Removed weapon: " + label );
	}

	static SuperuserCommandResult ObjectAction( SBWorldSignalSandbox view, Connection target, GameObject go, string name, List<SBValue> args )
	{
		if ( go is null || !go.IsRoot || !go.Network.Active || !go.Tags.Has( "removable" ) || !SuperuserPropProtectionProps.Trackable( go )
			|| go.Components.Get<Ownable>( FindMode.EverythingInSelf )?.Owner != target || go.Tags.Has( "superuser_jail" ) ) return Denied();
		var all = FindMode.EverythingInSelfAndDescendants;
		if ( go.Components.Get<Player>( all ) is not null || go.Components.Get<PlayerController>( all ) is not null || go.Components.Get<PlayerData>( all ) is not null
			|| go.Components.Get<MapInstance>( all ) is not null || go.Components.Get<MapObjectComponent>( all ) is not null || go.Components.Get<DrivenProp>( all ) is not null
			|| go.Components.Get<FourWheelVehicle>( all ) is not null || go.Components.Get<BaseCombatWeapon>( all ) is not null || go.Components.Get<Sandbox.Npcs.BaseNpc>( all ) is not null ) return Denied();
		var n = 0;
		foreach ( var claim in go.Components.GetAll<Ownable>( all ) ) if ( ++n > 64 || claim.Owner != target ) return Denied();
		var label = SBWorldSignalSandbox.Label( go.Name );
		if ( name == "scene.removeVisual" )
		{
			var component = view.Objects.Visual( go, SBWorldSignalSandbox.Index( args[2] ) );
			if ( component is null || component.GameObject.Root != go || view.Adapter.ScriptOwner( component.GameObject ) != target ) return Denied();
			component.Destroy();
			go.Network.Refresh();
			return SuperuserCommandResult.Success( "Removed visual component from " + label );
		}
		if ( name == "scene.collision" )
		{
			var rigid = go.Components.Get<Rigidbody>();
			if ( rigid is null || !rigid.Active || go.Tags.Has( "constraint" ) || go.Components.Get<BaseChair>( all ) is not null ) return Denied();
			if ( args[2].Text != "true" )
			{
				if ( Player.IsHeld( go ) || go.Components.Get<ModelPhysics>( all ) is not null ) return Denied();
				foreach ( var child in go.Children ) if ( child.Components.Get<PhysicsFilter>() is null ) return Denied();
			}
			return view.Adapter.ScriptCollision( view.Script.Program.Id, go, args[2].Text == "true" ? "on" : args.Count > 3 ? args[3].Text : "2" );
		}
		if ( go.Children.Count != 0 || Player.IsHeld( go ) ) return Denied();
		if ( name == "scene.remove" )
		{
			go.Destroy();
			return SuperuserCommandResult.Success( "Removed object: " + label );
		}
		if ( name != "scene.velocity" || !SuperuserPropProtectionProps.PhysicalProp( go ) ) return Denied();
		var body = go.Components.Get<Rigidbody>();
		var point = SBGeometry.Single( args[2].Text );
		if ( point is null || body is null || !body.Active || !body.MotionEnabled || body.Joints.Any() || body.IsProxy ) return Denied();
		var next = SBWorldSignalScene.Vector( point );
		var velocity = body.Velocity;
		if ( next != Vector3.Zero && (!velocity.IsFinite || next.Length >= velocity.Length || next.Normal.Dot( velocity.Normal ) < 0.99999f) ) return Denied();
		body.Velocity = next == Vector3.Zero ? Vector3.Zero : velocity.Normal * next.Length;
		return SuperuserCommandResult.Success( "Reduced body velocity: " + label );
	}
}
