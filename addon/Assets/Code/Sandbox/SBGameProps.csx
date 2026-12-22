/// <summary>Only standalone, removable Sandbox props. A network simulator is not necessarily the owner.</summary>
public sealed class SBGameProps
{
	const int ScanLimit = 4096;
	const int Batch = 32;
	const int GripLimit = 256;
	Dictionary<Guid, Guid> _spawned = new Dictionary<Guid, Guid>();
	Guid[] _recent;
	int _index;
	Dictionary<Guid, int> _counts = new Dictionary<Guid, int>();
	Dictionary<Guid, int> _frozen = new Dictionary<Guid, int>();
	float _refresh;

	// Ownable alone is not proof of a player spawn. Age out old IDs instead of retaining scene objects.
	public void Record( Connection player, List<GameObject> objects )
	{
		if ( player is null ) return;
		for ( int i = 0; i < objects.Count && i < ScanLimit; i++ )
		{
			var item = objects[i];
			if ( item is null || !item.IsValid() || !item.IsRoot || _spawned.ContainsKey( item.Id ) ) continue;
			_recent ??= new Guid[ScanLimit];
			_spawned.Remove( _recent[_index] );
			_recent[_index] = item.Id;
			_index = (_index + 1) % ScanLimit;
			_spawned[item.Id] = player.Id;
		}
	}

	public Connection RecordedOwner( GameObject root )
	{
		if ( !_spawned.ContainsKey( root.Id ) ) return null;
		var claim = root.Components.Get<Ownable>( FindMode.EverythingInSelf );
		return claim is not null && claim.Owner is not null && claim.Owner.Id == _spawned[root.Id] ? claim.Owner : null;
	}

	public SuperuserCommandResult ProfileChange( Scene scene, SuperuserHostState state, SUPerfJob job )
	{
		var actor = job.Actor;
		var verb = job.Verb;
		var target = job.Target;
		if ( job.Candidates is null )
		{
			job.Candidates = new List<GameObject>();
			var scanned = 0;
			foreach ( var claim in scene.GetAllComponents<Ownable>() )
			{
				if ( ++scanned > ScanLimit ) return SuperuserCommandResult.Refused( "conflict", "Too many ownership records to check safely." );
				var root = claim.GameObject;
				if ( _spawned.ContainsKey( root.Id ) && (target.Kind != "cluster" || target.Members.ContainsKey( root.Id )) ) job.Candidates.Add( root );
			}
		}
		var held = new HashSet<Guid>();
		if ( !Grips( scene, held ) ) return SuperuserCommandResult.Refused( "conflict", "Too many tools to check safely." );
		var permission = SUPerfPolicy.Permission( verb );
		var effects = verb == "ragdolls" || verb == "clearEffects";
		var freeze = verb == "freeze" || verb == "freezeCluster" || verb == "freezeAll";
		var end = Math.Min( job.Cursor + Batch, job.Candidates.Count );
		var changed = 0;
		var remove = new List<GameObject>();
		while ( job.Cursor < end )
		{
			var item = job.Candidates[job.Cursor++];
			if ( !ProfileSafe( state, actor, permission, target, item, held, effects, verb ) ) continue;
			if ( !freeze && verb != "sleep" ) { remove.Add( item ); continue; }
			var body = item.Components.Get<Rigidbody>();
			if ( item.Tags.Has( "physgun_unfreezable" ) || body is null || !body.Active || !body.MotionEnabled || body.Joints.Any() ) continue;
			if ( verb == "sleep" )
			{
				if ( body.Sleeping ) continue;
				body.Sleeping = true;
			}
			else body.MotionEnabled = false;
			if ( item.Network.Active ) item.Network.Refresh( body );
			changed++;
		}
		if ( remove.Count > 0 )
		{
			var review = new CleanupEvent { Client = state.FindPlayer( actor ), Objects = new List<GameObject>( remove ) };
			scene.RunEvent<ICleanupEvents>( listener => listener.OnCleaningUp( review ) );
			if ( review.Cancelled || review.Objects.Count > Batch || !Grips( scene, held ) ) return SuperuserCommandResult.Refused( "cancelled", "Cleanup stopped by the server." );
			foreach ( var item in remove )
			{
				if ( !review.Objects.Contains( item ) || !ProfileSafe( state, actor, permission, target, item, held, effects, verb ) ) continue;
				item.Destroy();
				if ( item.IsDestroyed ) changed++;
			}
		}
		job.Changed += changed;
		if ( job.Cursor < job.Candidates.Count ) return null;
		if ( job.Changed == 0 ) return SuperuserCommandResult.Refused( "nochange", "No eligible unheld player spawns." );
		return SuperuserCommandResult.Success( "Protected objects were skipped." );
	}

	bool ProfileSafe( SuperuserHostState state, string actor, string permission, SUPerfTarget target, GameObject item, HashSet<Guid> held, bool effects, string verb )
	{
		if ( item is null || !item.IsValid() || item.IsDestroyed || item.IsStatic || held.Contains( item.Id ) ) return false;
		var player = RecordedOwner( item );
		if ( player is null || !Eligible( item, player.Id, effects ) ) return false;
		if ( target.Kind == "cluster" && (!target.Members.ContainsKey( item.Id ) || target.Members[item.Id] != player.Id) ) return false;
		var id = SuperuserHostState.PlayerId( player );
		if ( id is null || state.FindPlayer( id ) != player || state.Vanish.IsVanished( id ) || !state.Resolver.MayAct( actor, permission, id ).IsAllowed ) return false;
		if ( target.Kind == "player" && player != target.Player ) return false;
		if ( target.Kind == "model" && SUPerfSurvey.ModelKey( item ) != target.Key ) return false;
		var ragdoll = item.Components.Get<ModelPhysics>() is not null;
		if ( effects ) return ragdoll || verb == "clearEffects" && item.Components.Get<DecalRenderer>() is not null;
		if ( ragdoll || item.Components.Get<Prop>()?.IsStatic == true ) return false;
		var body = item.Components.Get<Rigidbody>();
		if ( body is not null && body.Joints.Any() ) return false;
		return target.Kind != "cluster" || body is not null && body.Active && body.MotionEnabled;
	}

	// One shared snapshot for every script, no matter how many times it queries during this second.
	public int Count( Scene scene, Connection player, bool frozen )
	{
		if ( RealTime.Now >= _refresh )
		{
			_refresh = RealTime.Now + 1f;
			_counts.Clear();
			_frozen.Clear();
			var scanned = 0;
			foreach ( var claim in scene.GetAllComponents<Ownable>() )
			{
				if ( ++scanned > ScanLimit ) break;
				var owner = claim.Owner;
				if ( owner is null || !Eligible( claim.GameObject, owner.Id ) ) continue;
				var id = owner.Id;
				_counts[id] = _counts.ContainsKey( id ) ? _counts[id] + 1 : 1;
				var body = claim.GameObject.Components.Get<Rigidbody>();
				if ( body is not null && !body.MotionEnabled ) _frozen[id] = _frozen.ContainsKey( id ) ? _frozen[id] + 1 : 1;
			}
		}
		var table = frozen ? _frozen : _counts;
		return table.ContainsKey( player.Id ) ? table[player.Id] : 0;
	}

	static bool Grips( Scene scene, HashSet<Guid> held )
	{
		var seen = 0;
		foreach ( var gun in scene.GetAllComponents<Physgun>() )
		{
			if ( ++seen > GripLimit ) return false;
			var grab = gun._state;
			if ( (grab.Active || grab.Pulling) && grab.GameObject is not null && grab.GameObject.IsValid() ) held.Add( grab.GameObject.Root.Id );
			var hover = gun._stateHovered;
			if ( hover.Pulling && hover.GameObject is not null && hover.GameObject.IsValid() ) held.Add( hover.GameObject.Root.Id );
		}
		seen = 0;
		foreach ( var hands in scene.GetAllComponents<PlayerCarry>() )
		{
			if ( ++seen > GripLimit ) return false;
			if ( hands.Held is not null && hands.Held.IsValid() ) held.Add( hands.Held.Root.Id );
		}
		return true;
	}

	public SuperuserCommandResult Freeze( Scene scene, Connection player )
	{
		var held = new HashSet<Guid>();
		if ( !Grips( scene, held ) ) return SuperuserCommandResult.Refused( "conflict", "Too many active physics tools to check safely." );
		var scanned = 0;
		var changed = 0;
		foreach ( var claim in scene.GetAllComponents<Ownable>() )
		{
			if ( ++scanned > ScanLimit ) break;
			var item = claim.GameObject;
			if ( !_spawned.ContainsKey( item.Id ) || _spawned[item.Id] != player.Id || held.Contains( item.Id ) ) continue;
			if ( !Eligible( item, player.Id ) || item.Tags.Has( "physgun_unfreezable" ) ) continue;
			var body = item.Components.Get<Rigidbody>();
			var prop = item.Components.Get<Prop>();
			if ( prop is not null && prop.IsStatic ) continue;
			if ( body is null || !body.Active || !body.MotionEnabled || body.Joints.Any() || item.Components.Get<ModelPhysics>() is not null ) continue;
			body.MotionEnabled = false;
			if ( item.Network.Active ) item.Network.Refresh( body );
			if ( ++changed >= Batch ) break;
		}
		if ( changed == 0 ) return SuperuserCommandResult.Refused( "nochange", "No unheld, movable standalone props from recent spawns." );
		return SuperuserCommandResult.Success( $"Froze {changed} standalone props owned by {player.DisplayName}." );
	}

	// ModelPhysics creates a bone tree. Allow only its own bones, never an attachment or a joint to another root.
	static bool BoneTree( GameObject item )
	{
		if ( item.Components.Get<ModelPhysics>() is null ) return false;
		var seen = 0;
		foreach ( var bone in item.GetAllObjects( true ) )
		{
			if ( bone == item ) continue;
			if ( ++seen > 256 || (bone.Flags & GameObjectFlags.Bone) == (GameObjectFlags)0 ) return false;
			foreach ( var part in bone.Components.GetAll() )
			{
				if ( part is Collider || part is Rigidbody ) continue;
				if ( part is not Joint joint ) return false;
				if ( joint.Body is not null && joint.Body.Root != item ) return false;
				if ( joint.AnchorBody is not null && joint.AnchorBody.Root != item ) return false;
			}
		}
		return true;
	}

	static bool Eligible( GameObject item, Guid player, bool effects = false )
	{
		// Destroying a parent would also destroy occupants, attachments and independently owned children.
		if ( item is null || !item.IsValid() || item.IsDestroyed || !item.IsRoot ) return false;
		if ( item.Children.Count != 0 && (!effects || !BoneTree( item )) ) return false;
		if ( !item.Tags.Has( "removable" ) || item.Tags.Has( "world" ) || (Networking.IsActive && !item.Network.Active) ) return false;
		if ( (item.Flags & (GameObjectFlags.Hidden | GameObjectFlags.DontDestroyOnLoad)) != (GameObjectFlags)0 ) return false;
		var claim = item.Components.Get<Ownable>( FindMode.EverythingInSelf );
		if ( claim is null || claim.Owner is null || claim.Owner.Id != player ) return false;
		if ( !effects && item.Components.Get<Prop>() is null && item.Components.Get<BuilderProp>() is null ) return false;
		return !item.Tags.Has( "npc" ) && item.Components.Get<Player>( FindMode.EverythingInSelf ) is null
			&& item.Components.Get<PlayerData>( FindMode.EverythingInSelf ) is null && item.Components.Get<MapInstance>( FindMode.EverythingInSelf ) is null
			&& item.Components.Get<DrivenProp>( FindMode.EverythingInSelf ) is null && item.Components.Get<FourWheelVehicle>( FindMode.EverythingInSelf ) is null
			&& item.Components.Get<Sandbox.Npcs.BaseNpc>( FindMode.EverythingInSelf ) is null && item.Components.Get<BaseCombatWeapon>( FindMode.EverythingInSelf ) is null;
	}

	public static SuperuserCommandResult Clear( Scene scene, Connection player )
	{
		var candidates = new List<GameObject>();
		var scanned = 0;
		foreach ( var claim in scene.GetAllComponents<Ownable>() )
		{
			if ( ++scanned > ScanLimit ) break;
			if ( claim.Owner is null || claim.Owner.Id != player.Id || !Eligible( claim.GameObject, player.Id ) ) continue;
			candidates.Add( claim.GameObject );
			if ( candidates.Count == Batch ) break;
		}
		if ( candidates.Count == 0 ) return SuperuserCommandResult.Refused( "nochange", scanned > ScanLimit
			? "The scan limit was reached without finding removable props." : "No standalone props to remove." );

		// Listeners may veto the request or spare individual objects, never expand the selection.
		var review = new CleanupEvent { Client = player, Objects = new List<GameObject>( candidates ) };
		scene.RunEvent<ICleanupEvents>( listener => listener.OnCleaningUp( review ) );
		if ( review.Cancelled || review.Objects.Count > Batch ) return SuperuserCommandResult.Refused( "cancelled", "Cleanup stopped by the server." );
		var removed = 0;
		foreach ( var item in candidates )
		{
			if ( !review.Objects.Contains( item ) || !Eligible( item, player.Id ) ) continue;
			item.Destroy();
			if ( item.IsDestroyed ) removed++;
		}
		if ( removed == 0 ) return SuperuserCommandResult.Refused( "nochange", "No selected props could be removed." );
		var limited = candidates.Count == Batch || scanned > ScanLimit ? " Cleanup limit reached. More props may remain." : "";
		return SuperuserCommandResult.Success( $"Removed {removed} standalone props owned by {player.DisplayName}." + limited );
	}
}
