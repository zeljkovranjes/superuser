/// <summary>Optional game-supplied trace details. Host code only: no RPC, arbitrary event names, player IDs or writable scene handles.</summary>
public sealed class SBObservation
{
	public Vector3? Eye;
	public Vector3? Angles;
	public Vector3? Mins;
	public Vector3? Maxs;
	public float? Damage;
	// A game that resolves pellets separately may identify the volley and this ray within it.
	public Guid Shot;
	public int PelletIndex = -1;
	public GameObject Weapon;
	public string Bone;

	public string Detail( string field )
	{
		if ( field == "damage" ) return Damage.HasValue && float.IsFinite( Damage.Value ) ? SuperuserArgumentParser.Format( Damage.Value ) : "";
		if ( field == "bone" ) return SBDataValue.Label( Bone ?? "" ).Text;
		if ( field == "pelletIndex" ) return PelletIndex < 0 ? "" : SuperuserArgumentParser.Whole( PelletIndex );
		if ( field == "eye" && Eye.HasValue ) return SBMotion.Encode( Eye.Value );
		if ( field == "angles" && Angles.HasValue ) return SBMotion.Encode( Angles.Value );
		if ( field == "mins" && Mins.HasValue ) return SBMotion.Encode( Mins.Value );
		if ( field == "maxs" && Maxs.HasValue ) return SBMotion.Encode( Maxs.Value );
		return "";
	}

	static SuperuserHost Source( SuperuserGameAdapter adapter, GameObject subject )
	{
		if ( !SuperuserHost.IsHostMachine() || adapter is null || !adapter.IsValid() || adapter.Scene != Game.ActiveScene || adapter.Scene.IsLoading ) return null;
		var host = SuperuserHost.Find( adapter.Scene );
		if ( host is null || host.Adapter != adapter || host.State is null || host.State.IsMigrated || !host.State.IsReady ) return null;
		if ( subject is null ) return host;
		if ( !Visible( host, subject ) ) return null;
		return host;
	}

	static bool Visible( SuperuserHost host, GameObject go )
	{
		if ( go is null || !go.IsValid() || go.IsDestroyed || go.Scene != host.Scene ) return false;
		if ( ((go.Flags | go.Root.Flags) & GameObjectFlags.Hidden) != (GameObjectFlags)0 ) return false;
		var hidden = host.State.Vanish;
		if ( hidden.Count == 0 ) return true;
		if ( host.Adapter is null ) return false;
		return !hidden.IsVanished( SuperuserHostState.PlayerId( host.Adapter.PlayerOf( go ) ) )
			&& !hidden.IsVanished( SuperuserHostState.PlayerId( host.Adapter.ScriptOwner( go ) ) )
			&& !hidden.IsVanished( SuperuserHostState.PlayerId( go.Network.Owner ) )
			&& (!go.Network.Active || !hidden.IsVanished( SuperuserHostState.PlayerId( Connection.Find( go.Network.CreatorId ) ) ));
	}

	/// <summary>Publish a resolved trace, passing the actual struck object for hits. The adapter must not substitute an aim ray for a shot.</summary>
	public void Trace( SuperuserGameAdapter adapter, Connection actor, GameObject subject, Vector3 start, Vector3 end, string kind )
	{
		if ( actor is null || kind != "miss" && kind != "head" && kind != "body" && kind != "limb" && kind != "kill" && kind != "tool" && kind != "impact" ) return;
		if ( subject is null && kind != "miss" && kind != "tool" ) return;
		var host = Source( adapter, subject );
		if ( host is null || Weapon is not null && !Visible( host, Weapon ) ) return;
		var from = SBMotion.Encode( start );
		var to = SBMotion.Encode( end );
		if ( from == "" || to == "" ) return;
		foreach ( var module in host.State.Modules.Scripts.Active ) module.World?.Trace( actor, this, from, to, kind );
	}

	public static void Push( SuperuserGameAdapter adapter, Connection actor, GameObject item )
	{
		if ( actor is null || item is null ) return;
		var host = Source( adapter, item );
		if ( host is null ) return;
		foreach ( var module in host.State.Modules.Scripts.Active ) module.World?.Push( actor, item );
	}

	public static string Scale( Vector3 value ) => SBObservationCatalog.Scale( value.x, value.y, value.z );

	public static string ModelPath( Model model )
	{
		if ( model is null || !model.IsValid() || model.IsError ) return "";
		var path = SBSpaceValues.Asset( model.ResourcePath );
		return path.EndsWith( ".vmdl" ) ? path : "";
	}

	// Read only the visible renderer and its directly attached, bone-merged garments. Never serialize account wardrobe data.
	public static string Appearance( SBInstance script, SBValue target, string field )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || host.State != script.State || !host.State.IsReady || host.State.IsMigrated || !SuperuserHost.IsHostMachine() || host.Scene.IsLoading ) return "";
		var who = SBMotion.Resolve( script, target );
		var body = who is null ? null : SBMotionFeed.Body( host, who );
		if ( !Visible( host, body ) ) return "";
		if ( field == "body" ) return script.World.BodyKey( body.Id );
		if ( field == "rotation" )
		{
			if ( !body.WorldRotation.Forward.IsFinite ) return "";
			var angles = body.WorldRotation.Angles();
			return SBMotion.Encode( new Vector3( angles.pitch, angles.yaw, angles.roll ) );
		}
		var controller = SBMotion.Controller( body, who );
		if ( field == "position" ) return SBMotion.Encode( controller is null ? body.WorldPosition : controller.WorldPosition );
		ModelRenderer renderer = controller?.Renderer ?? body.Components.Get<ModelRenderer>();
		var rendered = renderer is not null && renderer.IsValid() && renderer.Active && Visible( host, renderer.GameObject );
		if ( field == "scale" || field == "scaleRaw" )
		{
			var scale = rendered ? renderer.WorldScale : body.WorldScale;
			return field == "scaleRaw" ? Scale( scale ) : SBMotion.Encode( scale );
		}
		if ( !rendered ) return "";
		if ( field == "appearance" ) return ModelPath( renderer.Model );
		if ( renderer is not SkinnedModelRenderer skin ) return "";
		var list = "";
		var seen = 0;
		var count = 0;
		foreach ( var child in renderer.GameObject.Children )
		{
			if ( ++seen > 128 || count >= 16 ) break;
			if ( !child.Tags.Has( "clothing" ) || !Visible( host, child ) ) continue;
			var garment = child.Components.Get<SkinnedModelRenderer>();
			if ( garment is null || !garment.Active || garment.BoneMergeTarget != skin ) continue;
			var path = ModelPath( garment.Model );
			if ( path == "" || list.Length + path.Length + (count == 0 ? 0 : 1) > 1024 ) continue;
			list = count++ == 0 ? path : list + ";" + path;
		}
		return list;
	}
}
