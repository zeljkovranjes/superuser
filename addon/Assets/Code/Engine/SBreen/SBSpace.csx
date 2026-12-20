/// <summary>Scene reads only. No game object, network owner, trace result or caller authority crosses into the VM.</summary>
public static class SBSpace
{
	const float Reach = 65536f;

	public static SBValue Call( SBInstance instance, string name, List<SBValue> args, GameObject subject )
	{
		var player = name == "space.position" || name == "space.aim";
		var target = name == "space.target" || name == "space.model" || name == "space.owner";
		if ( !player && !target && name != "space.trace" ) return SBSpaceValues.Call( name, args );
		if ( !SuperuserHost.IsHostMachine() ) return Text( "" );
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || host.State != instance.State || host.Scene.IsLoading ) return Text( "" );
		var adapter = host.Adapter;
		if ( target ) return Text( Subject( instance, name, adapter, subject ) );
		if ( player ) return Text( PlayerPoint( instance, name, args[0], adapter ) );

		var start = SBGeometry.Single( args[0].Text );
		var end = SBGeometry.Single( args[1].Text );
		if ( start is null || end is null ) return Text( "" );
		var from = Vector( start );
		var to = Vector( end );
		var length = from.Distance( to );
		if ( length <= 0f || length > Reach ) return Text( "" );
		return Text( Trace( instance, host.Scene, adapter, from, to, null ) );
	}

	static SBValue Text( string value ) => new SBValue( "string", value );
	static Vector3 Vector( SBGeometry point ) => new Vector3( (float)point.X( 0 ), (float)point.Y( 0 ), (float)point.Z( 0 ) );
	static string Point( Vector3 position ) => SBGeometry.Point( position.x, position.y, position.z );

	static bool Hidden( SBInstance instance, string id )
	{
		var state = instance.State;
		if ( !state.Vanish.IsVanished( id ) ) return false;
		var actor = SuperuserHostState.PlayerId( instance.Caller );
		return actor is null || !state.Vanish.MayFind( state, actor );
	}

	static bool Concealed( SBInstance instance, SuperuserGameAdapter adapter, GameObject item )
	{
		if ( instance.State.Vanish.Count == 0 || item is null || adapter is null ) return false;
		return Hidden( instance, SuperuserHostState.PlayerId( adapter.PlayerOf( item ) ) );
	}

	static string PlayerPoint( SBInstance instance, string name, SBValue player, SuperuserGameAdapter adapter )
	{
		if ( player.Kind != "player" || !SuperuserSteamId.IsValid( player.Text ) ) throw new Exception( "Player handle required." );
		if ( adapter is null || Hidden( instance, player.Text ) ) return "";
		var connection = instance.State.FindPlayer( player.Text );
		var body = connection is null ? null : adapter.Body( connection );
		if ( body is null || !body.IsValid() || body.IsDestroyed ) return "";
		if ( name == "space.position" ) return Point( body.WorldPosition );
		var controller = body.Components.Get<PlayerController>( FindMode.EnabledInSelfAndDescendants );
		if ( controller is null || !controller.IsValid() ) return "";
		var eye = controller.EyePosition;
		var end = eye + controller.EyeAngles.ToRotation().Forward * Reach;
		if ( !eye.IsFinite || !end.IsFinite ) return "";
		return Trace( instance, body.Scene, adapter, eye, end, body );
	}

	static string Trace( SBInstance instance, Scene scene, SuperuserGameAdapter adapter, Vector3 from, Vector3 to, GameObject ignore )
	{
		var ray = scene.Trace.Ray( from, to ).WithoutTags( "trigger" );
		if ( ignore is not null ) ray = ray.IgnoreGameObjectHierarchy( ignore );
		var hit = ray.Run();
		if ( !hit.Hit || hit.StartedSolid || Concealed( instance, adapter, hit.GameObject ) ) return "";
		return Point( hit.EndPosition );
	}

	// A pre-spawn transform is a supplied location, not an estimate from the player's gaze. An absent
	// subject on every other event stays absent. Scripts must opt in to space.aim(player) themselves.
	static string Subject( SBInstance instance, string name, SuperuserGameAdapter adapter, GameObject subject )
	{
		if ( subject is null )
		{
			if ( name == "space.target" ) return instance.EventPoint;
			if ( name == "space.model" ) return SBSpaceValues.Asset( instance.EventAsset );
			return "";
		}
		if ( !subject.IsValid() || subject.IsDestroyed || Concealed( instance, adapter, subject ) ) return "";
		if ( name == "space.target" ) return Point( subject.WorldPosition );
		if ( name == "space.model" )
		{
			var renderer = subject.Components.GetInAncestorsOrSelf<ModelRenderer>();
			return renderer is null || renderer.Model is null ? "" : SBSpaceValues.Asset( renderer.Model.ResourcePath );
		}
		// The game resolves actual claims and player bodies. A simulator with temporary physics authority is not an owner.
		var owner = adapter is null ? null : SuperuserHostState.PlayerId( adapter.ScriptOwner( subject ) );
		return owner is null || Hidden( instance, owner ) ? "" : owner;
	}
}
