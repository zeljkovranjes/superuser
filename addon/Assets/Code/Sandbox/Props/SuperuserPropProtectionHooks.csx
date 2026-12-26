/// <summary>
/// Hooks objects on this machine: on the host every owned object's root is owned in the state, which gives it its
/// networked hook (the spawn event owns most at once; this catches the rest, such as tool-made lights); other machines
/// put a local <see cref="SuperuserPropProtectionHook"/> on owned roots the host's hasn't reached yet. The host also
/// hooks every other prop, for prop kills. The scene is listed now and then and worked through a slice a frame.
/// </summary>
public sealed class SuperuserPropProtectionHooks
{
	const float OwnedSeconds = 2f;
	const float PropSeconds = 10f;
	const int PerFrame = 64;

	List<GameObject> _roots = new List<GameObject>();
	List<Ownable> _owned = new List<Ownable>();
	HashSet<Guid> _listed = new HashSet<Guid>();
	float _ownedAt = -100f;
	float _propsAt = -100f;
	HashSet<Guid> _existing = new HashSet<Guid>();
	bool _watchWire;

	// Wirebox sends neither a spawn event nor a created-object list. Never re-charge or remove a build
	// that already existed when the module was enabled. Only new, directly owned removable roots qualify.
	public void Begin( Scene scene )
	{
		_owned.Clear();
		_roots.Clear();
		_ownedAt = -100f;
		_existing.Clear();
		_watchWire = TypeLibrary.GetType( "WireNode" ) is not null;
		if ( !_watchWire ) return;
		foreach ( var go in scene.FindAllWithTag( "removable" ) )
			if ( go.IsValid() && go.Id == go.Root.Id ) _existing.Add( go.Id );
	}

	public void Step( Scene scene, SuperuserPropProtectionState state, bool active )
	{
		if ( !active )
		{
			if ( _owned.Count > 0 ) _owned.Clear();
			if ( _roots.Count > 0 ) _roots.Clear();
			return;
		}
		var running = state is not null && state.Running;
		if ( _owned.Count == 0 && _roots.Count == 0 )
		{
			if ( RealTime.Now - _ownedAt >= (running && _watchWire ? 0.2f : OwnedSeconds) ) ListOwned( scene, state, running );
			else if ( running && RealTime.Now - _propsAt >= PropSeconds ) ListProps( scene );
			return;
		}

		var count = Math.Min( PerFrame, _owned.Count );
		for ( var i = _owned.Count - count; i < _owned.Count; i++ )
		{
			var ownable = _owned[i];
			if ( !ownable.IsValid() ) continue;
			var source = ownable.GameObject;
			if ( source.IsDestroyed ) continue;
			var root = source.Root;
			if ( !SuperuserPropProtectionProps.Trackable( root ) || SuperuserPropProtectionProps.IsWeapon( root ) ) continue;
			var owner = ownable.Owner;
			var record = running ? state.Props.Get( root ) : null;
			if ( record is not null && record.IsOwned )
			{
				// Rejoin while disabled, or a formerly carried object that has become a root again.
				if ( root.Id == source.Id && owner is null && !state.Departures.IsAway( record.Owner ) )
				{
					var returned = SuperuserPropProtectionState.Online( record.Owner );
					if ( returned is not null )
					{
						record.OwnerName = returned.DisplayName;
						state.Loans.Release( record );
						Ownable.Set( root, returned );
					}
				}
				SuperuserPropProtectionHook.Claim( root, record.Owner );
				continue;
			}
			if ( root.Id != source.Id )
			{
				// Never make the owner of a tool's child anchor the owner of its parent.
				var parent = root.Components.Get<Ownable>();
				if ( parent is not null ) owner = parent.Owner;
				else if ( !root.Tags.Has( "removable" ) || source.Tags.Has( "constraint" ) ) continue;
			}
			if ( running && owner is not null )
			{
				if ( _watchWire && source.Id == root.Id && root.Tags.Has( "removable" ) && !_existing.Contains( root.Id )
					&& SuperuserPropProtectionProps.PhysicalProp( root ) )
				{
					state.Discovered( root, owner );
					continue;
				}
				if ( state.Own( root, owner ) is not null ) continue;
			}
			SuperuserPropProtectionHook.Attach( root );
		}

		_owned.RemoveRange( _owned.Count - count, count );
		count = Math.Min( PerFrame, _roots.Count );
		for ( var i = _roots.Count - count; i < _roots.Count; i++ ) SuperuserPropProtectionHook.Attach( _roots[i] );
		_roots.RemoveRange( _roots.Count - count, count );
	}

	// The host skips roots it already owns (hooked when they were owned); other machines hook every owned root
	void ListOwned( Scene scene, SuperuserPropProtectionState state, bool running )
	{
		_ownedAt = RealTime.Now;
		_listed.Clear();
		if ( running ) state.Props.Prune();
		foreach ( var ownable in scene.GetAllComponents<Ownable>() )
		{
			if ( _owned.Count >= SuperuserPropProtectionProps.MaximumProps ) return;
			var root = ownable.GameObject.Root;
			if ( root.IsDestroyed ) continue;
			if ( running ) Observe( state, ownable, root );
			if ( _listed.Contains( root.Id ) ) continue;
			if ( root.Id != ownable.GameObject.Id && (ownable.GameObject.Tags.Has( "constraint" ) || root.Components.Get<Ownable>() is not null) ) continue;
			var record = running ? state.Props.Get( root ) : null;
			if ( record is not null && record.IsOwned )
			{
				var restore = ownable.Owner is null && !state.Departures.IsAway( record.Owner );
				if ( !restore && root.Components.Get<SuperuserPropProtectionHook>() is not null ) continue;
			}
			else if ( ownable.Owner is null || (!running && root.Components.Get<SuperuserPropProtectionHook>() is not null) ) continue;
			_listed.Add( root.Id );
			_owned.Add( ownable );
		}
	}

	// A leaver's part on somebody's object has no owner left, and Sandbox would let anyone change it
	static void Observe( SuperuserPropProtectionState state, Ownable claim, GameObject root )
	{
		var record = state.Props.Get( root );
		if ( record is null || !record.IsOwned ) return;
		if ( state.Settings.GuardToolgun ) state.Loans.Settle( claim, record );
		if ( claim.GameObject.Id != root.Id || root.Components.Get<DrivenProp>() is not null ) return;
		var body = root.Components.Get<Rigidbody>();
		record.WasFrozen = body is not null && !body.MotionEnabled;
		record.WasNoclip = root.Tags.Has( "noclip" );
	}

	void ListProps( Scene scene )
	{
		_propsAt = RealTime.Now;
		foreach ( var prop in scene.GetAllComponents<Prop>() )
		{
			if ( _roots.Count >= SuperuserPropProtectionProps.MaximumProps ) return;
			var root = prop.GameObject.Root;
			if ( root.Components.Get<SuperuserPropProtectionHook>() is null ) _roots.Add( root );
		}
	}
}
