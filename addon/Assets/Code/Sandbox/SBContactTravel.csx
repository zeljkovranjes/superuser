/// <summary>Spatial moves share the game's standing hull and floor trace. Never transfer a vehicle or escape a hold.</summary>
public static class SBContactTravel
{
	public static bool Free( SuperuserSandboxAdapter adapter, Player body, Connection actor )
	{
		if ( !SBGameActions.Movable( body, actor ) ) return false;
		var actions = adapter.Actions;
		if ( actions is not null && (actions.Find( body, "freeze" ) is not null || actions.Find( body, "jail" ) is not null) ) return false;
		var pawn = adapter.Contacts is null ? null : adapter.Contacts.Find( actor );
		return pawn is null || pawn.Body != body || pawn.FrozenUntil <= RealTime.Now;
	}

	public static bool Travel( SuperuserSandboxAdapter adapter, Connection actor, string point )
	{
		if ( !SuperuserHost.IsHostMachine() || adapter.Scene.IsLoading || actor is null || actor.IsDedicatedServer || Connection.Find( actor.Id ) != actor || SBGeometry.Single( point ) is null ) return false;
		var body = Player.FindForConnection( actor );
		if ( !Free( adapter, body, actor ) || body.Scene != adapter.Scene ) return false;
		return SBGameTravel.Move( adapter, actor, body, null, "contact", point, null, null ).Outcome == "success";
	}

	public static void Spawn( SuperuserSandboxAdapter adapter, Connection actor )
	{
		var count = 0;
		foreach ( var spawn in SpawnPoint.GetAllByPriority( adapter.Scene ) )
		{
			var at = spawn.WorldPosition;
			if ( adapter.ScriptTravel( actor, SBGeometry.Point( at.x, at.y, at.z ) ) || ++count >= 32 ) return;
		}
		if ( count == 0 ) adapter.ScriptTravel( actor, "0,0,0" );
	}

	// For a convex corner or a concave footprint, the nearest segment need not offer a clear exit.
	// Try near edges first, then the outside of the footprint bounds. No arbitrary fallback destination.
	public static void Push( SuperuserSandboxAdapter adapter, Connection actor, Player body, string shape )
	{
		var volume = SBGeometry.Decode( shape );
		if ( volume is null || volume.Kind == "points" || !Free( adapter, body, actor ) ) return;
		var at = body.WorldPosition;
		var scale = body.GameObject.WorldScale;
		var radiusXY = body.Controller.BodyRadius * MathF.Max( MathF.Abs( scale.x ), MathF.Abs( scale.y ) );
		var margin = 8f + radiusXY * 1.415f;
		var clearance = new SBContactVolume( shape );
		var low = new Vector3( (float)volume.X( 0 ), (float)volume.Y( 0 ), at.z );
		var high = low;
		var choices = new List<Vector3>();
		if ( volume.Kind == "sphere" )
		{
			var delta = at - low;
			var radius = (float)volume.Radius + margin;
			if ( delta.Length > 0.1f ) choices.Add( low + delta.Normal * radius );
			for ( var i = 0; i < 8; i++ ) choices.Add( low + Rotation.FromYaw( i * 45f ).Forward * radius );
		}
		else
		{
			for ( var i = 0; i < volume.Count; i++ )
			{
				var a = new Vector3( (float)volume.X( i ), (float)volume.Y( i ), at.z );
				low = new Vector3( MathF.Min( low.x, a.x ), MathF.Min( low.y, a.y ), at.z );
				high = new Vector3( MathF.Max( high.x, a.x ), MathF.Max( high.y, a.y ), at.z );
				if ( volume.Kind != "prism" ) continue;
				var j = (i + 1) % volume.Count;
				var edge = new Vector3( (float)volume.X( j ), (float)volume.Y( j ), at.z ) - a;
				var nearest = a + edge * Math.Clamp( (at - a).Dot( edge ) / edge.LengthSquared, 0f, 1f );
				var normal = new Vector3( -edge.y, edge.x, 0f ).Normal * margin;
				choices.Add( nearest + normal );
				choices.Add( nearest - normal );
			}
			choices.Add( new Vector3( low.x - margin, at.y, at.z ) );
			choices.Add( new Vector3( high.x + margin, at.y, at.z ) );
			choices.Add( new Vector3( at.x, low.y - margin, at.z ) );
			choices.Add( new Vector3( at.x, high.y + margin, at.z ) );
		}
		choices.Sort( ( a, b ) => a.Distance( at ).CompareTo( b.Distance( at ) ) );
		var attempts = 0;
		foreach ( var choice in choices )
		{
			var half = new Vector3( radiusXY, radiusXY, 0f );
			if ( clearance.Touches( new BBox( choice - half + Vector3.Down * 1024f, choice + half + Vector3.Up * 1024f ) ) ) continue;
			var point = SBGeometry.Point( choice.x, choice.y, choice.z );
			if ( point == "" ) continue;
			if ( adapter.ScriptTravel( actor, point ) || ++attempts >= 12 ) break;
		}
	}
}
