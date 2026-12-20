/// <summary>Inventory membership and transient weapon state. Installed definitions come from the stat provider.</summary>
public static class SBWorldSignalCombat
{
	public static SBValue Call( SBWorldSignalSandbox view, string name, List<SBValue> args )
	{
		var objects = view.Objects;
		switch ( name )
		{
			case "combat.read":
				var go = objects.Resolve( args[0].Text );
				var gun = go is null ? null : go.GetComponent<BaseCombatWeapon>( true );
				return SBDataValue.Text( gun is null || !gun.IsValid() || view.Hidden( gun.Network.Owner ) ? "" : Weapon( view, gun, args[1].Text ) );
			case "combat.catalog":
				if ( !view.Script.IsCommand || view.Script.Caller is null ) throw new Exception( "Catalog access needs a caller." );
				return SBDataValue.Text( Catalog( view, args[0].Text, args[1].Text ) );
			case "combat.hit": return SBDataValue.Text( view.Hub?.HitField( view, args[0].Text ) ?? "" );
			case "combat.tag": return SBDataValue.Bool( view.Hub is not null && view.Hub.Tag( view, args[0].Text ) );
		}
		var player = view.Pawn( args[0] );
		var inventory = player is null ? null : player.GetComponent<PlayerInventory>();
		if ( name == "combat.inventory" ) return SBDataValue.Int( objects.Inventory( inventory ) );
		var active = inventory is null ? null : inventory.ActiveWeapon;
		if ( active is null || !active.IsValid() || !objects.Visible( active.GameObject ) ) return SBDataValue.Text( "" );
		if ( name == "combat.active" ) return SBDataValue.Text( objects.Observe( active.GameObject ) );
		if ( name == "combat.model" ) return SBDataValue.Text( Model( view, active.GameObject, active, args[1].Text ) );
		throw new Exception( "Unknown combat query." );
	}

	static string Catalog( SBWorldSignalSandbox view, string id, string field )
	{
		var provider = view.Adapter.ScriptWeapons() as SBGameWeapons;
		if ( provider is null || id.Length > 512 ) return "";
		if ( !provider.Ready( null, false ) )
		{
			Superuser.Refuse( "cancelled", "The weapon catalog is loading. Try again shortly." );
			return "";
		}
		if ( !provider.Installed( id ) ) return "";
		if ( field == "icon" ) return SBWorldSignalSandbox.Asset( provider.EntityPath( id ) );
		var mount = provider.RequiredMount( id ) ?? "";
		if ( mount == "" && id.StartsWith( "mount://" ) )
		{
			var slash = id.IndexOf( '/', 8 );
			if ( slash > 8 ) mount = id.Substring( 8, slash - 8 );
		}
		if ( mount == "" ) return "";
		if ( field == "mount" ) return SBWorldSignalSandbox.Label( mount );
		if ( field == "mountTitle" ) return SBWorldSignalSandbox.Label( Sandbox.Mounting.Directory.Get( mount )?.Title ?? mount );
		return "";
	}

	static string Weapon( SBWorldSignalSandbox view, BaseCombatWeapon gun, string field )
	{
		switch ( field )
		{
			case "id":
				var provider = view.Adapter.ScriptWeapons() as SBGameWeapons;
				var id = provider is null ? "" : provider.Identity( gun );
				return id.StartsWith( "class:" ) ? "class:" + SBWorldSignalSandbox.Label( id.Substring( 6 ) ) : SBWorldSignalSandbox.Asset( id );
			case "path": return SBWorldSignalSandbox.Asset( SBGameExports.Path( gun.GameObject ) );
			case "name": return SBWorldSignalSandbox.Label( gun.GameObject.Name );
			case "owner": return view.Id( gun.Network.Owner );
			case "origin": return SBWorldSignalSandbox.Point( gun.AimRay.Position );
			case "direction": return SBWorldSignalSandbox.Point( gun.AimRay.Forward );
			case "end": return ShotEnd( view, gun );
			case "aiming": return SBWorldSignalSandbox.Bool( view.Aiming( gun ) );
			case "scoped": return SBWorldSignalSandbox.Bool( gun is SniperWeapon sniper && sniper.IsScoped );
			case "usesAmmo": return SBWorldSignalSandbox.Bool( gun.UsesAmmo );
			case "usesClip1": return SBWorldSignalSandbox.Bool( gun.UsesPrimaryClip );
			case "usesClip2": return SBWorldSignalSandbox.Bool( gun.UsesSecondaryClip );
			case "clip1": return SBWorldSignalSandbox.Number( gun.Clip1 );
			case "clip2": return SBWorldSignalSandbox.Number( gun.Clip2 );
			case "ammo1": return gun.PrimaryAmmoType is null ? "" : SBWorldSignalSandbox.Number( gun.Ammo1 );
			case "ammo2": return gun.SecondaryAmmoType is null ? "" : SBWorldSignalSandbox.Number( gun.Ammo2 );
			case "max1": return SBWorldSignalSandbox.Number( gun.ClipMaxSize );
			case "max2": return SBWorldSignalSandbox.Number( gun.SecondaryClipSize );
			case "reloading": return SBWorldSignalSandbox.Bool( gun.IsReloading );
			case "delay": return SBWorldSignalSandbox.Number( gun.PrimaryDelay );
			case "secondaryDelay": return SBWorldSignalSandbox.Number( gun.SecondaryDelay );
			case "range": return SBWorldSignalSandbox.Number( gun.Ballistics.Range );
			case "radius": return SBWorldSignalSandbox.Number( gun.Ballistics.Radius );
			case "pellets": return SBWorldSignalSandbox.Number( gun.Ballistics.Pellets );
			case "damage": return SBWorldSignalSandbox.Number( gun.Ballistics.Damage );
			case "spreadBase": return SBWorldSignalSandbox.Point( new Vector3( gun.Ballistics.SpreadBase.x, gun.Ballistics.SpreadBase.y, 0f ) );
			case "spreadGrowth": return SBWorldSignalSandbox.Point( new Vector3( gun.Ballistics.SpreadGrowth.x, gun.Ballistics.SpreadGrowth.y, 0f ) );
			case "spreadScale": return SBWorldSignalSandbox.Number( gun.SpreadScale );
		}
		return SBObservationSandbox.Weapon( view, gun, field );
	}

	static string ShotEnd( SBWorldSignalSandbox view, BaseCombatWeapon weapon )
	{
		var aim = weapon.AimRay;
		var config = weapon.Ballistics;
		var far = aim.Position + aim.Forward * config.Range;
		if ( !aim.Position.IsFinite || !far.IsFinite || !(config.Range > 0 && config.Range <= 65536) || !(config.Radius >= 0 && config.Radius <= 256) || !view.Scan() ) return "";
		var trace = weapon.Scene.Trace.Ray( aim.Position, far );
		if ( weapon is BaseBulletWeapon gun ) trace = trace.IgnoreGameObjectHierarchy( gun.AimIgnoreRoot ).WithCollisionRules( "bullet" ).WithoutTags( "playercontroller", "trigger", "playerclip" );
		else trace = trace.IgnoreGameObjectHierarchy( weapon.GameObject.Root );
		var hit = trace.Radius( config.Radius ).UseHitboxes().Run();
		if ( hit.GameObject is not null && !view.Objects.Visible( hit.GameObject ) ) return "";
		return SBWorldSignalSandbox.Point( hit.EndPosition );
	}

	static string Source( string path )
	{
		if ( path == "" || path.StartsWith( "mount://" ) ) return path;
		var package = Cloud.ResolvePrimaryAsset( path );
		if ( package is null ) return path;
		var ident = SBWorldSignalSandbox.Label( package.FullIdent );
		return package.WorkshopId == 0 ? ident : "Workshop " + package.WorkshopId + " / " + ident;
	}

	public static string Model( SBWorldSignalSandbox view, GameObject go, BaseCombatWeapon gun, string field )
	{
		var relative = gun is not null && (gun.WorldModel is null || !gun.WorldModel.IsValid());
		var source = gun is null ? go : relative ? gun.WorldModelPrefab : gun.WorldModel;
		if ( field == "hold" ) return SBWorldSignalSandbox.Label( gun?.HoldType );
		if ( field == "fallback" ) return SBWorldSignalSandbox.Label( gun?.HoldFallback );
		if ( field == "relative" ) return SBWorldSignalSandbox.Bool( relative );
		if ( source is null || !source.IsValid() ) return "";
		var prop = gun is null ? source.Components.Get<Prop>() : null;
		var renderer = source.Components.Get<ModelRenderer>( prop is null ? FindMode.EverythingInSelfAndDescendants : FindMode.EverythingInSelf );
		if ( renderer is not null && !relative && !view.Objects.Visible( renderer.GameObject ) ) return "";
		var model = renderer is null ? prop?.Model : renderer.Model;
		if ( gun is not null && (model is null || model.IsError) ) return "";
		var mesh = renderer is null ? source.WorldTransform : renderer.WorldTransform;
		if ( relative )
		{
			var basis = source.WorldTransform;
			mesh = new Transform( SuperuserReplayProps.LocalPoint( basis, mesh.Position ), basis.Rotation.Inverse * mesh.Rotation, SuperuserReplayProps.Divide( mesh.Scale, basis.Scale ) );
		}
		if ( field == "position" ) return SBWorldSignalSandbox.Point( mesh.Position );
		if ( field == "scale" ) return SBWorldSignalSandbox.Point( mesh.Scale );
		if ( field == "scaleRaw" ) return SBObservation.Scale( mesh.Scale );
		if ( field == "rotation" ) return SBWorldSignalScene.Angle( mesh.Rotation );
		var path = SBWorldSignalSandbox.Asset( model?.ResourcePath ?? model?.Name );
		if ( field == "path" ) return path;
		var body = source.Components.Get<Rigidbody>();
		var mounted = body is not null && body.Components.Get<MountMetadata>() is not null && (model is null || model.IsError);
		if ( field == "source" )
		{
			if ( mounted && !path.StartsWith( "mount://" ) ) return view.MountTitle( body );
			var package = Source( path );
			if ( gun is not null || package != path || path.StartsWith( "mount://" ) ) return package;
			var prefab = SBWorldSignalSandbox.Asset( SBGameExports.Path( go.Root ) );
			var origin = Source( prefab );
			return origin != prefab || origin.StartsWith( "mount://" ) || path == "" ? origin : path;
		}
		if ( field != "mins" && field != "maxs" ) return "";
		var box = mounted ? view.MountBounds( body ) : model is null || model.IsError ? go.GetLocalBounds() : gun is null ? model.Bounds : model.RenderBounds;
		return SBWorldSignalSandbox.Point( field == "mins" ? box.Mins : box.Maxs );
	}
}
