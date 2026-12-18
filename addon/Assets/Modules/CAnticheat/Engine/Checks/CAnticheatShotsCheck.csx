/// <summary>
/// Shot validation: in s&amp;box a player's machine decides where its bullets hit and claims each hit to the host, which
/// applies the damage. This check holds every claimed hit against what the host knows before the damage lands: the
/// claimed origin against where the shooter was (allowing for their ping), the distance against the gun's range, the
/// path against walls, the place hit against where the victim was within the shooter's ping (backtrack), and for the
/// weapons statistics judge (Sandbox's own guns) the damage against the gun's own and the hits per second against its
/// fire rate: an addon gun may pass its own damage, pellets and timing to each shot. Blocking cancels the hit.
/// </summary>
public sealed class CAnticheatShotsCheck : CAnticheatCheck
{
	const int MostTracks = 512;
	const float BodyRadius = 18f;
	const float BodyHeight = 76f;
	// The highest an eye (or a weapon's muzzle) sits above the feet
	const float EyeReach = 80f;
	// Host frames the shooter's own position may lag behind its claims, on top of the ping
	const double OriginLag = 0.15;
	const double MostPing = 1.0;
	// Third-person cameras: the longest camera offset believed, and the step along the shot looked at
	const float MostCameraReach = 512f;
	const float CameraStep = 16f;

	// After the host hitched, where players were is not what it recorded: positions aren't judged for this long
	const double HitchSeconds = 2;

	Dictionary<Guid, CAnticheatShotTrack> _tracks = new Dictionary<Guid, CAnticheatShotTrack>();

	public override string Id() => "shots";
	public override string Title() => "Shot validation";
	public override string Description() => "Hits that can't have happened: fired from somewhere the shooter wasn't, beyond the gun's range, through walls, harder or faster than the gun shoots, or on a spot the victim had already left (backtrack).";

	public override void Define()
	{
		Setting( "origin", "integer", "Origin slack (units)", "How far a claimed shot may start from where the shooter could have been within their ping.", 8, 512, "64", "48", "32", false );
		Setting( "range", "integer", "Range slack (units)", "How far past the gun's range a hit may land.", 0, 1024, "128", "64", "32", false );
		Setting( "walls", "bool", "Walls stop shots", "Refuse hits whose path from the claimed origin crosses the map's walls. Off by default: addon guns may shoot through walls by design.", 0, 0, "false", "false", "false", false );
		Setting( "damage", "integer", "Damage slack (%)", "How much more than the gun's damage a hit may claim.", 0, 100, "10", "2", "0", false );
		Setting( "rewind", "integer", "Rewind beyond ping (ms)", "How far back past the shooter's ping a hit may still match where the victim was.", 50, 1000, "350", "250", "150", false );
		Setting( "walls.slack", "integer", "Wall slack (units)", "How deep into a wall a hit may land, for bullets grazing corners.", 0, 64, "24", "12", "6", true );
		Setting( "rate.burst", "integer", "Extra trigger pulls", "Claims that queue up and arrive together; added to what the fire rate allows.", 0, 20, "4", "3", "2", true );
		Setting( "rate.window", "number", "Fire rate window (s)", "Count trigger pulls (even misses) and landed hits separately against each full-check gun's firing delay.", 0.5, 10, "2", "2", "2", true );
		Setting( "rewind.reach", "integer", "Body slack (units)", "How far from the victim's body a hit may land when matching where they were.", 0, 128, "32", "24", "16", true );
		Setting( "melee", "integer", "Melee reach (units)", "The longest a melee hit may reach from its claimed origin.", 64, 512, "200", "160", "140", true );
	}

	// Count actual attack events separately from pellets. Only Full guns promise that PrimaryDelay describes
	// their volleys. Use the simulation clock, like the weapon cooldown, not real seconds on a sped-up server.
	public override void OnAttack( Connection player, BaseCombatWeapon weapon )
	{
		if ( player is null || player.IsHost || weapon is null || !weapon.UsesAmmo || !WeaponJudged( weapon.GameObject ) || !Watching( player ) ) return;
		var track = Track( player, weapon );
		var now = Time.Now;
		var window = Number( "rate.window" );
		var burst = (int)Number( "rate.burst" );
		var delay = weapon.PrimaryDelay;
		if ( !track.Fired( now, window, delay, burst, HostHitched( HitchSeconds ) ) || track.BlockUntil > now ) return;
		var allowed = CAnticheatShotTrack.AllowedPellets( window, delay, 1, burst );
		var facts = new CAnticheatFacts()
			.Text( "weapon", WeaponKey( weapon.GameObject ) )
			.Add( "trigger pulls", track.Pulls )
			.Add( "allowed", allowed )
			.Add( "window (s)", window )
			.Add( "seconds between shots", delay );
		if ( FlagWith( player, $"fired {track.Pulls} times in {window} s, the gun allows {allowed} including burst slack", facts.Json() ) )
			track.BlockUntil = now + Math.Min( window, 0.5 );
	}

	public override void OnDamaging( Component.IDamageable.DamageEvent e )
	{
		var info = e.DamageInfo;
		if ( info is null || e.Cancelled || info.Weapon is null || !info.Weapon.IsValid() || (info.Tags is not null && info.Tags.Has( "explosion" )) ) return;
		var weapon = info.Weapon.GetComponent<BaseCombatWeapon>( true );
		// Only a weapon a player's machine controls sends claims; the host's own hits (seats, NPCs) are its own
		var shooter = weapon is null ? null : weapon.Network.Owner;
		if ( shooter is null || shooter.IsHost || WeaponExempt( info.Weapon ) || !Watching( shooter ) ) return;
		var now = RealTime.Now;
		var rewind = Math.Clamp( (double)shooter.Ping / 1000.0, 0.0, MostPing ) + Number( "rewind" ) / 1000.0;
		var melee = info.Tags is not null && info.Tags.Has( "melee" );
		// Addon projectiles and beams can override range, damage and impact time on each shot.
		var known = WeaponJudged( info.Weapon );
		var judged = !melee && known;
		var facts = new CAnticheatFacts();
		// The origin only for the judged guns (melee too): an addon gun's hit may start at its projectile, flame or
		// beam, far from the shooter (live server, 2026-12-16: every origin flag with evidence was such a gun's). And
		// never just after the host hitched: where the shooter was then is not what the host recorded
		var hitched = HostHitched( HitchSeconds );
		var track = judged && !hitched ? Track( shooter, weapon ) : null;
		if ( track is not null && track.BlockUntil > Time.Now )
		{
			e.Cancelled = true;
			return;
		}

		var reason = !hitched && known ? Origin( shooter, weapon, info, now, rewind, facts ) : null;
		// Lag also puts a shot a little off where the shooter was, or on a spot the victim just left: hints
		var strength = reason is null ? Strength() : "hint";
		if ( reason is null )
			reason = (known ? Range( weapon, info, melee, facts ) : null)
				?? Walls( info, e.Victim, facts )
				?? (judged ? Damage( weapon, info, facts ) : null)
				?? (track is not null && weapon.PrimaryDelay > 0 ? Rate( track, weapon, info, Time.Now, facts ) : null);
		if ( reason is null && !hitched && known )
		{
			reason = Rewound( e.Victim, info, now, rewind, facts );
			strength = "hint";
		}

		if ( reason is null ) return;
		facts.Text( "weapon", info.Weapon.Name );
		facts.Add( "ping (ms)", (double)shooter.Ping );
		if ( FlagAs( shooter, reason, facts.Json(), strength ) ) e.Cancelled = true;
	}

	// The claimed origin within reach of the shooter's eyes somewhere in the last ping
	// A third-person camera fires from behind the eyes (Sandbox: the controller's CameraOffset, 96 units back), along
	// the shot: the claimed origin is fine when some point of the shot's first CameraOffset units is where the
	// shooter could have been
	string Origin( Connection shooter, BaseCombatWeapon weapon, DamageInfo info, double now, double rewind, CAnticheatFacts facts )
	{
		var history = History( shooter ) as CAnticheatHistory;
		if ( history is null || history.Ticks < 2 ) return null;
		var slack = (float)Number( "origin" );
		var o = info.Origin;
		var along = (info.Position - o).Normal;
		var controller = weapon.GameObject.Root.Components.Get<PlayerController>( FindMode.EverythingInSelfAndDescendants );
		var reach = controller is null ? 0f : Math.Min( controller.CameraOffset.Length, MostCameraReach );
		var gap = CAnticheatHistory.NoGap;
		for ( float t = 0; t <= reach + CameraStep && gap > 0; t += CameraStep )
		{
			var p = o + along * Math.Min( t, reach );
			gap = Math.Min( gap, history.Gap( now - rewind - OriginLag, now, p.x, p.y, p.z, BodyRadius + slack, EyeReach + slack ) );
		}

		if ( gap <= 0 || gap >= CAnticheatHistory.NoGap ) return null;
		facts.Add( "origin off by (units)", Math.Round( gap + slack ) );
		facts.Add( "allowed (units)", slack );
		facts.Add( "camera reach (units)", Math.Round( reach ) );
		return $"shot claimed from {Math.Round( gap + slack )} units away from where they were (allowed {slack})";
	}

	string Range( BaseCombatWeapon weapon, DamageInfo info, bool melee, CAnticheatFacts facts )
	{
		var distance = info.Origin.Distance( info.Position );
		var limit = melee ? Number( "melee" ) : weapon.Ballistics.Range + Number( "range" );
		if ( distance <= limit ) return null;
		facts.Add( "distance (units)", Math.Round( distance ) );
		facts.Add( "limit (units)", Math.Round( limit ) );
		return $"hit {Math.Round( distance )} units away, beyond the {(melee ? "melee reach" : "gun's range")} of {Math.Round( limit )}";
	}

	// The map's walls between the claimed origin and the hit (props, doors and players don't count)
	string Walls( DamageInfo info, GameObject victim, CAnticheatFacts facts )
	{
		if ( Number( "walls" ) < 0.5 ) return null;
		var trace = Game.ActiveScene.Trace.Ray( info.Origin, info.Position )
			.IgnoreDynamic()
			.WithoutTags( "player", "playercontroller", "trigger", "playerclip", "ragdoll" );
		if ( victim is not null && victim.IsValid() ) trace = trace.IgnoreGameObjectHierarchy( victim.Root );
		var result = trace.Run();
		if ( !result.Hit ) return null;
		var depth = result.EndPosition.Distance( info.Position );
		if ( depth <= Number( "walls.slack" ) ) return null;
		var wall = result.GameObject is null ? "the world" : result.GameObject.Name;
		facts.Text( "wall", wall );
		facts.Add( "wall to hit (units)", Math.Round( depth ) );
		return $"hit through a wall ({wall}, {Math.Round( depth )} units before the hit)";
	}

	// The engine sums a volley's pellets that hit one victim into one hit (VM, 2026-12-06: an honest shotgun volley
	// at 400 units claimed 16 = 2 pellets of 8), so one hit may carry every pellet of a trigger pull
	string Damage( BaseCombatWeapon weapon, DamageInfo info, CAnticheatFacts facts )
	{
		var own = weapon.Ballistics.Damage;
		var pellets = Math.Max( 1, weapon.Ballistics.Pellets );
		var limit = own * pellets * (1.0 + Number( "damage" ) / 100.0) + 0.01;
		if ( info.Damage <= limit ) return null;
		facts.Add( "claimed damage", Math.Round( info.Damage * 10.0 ) / 10.0 );
		facts.Add( "gun's damage", Math.Round( own * 10.0 ) / 10.0 );
		facts.Add( "pellets a shot", pellets );
		return pellets == 1
			? $"claimed {Math.Round( info.Damage, 1 )} damage in one hit, the gun does {Math.Round( own, 1 )}"
			: $"claimed {Math.Round( info.Damage, 1 )} damage in one hit, the gun's {pellets} pellets do {Math.Round( own * pellets, 1 )}";
	}

	// Pellets landed in the window against what the gun's fire rate allows
	string Rate( CAnticheatShotTrack track, BaseCombatWeapon weapon, DamageInfo info, double now, CAnticheatFacts facts )
	{
		var direction = (info.Position - info.Origin).Normal;
		var angles = Rotation.LookAt( direction ).Angles();
		track.Hit( now, angles.yaw, angles.pitch );
		var window = Number( "rate.window" );
		var landed = track.PelletsSince( now - window );
		var config = weapon.Ballistics;
		var allowed = CAnticheatShotTrack.AllowedPellets( window, weapon.PrimaryDelay, config.Pellets, (int)Number( "rate.burst" ) );
		if ( landed <= allowed ) return null;
		facts.Add( "pellets landed", landed );
		facts.Add( "allowed", allowed );
		facts.Add( "seconds between shots", weapon.PrimaryDelay );
		return $"{landed} hits in {window} s, the gun's fire rate allows {allowed}";
	}

	CAnticheatShotTrack Track( Connection shooter, BaseCombatWeapon weapon )
	{
		var key = weapon.GameObject.Id;
		if ( !_tracks.ContainsKey( key ) || _tracks[key].ShooterId != shooter.Id )
		{
			if ( _tracks.Count >= MostTracks && !_tracks.ContainsKey( key ) )
			{
				var oldest = Guid.Empty;
				var earliest = double.MaxValue;
				foreach ( var candidate in _tracks.Keys )
				{
					if ( _tracks[candidate].UsedAt >= earliest ) continue;
					earliest = _tracks[candidate].UsedAt;
					oldest = candidate;
				}
				_tracks.Remove( oldest );
			}
			var fresh = new CAnticheatShotTrack();
			fresh.ShooterId = shooter.Id;
			_tracks[key] = fresh;
		}
		var track = _tracks[key];
		track.UsedAt = RealTime.Now;
		return track;
	}

	// A hit on a player must match where they were within the shooter's ping (and the rewind allowance)
	string Rewound( GameObject victim, DamageInfo info, double now, double rewind, CAnticheatFacts facts )
	{
		if ( victim is null || !victim.IsValid() || victim.Root.Components.Get<PlayerController>() is null ) return null;
		var owner = victim.Root.Network.Owner;
		var history = owner is null ? null : History( owner ) as CAnticheatHistory;
		if ( history is null || history.Ticks < 2 ) return null;
		var reach = (float)Number( "rewind.reach" );
		var p = info.Position;
		var gap = history.Gap( now - rewind, now, p.x, p.y, p.z, BodyRadius + reach, BodyHeight + reach );
		if ( gap <= 0 || gap >= CAnticheatHistory.NoGap ) return null;
		var ago = history.TouchedAgo( now, p.x, p.y, p.z, BodyRadius + reach, BodyHeight + reach );
		facts.Add( "hit off the victim by (units)", Math.Round( gap ) );
		facts.Add( "allowed rewind (ms)", Math.Round( rewind * 1000.0 ) );
		facts.Add( "victim was there (ms ago)", ago < 0 ? -1.0 : Math.Round( ago * 1000.0 ) );
		return ago < 0
			? $"hit {owner.DisplayName} {Math.Round( gap )} units from anywhere they were in the last {Math.Round( rewind * 1000.0 )} ms"
			: $"hit {owner.DisplayName} where they were {Math.Round( ago * 1000.0 )} ms ago (allowed {Math.Round( rewind * 1000.0 )} ms)";
	}

	public override void OnLeave( Connection player )
	{
		var gone = new List<Guid>();
		foreach ( var key in _tracks.Keys )
			if ( _tracks[key].ShooterId == player.Id ) gone.Add( key );
		for ( int i = 0; i < gone.Count; i++ ) _tracks.Remove( gone[i] );
	}
}
