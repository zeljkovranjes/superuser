/// <summary>
/// Host side of the C menu, inspector, tool and pip checks. Sandbox asks no addon about those actions: every one of them
/// asks only its own ownership (Ownable), which knows the owner and Sandbox admins. So Sandbox's ownership check stays
/// on, and a player whom <see cref="SuperuserPropProtectionState.MayTouch"/> allows gets access for a few seconds when
/// they click (see <see cref="SuperuserPropProtectionReach"/>). An object whose owner is away is closed by the host
/// meanwhile: Sandbox lets anyone change one without an owner.
/// The object's own Ownable is never written, because Sandbox counts spawn limits by it. Access is a second one in front
/// of it, on this machine only, which counts for nobody.
/// </summary>
public sealed class SuperuserPropProtectionLoans
{
	const float LoanSeconds = 3f;
	const float SharedSeconds = 15f;
	const int MaximumPerPlayer = 64;

	// By the id of the object that has the claim: the root, or a part of it
	Dictionary<Guid, SuperuserPropProtectionLoan> _loans = new Dictionary<Guid, SuperuserPropProtectionLoan>();
	Dictionary<Guid, float> _shared = new Dictionary<Guid, float>();
	List<SuperuserPropProtectionLoan> _ended = new List<SuperuserPropProtectionLoan>();

	/// <summary>Sandbox lets this player change the object for a moment.</summary>
	public void Lend( SuperuserPropProtectionState state, Connection actor, GameObject root )
	{
		if ( actor is null || !root.IsValid() || root.IsDestroyed ) return;
		var record = state.Props.Get( root );
		if ( record is null || !record.IsOwned || !state.MayTouch( actor, record, "tool" ) ) return;
		var count = 0;
		foreach ( var pair in _loans )
			if ( pair.Value.Holder is not null && pair.Value.Holder.Id == actor.Id ) count++;
		foreach ( var claim in Claims( root ) )
		{
			var target = claim.GameObject;
			var loan = Find( target );
			if ( loan is not null && loan.Front.Id == claim.Id ) continue;
			var own = claim.Owner is not null && claim.Owner.Id == actor.Id;
			if ( own && (loan is null || !_shared.ContainsKey( target.Id )) )
			{
				if ( loan is not null ) End( loan );
				continue;
			}
			if ( loan is null && count++ >= MaximumPerPlayer ) break;
			loan ??= Front( target, record );
			loan.Holder = actor;
			loan.Until = RealTime.Now + LoanSeconds;
			Ownable.Set( target, actor );
		}
		Tell( record );
	}

	/// <summary>Takes back what ran out, and at once from anyone who left or may no longer touch the object.</summary>
	public void Step( SuperuserPropProtectionState state )
	{
		var now = RealTime.Now;
		_ended.Clear();
		foreach ( var pair in _loans )
		{
			var loan = pair.Value;
			if ( !loan.Front.IsValid() || (loan.Holder is null ? _shared.ContainsKey( pair.Key ) && now >= _shared[pair.Key]
				: now >= loan.Until || Connection.Find( loan.Holder.Id ) is null || !state.MayTouch( loan.Holder, loan.Record, "tool" )) ) _ended.Add( loan );
		}
		foreach ( var loan in _ended )
		{
			var id = loan.Target.Id;
			if ( _shared.ContainsKey( id ) && (now >= _shared[id] || !loan.Front.IsValid()) ) _shared.Remove( id );
			loan.Holder = null;
			if ( !loan.Front.IsValid() ) _loans.Remove( id );
			else Settle( Behind( loan ), loan.Record );
		}
	}

	/// <summary>Closed by the host when it has no owner to answer for it, else back to its owner.</summary>
	public void Settle( Ownable claim, SuperuserPropProtectionProp record )
	{
		if ( claim is null || !claim.IsValid() ) return;
		var target = claim.GameObject;
		var loan = Find( target );
		if ( loan is not null && (loan.Front.Id == claim.Id || loan.Holder is not null) ) return;
		var closed = record.IsOwned && (claim.Owner is null || _shared.ContainsKey( target.Id ));
		if ( closed ) Close( target, record );
		else if ( loan is not null ) End( loan );
		if ( closed || loan is not null ) Tell( record );
	}

	void Close( GameObject target, SuperuserPropProtectionProp record )
	{
		var loan = Find( target ) ?? Front( target, record );
		loan.Holder = null;
		Ownable.Set( target, Connection.Local );
	}

	/// <summary>The owner left: closed until they return or the grace period ends.</summary>
	public void Left( SuperuserPropProtectionProp record )
	{
		if ( !record.Root.IsValid() ) return;
		foreach ( var claim in Claims( record.Root ) )
		{
			var loan = Find( claim.GameObject );
			if ( loan is not null && loan.Front.Id == claim.Id ) continue;
			if ( claim.Owner is null || claim.Owner.SteamId.ToString() == record.Owner ) Close( claim.GameObject, record );
		}
		Tell( record );
	}

	/// <summary>The owner is back, or the object is nobody's any more.</summary>
	public void Release( SuperuserPropProtectionProp record )
	{
		_ended.Clear();
		foreach ( var pair in _loans )
			if ( pair.Value.Record == record ) _ended.Add( pair.Value );
		foreach ( var loan in _ended ) End( loan );
		if ( _ended.Count > 0 ) Tell( record );
	}

	/// <summary>
	/// The wiring scan accepted a wire into another player's device. Sandbox asks its ownership again for every signal and
	/// lets only a source the host answers for reach other players' devices, so the host does while the wire stays. A
	/// source its creator controls with keys is left alone, or those keys would stop working.
	/// </summary>
	public void Share( SuperuserPropProtectionState state, Component source )
	{
		var claim = source.GameObject.Components.Get<Ownable>( FindMode.Enabled | FindMode.Disabled | FindMode.InSelf | FindMode.InAncestors );
		if ( claim is null ) return;
		var target = claim.GameObject;
		var record = state.Props.Get( target.Root );
		if ( record is null || !record.IsOwned ) return;
		if ( !_shared.ContainsKey( target.Id ) )
		{
			foreach ( var control in target.Components.GetAll<IPlayerControllable>( FindMode.EverythingInSelfAndDescendants ) )
				if ( control.HasCreatorInput ) return;
		}
		_shared[target.Id] = RealTime.Now + SharedSeconds;
		if ( Find( target ) is not null ) return;
		Close( target, record );
		Tell( record );
	}

	/// <summary>"Clean up my stuff" takes everything Sandbox finds under a player's name, which includes what they only borrowed.</summary>
	public void Cleaning( CleanupEvent e )
	{
		if ( e.Client is null || e.Objects is null ) return;
		for ( var i = e.Objects.Count - 1; i >= 0; i-- )
		{
			var loan = e.Objects[i].IsValid() ? Find( e.Objects[i] ) : null;
			if ( loan is null || loan.Front.Owner is null || loan.Front.Owner.Id != e.Client.Id ) continue;
			var claim = Behind( loan );
			if ( claim is null || claim.Owner is null || claim.Owner.Id != e.Client.Id ) e.Objects.RemoveAt( i );
		}
	}

	/// <summary>For the module stopping or its tool protection going off.</summary>
	public void EndAll()
	{
		_ended.Clear();
		foreach ( var pair in _loans ) _ended.Add( pair.Value );
		foreach ( var loan in _ended )
		{
			End( loan );
			Tell( loan.Record );
		}
		_loans.Clear();
		_shared.Clear();
	}

	SuperuserPropProtectionLoan Find( GameObject target ) => _loans.ContainsKey( target.Id ) ? _loans[target.Id] : null;

	SuperuserPropProtectionLoan Front( GameObject target, SuperuserPropProtectionProp record )
	{
		var front = InFront( target );
		var loan = new SuperuserPropProtectionLoan { Record = record, Target = target, Front = front };
		_loans[target.Id] = loan;
		return loan;
	}

	/// <summary>A claim without an owner that Sandbox finds before the object's own, on this machine alone.</summary>
	public static Ownable InFront( GameObject target )
	{
		var front = target.Components.Create<Ownable>();
		front.Flags = front.Flags | ComponentFlags.NotNetworked | ComponentFlags.NotSaved | ComponentFlags.NotCloned;
		target.Components.Move( front, -target.Components.Count );
		return front;
	}

	/// <summary>One of ours (see <see cref="InFront"/>), which says who has access and not whose object it is.</summary>
	public static bool IsFront( Ownable claim ) => (claim.Flags & ComponentFlags.NotCloned) != (ComponentFlags)0;

	/// <summary>The object's own claim, never one of ours in front of it; null when it has none.</summary>
	public static Ownable Own( GameObject target )
	{
		foreach ( var claim in target.Components.GetAll<Ownable>( FindMode.EverythingInSelf ) )
			if ( !IsFront( claim ) ) return claim;
		return null;
	}

	void End( SuperuserPropProtectionLoan loan )
	{
		_loans.Remove( loan.Target.Id );
		if ( loan.Front.IsValid() ) loan.Front.Destroy();
	}

	static Ownable Behind( SuperuserPropProtectionLoan loan )
	{
		foreach ( var claim in loan.Target.Components.GetAll<Ownable>( FindMode.EverythingInSelf ) )
			if ( claim.Id != loan.Front.Id ) return claim;
		return null;
	}

	// The owner's own machine only asks for access while somebody else has it
	void Tell( SuperuserPropProtectionProp record )
	{
		if ( !record.Root.IsValid() || record.Root.IsDestroyed ) return;
		var hook = record.Root.Components.Get<SuperuserPropProtectionHook>();
		if ( hook is null || hook.Local ) return;
		var lent = false;
		foreach ( var pair in _loans )
			if ( pair.Value.Record == record ) lent = true;
		if ( hook.Lent != lent ) hook.Lent = lent;
	}

	static List<Ownable> Claims( GameObject root ) => root.Components.GetAll<Ownable>( FindMode.EverythingInSelfAndDescendants ).ToList();
}
