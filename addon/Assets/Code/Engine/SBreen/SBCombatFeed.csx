/// <summary>Host-only combat trigger-pull collector and batched dispatcher. Zero cost when no module listens to combat.batch or combat.summary.</summary>
public sealed class SBCombatFeed
{
	const double FlushInterval = 0.25;
	const double SummaryFlushInterval = 1.0;
	const double TurnWindow = 0.10;
	const int MaxChunk = 8;
	const int MaxChunksPerTick = 4;
	const int MaxSummaryChunk = 1;
	const int MaxSummaryChunksPerTick = 6;
	const int EyeRingSize = 16;

	sealed class SBEyeTrack
	{
		public Guid BodyId;
		public double[] Times = new double[16];
		public Vector3[] Forwards = new Vector3[16];
		public int Next;
		public int Count;
	}

	SuperuserHost _host;
	SBCombatPulls _pulls = new SBCombatPulls();
	Dictionary<string, SBEyeTrack> _eyes = new Dictionary<string, SBEyeTrack>();
	HashSet<string> _seenOnline = new HashSet<string>();
	List<string> _gone = new List<string>();
	List<SBCombatPull> _chunk = new List<SBCombatPull>( MaxChunk );
	List<SBCombatPull> _visible = new List<SBCombatPull>( MaxChunk );
	List<SBCombatSummary> _summaryChunk = new List<SBCombatSummary>( MaxSummaryChunk );
	List<SBCombatSummary> _visibleSummary = new List<SBCombatSummary>( MaxSummaryChunk );
	List<string> _hitboxTagScratch = new List<string>( 8 );
	List<string> _damageTagScratch = new List<string>( 8 );
	double _nextFlush;
	double _nextSummaryFlush;
	double _nextCleanup;
	bool _draining;
	bool _drainingSummary;

	public SBCombatFeed( SuperuserHost host )
	{
		_host = host;
	}

	bool Hidden( string id ) => _host?.State is not null && !string.IsNullOrEmpty( id ) && _host.State.Vanish.IsVanished( id );

	public void SamplePlayers( double now )
	{
		if ( _host is null || !_host.IsValid() || _host.State is null || !SuperuserHost.IsHostMachine() ) return;
		var cleanup = now >= _nextCleanup;
		if ( cleanup ) { _nextCleanup = now + 1.0; _seenOnline.Clear(); }
		var seen = 0;
		foreach ( var peer in Connection.All )
		{
			if ( ++seen > SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			var id = SuperuserHostState.PlayerId( peer );
			if ( id is null ) continue;
			if ( Hidden( id ) )
			{
				if ( _eyes.Remove( id ) ) _pulls.ForgetPlayer( id );
				continue;
			}
			if ( cleanup ) _seenOnline.Add( id );
			var body = SBMotionFeed.Body( _host, peer );
			if ( body is null || !body.IsValid() || body.IsDestroyed ) continue;
			var controller = body.Components.GetInDescendantsOrSelf<PlayerController>();
			if ( controller is null || !controller.IsValid() ) continue;
			SBEyeTrack track;
			if ( !_eyes.ContainsKey( id ) )
			{
				if ( _eyes.Count >= SBCombatPulls.MaxShooters ) _eyes.Clear();
				track = new SBEyeTrack { BodyId = body.Id };
				_eyes[id] = track;
			}
			else
			{
				track = _eyes[id];
				if ( track.BodyId != body.Id )
				{
					track.BodyId = body.Id;
					track.Count = 0;
					track.Next = 0;
					_pulls.ForgetPlayer( id );
				}
			}
			var fwd = controller.EyeAngles.Forward;
			if ( !fwd.IsFinite || fwd.LengthSquared < 0.0001f ) continue;
			track.Times[track.Next] = now;
			track.Forwards[track.Next] = fwd.Normal;
			track.Next = (track.Next + 1) % EyeRingSize;
			if ( track.Count < EyeRingSize ) track.Count++;
		}
		if ( cleanup && _eyes.Count > 0 )
		{
			_gone.Clear();
			foreach ( var id in _eyes.Keys ) if ( !_seenOnline.Contains( id ) ) _gone.Add( id );
			for ( int i = 0; i < _gone.Count; i++ )
			{
				_eyes.Remove( _gone[i] );
				_pulls.ForgetPlayer( _gone[i] );
			}
		}
	}

	double TurnOver( string shooterId, Vector3 currentForward, double now )
	{
		if ( !_eyes.ContainsKey( shooterId ) ) return 0.0;
		var track = _eyes[shooterId];
		if ( track.Count == 0 ) return 0.0;
		var cur = currentForward.IsFinite && currentForward.LengthSquared > 0.0001f
			? currentForward.Normal
			: track.Forwards[(track.Next + EyeRingSize - 1) % EyeRingSize];
		var best = 0.0;
		var cutoff = now - TurnWindow - 0.02;
		for ( int k = 0; k < track.Count; k++ )
		{
			var idx = (track.Next + EyeRingSize - 1 - k) % EyeRingSize;
			var age = now - track.Times[idx];
			if ( age < 0.0 ) continue;
			if ( track.Times[idx] < cutoff ) break;
			var dot = Math.Clamp( Vector3.Dot( cur, track.Forwards[idx] ), -1.0, 1.0 );
			var deg = Math.Acos( dot ) * 180.0 / Math.PI;
			if ( deg > best ) best = deg;
		}
		return best;
	}

	void ReadMotion( Connection player, string playerId, double now, out bool moving, out bool airborne, out double turnDeg, out Vector3 eyePos, out GameObject body )
	{
		moving = false;
		airborne = false;
		turnDeg = 0.0;
		eyePos = Vector3.Zero;
		body = player is null ? null : SBMotionFeed.Body( _host, player );
		if ( body is null || !body.IsValid() || body.IsDestroyed ) return;
		var controller = body.Components.GetInDescendantsOrSelf<PlayerController>();
		if ( controller is null || !controller.IsValid() ) return;
		eyePos = controller.EyePosition;
		if ( !eyePos.IsFinite ) eyePos = body.WorldPosition + Vector3.Up * 64f;
		var vel = controller.Velocity;
		if ( vel.IsFinite ) moving = vel.WithZ( 0f ).Length >= 30f;
		var inVehicle = _host.Adapter?.ScriptVehicle( player ) is not null;
		if ( !inVehicle )
		{
			var parent = body.Parent;
			if ( parent is not null && parent.IsValid() && !parent.IsDestroyed ) inVehicle = true;
		}
		airborne = !controller.IsOnGround && !controller.IsSwimming && !inVehicle;
		turnDeg = TurnOver( playerId, controller.EyeAngles.Forward, now );
	}

	bool ThroughSolidWorld( GameObject shooterBody, GameObject victimBody, Vector3 eyePos, Vector3 hitPos )
	{
		if ( shooterBody is null || !shooterBody.IsValid() || !eyePos.IsFinite || !hitPos.IsFinite ) return false;
		var dist = eyePos.Distance( hitPos );
		if ( dist < 8f || dist > 65536f ) return false;
		var trace = _host.Scene.Trace.Ray( eyePos, hitPos )
			.IgnoreGameObjectHierarchy( shooterBody.Root )
			.WithoutTags( "player", "playercontroller", "trigger", "playerclip", "ragdoll" );
		if ( victimBody is not null && victimBody.IsValid() ) trace = trace.IgnoreGameObjectHierarchy( victimBody.Root );
		if ( _host.State is not null && _host.State.Vanish.Count > 0 )
		{
			var seen = 0;
			foreach ( var peer in Connection.All )
			{
				if ( ++seen > SuperuserArgumentParser.MaximumOnlinePlayers ) break;
				var pid = SuperuserHostState.PlayerId( peer );
				if ( pid is null || !_host.State.Vanish.IsVanished( pid ) ) continue;
				var hidden = SBMotionFeed.Body( _host, peer );
				if ( hidden is not null && hidden.IsValid() ) trace = trace.IgnoreGameObjectHierarchy( hidden );
			}
		}
		var res = trace.Run();
		if ( !float.IsFinite( res.Fraction ) ) return false;
		return !res.StartedSolid && res.Hit && res.Component is not Rigidbody && res.Fraction < 0.92f;
	}

	static void FillTags( IEnumerable<string> tags, List<string> dest )
	{
		dest.Clear();
		if ( tags is null ) return;
		foreach ( var t in tags ) if ( !string.IsNullOrEmpty( t ) ) dest.Add( t );
	}

	public void OnShot( Connection shooter, string weaponId, string weaponName, bool explosive )
	{
		if ( shooter is null || !SuperuserHost.IsHostMachine() ) return;
		var id = SuperuserHostState.PlayerId( shooter );
		if ( id is null || Hidden( id ) ) return;
		var now = RealTime.NowDouble;
		ReadMotion( shooter, id, now, out var moving, out var airborne, out var turn, out _, out _ );
		_pulls.RecordShot( now, id, weaponId, weaponName, explosive, moving, airborne, turn );
	}

	public void OnDamage( Connection shooter, Connection victim, GameObject victimBody, string weaponId, string weaponName, DamageInfo info, double acceptedAmount )
	{
		if ( shooter is null || info is null || !SuperuserHost.IsHostMachine() ) return;
		var sid = SuperuserHostState.PlayerId( shooter );
		if ( sid is null || Hidden( sid ) ) return;
		var vid = victim is null ? "" : SuperuserHostState.PlayerId( victim ) ?? "";
		if ( vid != "" && Hidden( vid ) ) return;
		var now = RealTime.NowDouble;
		ReadMotion( shooter, sid, now, out var moving, out var airborne, out var turn, out var eyePos, out var shooterBody );
		var hitPos = info.Position.IsFinite ? info.Position : (victimBody is not null && victimBody.IsValid() ? victimBody.WorldPosition : eyePos);
		var dist = eyePos.IsFinite && hitPos.IsFinite ? (double)eyePos.Distance( hitPos ) : 0.0;
		var wall = vid != "" && vid != sid && ThroughSolidWorld( shooterBody, victimBody, eyePos, hitPos );
		List<string> htags = null;
		if ( info.Hitbox is not null ) { FillTags( info.Hitbox.Tags, _hitboxTagScratch ); htags = _hitboxTagScratch; }
		FillTags( info.Tags, _damageTagScratch );
		var bone = info.Hitbox?.Bone?.Name ?? "";
		var amount = acceptedAmount > 0.0 ? acceptedAmount : (double)info.Damage;
		_pulls.RecordDamageTagged( now, sid, weaponId, weaponName, vid, amount, bone, htags, _damageTagScratch, dist, false, moving, airborne, turn, wall );
	}

	public void OnDeath( Connection victim, Connection killer, string weaponId, string weaponName, string bone, IEnumerable<string> hitboxTags, IEnumerable<string> damageTags )
	{
		if ( victim is null || !SuperuserHost.IsHostMachine() ) return;
		var vid = SuperuserHostState.PlayerId( victim );
		if ( vid is null ) return;
		var kid = killer is null ? "" : SuperuserHostState.PlayerId( killer ) ?? "";
		if ( Hidden( vid ) || Hidden( kid ) )
		{
			_pulls.ForgetPlayer( vid );
			return;
		}
		List<string> htags = null;
		if ( hitboxTags is not null ) { FillTags( hitboxTags, _hitboxTagScratch ); htags = _hitboxTagScratch; }
		FillTags( damageTags, _damageTagScratch );
		_pulls.RecordDeathTagged( RealTime.NowDouble, vid, kid, weaponId, weaponName, bone ?? "", htags, _damageTagScratch, false );
	}

	void ListenerModes( List<SBInstance> listeners, out bool wantBatch, out bool wantSummary )
	{
		wantBatch = false;
		wantSummary = false;
		for ( int i = 0; i < listeners.Count; i++ )
		{
			var script = listeners[i];
			if ( script is null || script.Failed ) continue;
			if ( script.Listens( "combat.batch" ) ) wantBatch = true;
			if ( script.Listens( "combat.summary" ) ) wantSummary = true;
		}
	}

	public void Tick( List<SBInstance> listeners )
	{
		if ( listeners.Count == 0 || !SuperuserHost.IsHostMachine() ) return;
		var now = RealTime.NowDouble;
		SamplePlayers( now );
		_pulls.Step( now );
		ListenerModes( listeners, out var wantBatch, out var wantSummary );
		if ( !wantBatch && !wantSummary ) return;

		if ( wantBatch )
		{
			if ( !_draining && now >= _nextFlush )
			{
				_nextFlush = now + FlushInterval;
				if ( _pulls.ReadyCount > 0 ) _draining = true;
			}
			if ( _draining )
			{
				var chunks = 0;
				while ( _pulls.ReadyCount > 0 && chunks < MaxChunksPerTick )
				{
					var count = _pulls.TakeBatch( _chunk, MaxChunk );
					if ( count == 0 ) break;
					Deliver( listeners, _chunk );
					if ( wantSummary ) for ( int i = 0; i < _chunk.Count; i++ ) _pulls.SummarizePull( _chunk[i] );
					chunks++;
				}
				if ( _pulls.ReadyCount == 0 ) _draining = false;
			}
		}
		else if ( _pulls.ReadyCount > 0 )
		{
			_pulls.DrainToSummaries();
		}

		if ( wantSummary )
		{
			if ( !_drainingSummary && now >= _nextSummaryFlush )
			{
				_nextSummaryFlush = now + SummaryFlushInterval;
				if ( _pulls.BeginSummaryRound() > 0 ) _drainingSummary = true;
			}
			if ( _drainingSummary )
			{
				var chunks = 0;
				while ( _pulls.InSummaryRound && chunks < MaxSummaryChunksPerTick )
				{
					var count = _pulls.TakeSummaryRound( _summaryChunk, MaxSummaryChunk );
					if ( count == 0 ) break;
					DeliverSummaries( listeners, _summaryChunk );
					chunks++;
				}
				if ( !_pulls.InSummaryRound ) _drainingSummary = false;
			}
		}
	}

	public void FlushNow( List<SBInstance> listeners )
	{
		if ( listeners.Count == 0 || !SuperuserHost.IsHostMachine() ) return;
		_pulls.FlushAll();
		ListenerModes( listeners, out var wantBatch, out var wantSummary );
		if ( !wantBatch && !wantSummary ) return;
		if ( wantBatch )
		{
			var guard = 0;
			while ( _pulls.ReadyCount > 0 && ++guard <= 128 )
			{
				var count = _pulls.TakeBatch( _chunk, MaxChunk );
				if ( count == 0 ) break;
				Deliver( listeners, _chunk );
				if ( wantSummary ) for ( int i = 0; i < _chunk.Count; i++ ) _pulls.SummarizePull( _chunk[i] );
			}
			_draining = false;
		}
		if ( wantSummary )
		{
			_pulls.DrainToSummaries();
			var guard = 0;
			while ( _pulls.SummaryCount > 0 && ++guard <= 512 )
			{
				var count = _pulls.TakeSummaries( _summaryChunk, MaxSummaryChunk );
				if ( count == 0 ) break;
				DeliverSummaries( listeners, _summaryChunk );
			}
			_drainingSummary = false;
		}
	}

	void Deliver( List<SBInstance> listeners, List<SBCombatPull> batch )
	{
		for ( int i = listeners.Count - 1; i >= 0; i-- )
		{
			var script = listeners[i];
			if ( script is null || script.Failed || !script.Listens( "combat.batch" ) ) continue;
			var hasVanish = script.State.Vanish.Count > 0;
			List<SBCombatPull> send;
			if ( !hasVanish ) send = batch;
			else
			{
				_visible.Clear();
				for ( int k = 0; k < batch.Count; k++ )
				{
					var pull = batch[k];
					if ( script.State.Vanish.IsVanished( pull.Shooter ) ) continue;
					if ( pull.Target != "" && script.State.Vanish.IsVanished( pull.Target ) ) continue;
					_visible.Add( pull );
				}
				if ( _visible.Count == 0 ) continue;
				send = _visible;
			}
			var previous = script.CombatBatch;
			script.CombatBatch = send;
			try { script.Observer( "combat.batch", new List<SBValue> { SBDataValue.Int( send.Count ) } ); }
			finally { script.CombatBatch = previous; }
		}
	}

	void DeliverSummaries( List<SBInstance> listeners, List<SBCombatSummary> batch )
	{
		for ( int i = listeners.Count - 1; i >= 0; i-- )
		{
			var script = listeners[i];
			if ( script is null || script.Failed || !script.Listens( "combat.summary" ) ) continue;
			var hasVanish = script.State.Vanish.Count > 0;
			List<SBCombatSummary> send;
			if ( !hasVanish ) send = batch;
			else
			{
				_visibleSummary.Clear();
				for ( int k = 0; k < batch.Count; k++ )
				{
					var group = batch[k];
					if ( script.State.Vanish.IsVanished( group.Shooter ) ) continue;
					var hiddenVictim = false;
					for ( int v = 0; v < group.Victims.Count; v++ )
						if ( script.State.Vanish.IsVanished( group.Victims[v] ) ) { hiddenVictim = true; break; }
					if ( !hiddenVictim )
						for ( int v = 0; v < group.KillVictims.Count; v++ )
							if ( script.State.Vanish.IsVanished( group.KillVictims[v] ) ) { hiddenVictim = true; break; }
					if ( hiddenVictim ) continue;
					_visibleSummary.Add( group );
				}
				if ( _visibleSummary.Count == 0 ) continue;
				send = _visibleSummary;
			}
			var previous = script.CombatSummary;
			script.CombatSummary = send;
			try { script.Observer( "combat.summary", new List<SBValue> { SBDataValue.Int( send.Count ) } ); }
			finally { script.CombatSummary = previous; }
		}
	}

	public void Clear()
	{
		_pulls.Clear();
		_eyes.Clear();
		_seenOnline.Clear();
		_chunk.Clear();
		_visible.Clear();
		_summaryChunk.Clear();
		_visibleSummary.Clear();
		_draining = false;
		_drainingSummary = false;
	}
}
