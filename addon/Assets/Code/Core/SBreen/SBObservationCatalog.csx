/// <summary>Optional host observations. An absent provider emits nothing and returns empty fields or zero results.</summary>
public static class SBObservationCatalog
{
	// Scale is not a coordinate. Hundredth-unit point quantization distorts small models.
	public static string Scale( double x, double y, double z )
	{
		if ( !double.IsFinite( x ) || !double.IsFinite( y ) || !double.IsFinite( z ) || Math.Abs( x ) > 1024 || Math.Abs( y ) > 1024 || Math.Abs( z ) > 1024 ) return "";
		return SuperuserArgumentParser.Format( x ) + "," + SuperuserArgumentParser.Format( y ) + "," + SuperuserArgumentParser.Format( z );
	}

	public static void Load()
	{
		SBCatalog.Add( "observe.read", "target:player field:string", "string", "any", "Visible body: body (opaque comparison key), maxHealth (living player), position, rotation (body, not eyes), appearance (local model), scale, scaleRaw, clothing (up to 16 semicolon-separated local garment models, 1024 characters), outfit (body and every mesh on its skeleton with mesh groups, skin and tint, for preview.avatar), facing (yaw of the drawn body, which can lag behind the eyes), graph (animation graph) and animation (its current values, for preview.animate), weapon (combat key), weaponModel, weaponPosition, weaponRotation, weaponScale, weaponScaleRaw, weaponRelative (hold-bone prefab rather than world), weaponVisual (text.pack of position and rotation on a bone, skin, raw scale, path, tint and bone name), weaponHold, tool, held (entity key), beam, pulling, beamStart (muzzle), contact (world grip). Raw scales use decimal x,y,z without point rounding, absolute components up to 1024. Unknown: empty." );
		SBCatalog.Add( "observe.entity", "item:string field:string", "string", "any", "Live visible object by observation or combat key: name, owner, player, prop, model, position, rotation, scale, scaleRaw, velocity, mins, maxs (world bounds), modelPosition, modelRotation, modelScale, modelScaleRaw, thrown, visual (text.pack of model position, rotation, skin, raw scale, path, tint and the server.clock time observe.scan last saw it move). Empty if missing, hidden or expired." );
		SBCatalog.Add( "observe.scan", "radius:number limit:int", "int", "any", "Loose bodies within up to 4096 units of any player that moved, appeared or are gone since the last call, or were not reported for 5 seconds. Moving ones first, up to 128. Read keys with observe.at; one that is gone has no observe.entity visual. Zero on missing provider or scan limit." );
		SBCatalog.Add( "observe.near", "point:string radius:number", "int", "any", "Snapshot up to 32 visible dynamic non-player props inside a host physics query up to 2048 units. Use observe.at. Zero on missing provider or scan limit." );
		SBCatalog.Add( "observe.at", "index:int", "string", "any", "Object key at a zero-based index in the last nearby snapshot, or empty." );
		SBCatalog.Event( "observe.hurt", "victim:player source:string amount:number", "Post-acceptance player damage. Source is the credited player ID or empty. combat.hit and combat.tag refer to the same request; amount is the accepted damage. Cannot veto." );
		SBCatalog.Event( "observe.spawn", "who:player count:int", "Post-spawn count of visible creations, up to 512. No command authority." );
		SBCatalog.Event( "observe.tool", "who:player tool:string", "Completed tool action with the observed tool label, not an inferred aim ray." );
		SBCatalog.Event( "observe.grab", "who:player item:string mode:string", "A non-vetoed hand, hold or action request after dispatch, or a hand drop or throw. A request alone does not establish continued possession." );
		SBCatalog.Event( "observe.projectile", "who:player item:string", "Observed live projectile with a known player instigator. Repeated samples, up to 10 Hz. Not a launch or impact claim." );
		SBCatalog.Event( "observe.push", "who:player item:string", "A game adapter reported a player pushing this object. No velocity-based inference." );
		SBCatalog.Event( "observe.trace", "who:player start:string end:string kind:string", "Game adapter reports a resolved trace: miss, head, body, limb, kill, tool or impact. Not generated from attack intent, absent damage or a host retrace." );
		SBCatalog.Add( "observe.detail", "field:string", "string", "any", "Inside observe.trace only: game-reported eye, angles, damage, mins and maxs (target world bounds), shot (opaque volley key), weapon (combat key), bone (model label), pelletIndex (zero-based). Unavailable data is empty, never inferred from adjacent rays." );
	}
}
