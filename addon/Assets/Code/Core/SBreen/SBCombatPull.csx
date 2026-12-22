/// <summary>Engine-free trigger-pull resolver. Joins fired, damage and death in any order, merges pellets and resolves body zones.</summary>
public sealed class SBCombatPull
{
	public const int FlagShot = 1;
	public const int FlagHit = 2;
	public const int FlagKill = 4;
	public const int FlagOpening = 8;
	public const int FlagMoving = 16;
	public const int FlagAirborne = 32;
	public const int FlagThroughWorld = 64;
	public const int FlagExplosive = 128;

	public double Time;
	public string Shooter = "";
	public string WeaponId = "";
	public string WeaponName = "";
	public string Target = "";
	public int Zone = -1;
	public double Damage;
	public double Distance;
	public bool Moving;
	public bool Airborne;
	public double Turn;
	public bool ThroughWorld;
	public bool Kill;
	public bool Opening;
	public bool Explosive;
	public bool Shot;
	public double Ttk = -1.0;

	public int Flags => (Shot ? FlagShot : 0) | (Target != "" ? FlagHit : 0) | (Kill ? FlagKill : 0)
		| (Opening ? FlagOpening : 0) | (Moving ? FlagMoving : 0) | (Airborne ? FlagAirborne : 0)
		| (ThroughWorld ? FlagThroughWorld : 0) | (Explosive ? FlagExplosive : 0);

	public string Field( string name )
	{
		switch ( name )
		{
			case "shooter": return Shooter;
			case "weapon": return WeaponId;
			case "weaponName": return WeaponName;
			case "target": return Target;
			case "zone": return SBCombatPulls.ZoneName( Zone );
			case "damage": return SuperuserArgumentParser.Format( Damage );
			case "distance": return SuperuserArgumentParser.Format( Distance );
			case "turn": return SuperuserArgumentParser.Format( Turn );
			case "ttk": return SuperuserArgumentParser.Format( Ttk );
			case "moving": return Moving ? "true" : "false";
			case "airborne": return Airborne ? "true" : "false";
			case "throughWorld": return ThroughWorld ? "true" : "false";
			case "kill": return Kill ? "true" : "false";
			case "opening": return Opening ? "true" : "false";
			case "explosive": return Explosive ? "true" : "false";
			case "shot": return Shot ? "true" : "false";
			case "hit": return Target != "" ? "true" : "false";
			case "flags": return SuperuserArgumentParser.Whole( Flags );
			case "record":
				return SBDatasets.Pack( new List<string>
				{
					WeaponId, WeaponName, Target, SuperuserArgumentParser.Whole( Zone ),
					SuperuserArgumentParser.Format( Damage ), SuperuserArgumentParser.Format( Distance ),
					SuperuserArgumentParser.Format( Turn ), SuperuserArgumentParser.Format( Ttk ),
					SuperuserArgumentParser.Whole( Flags )
				} );
			default: return "";
		}
	}

	public double NumberField( string name )
	{
		switch ( name )
		{
			case "damage": return Damage;
			case "distance": return Distance;
			case "turn": return Turn;
			case "ttk": return Ttk;
			case "zone": return Zone;
			case "flags": return Flags;
			default: return 0.0;
		}
	}
}

public sealed class SBCombatPulls
{
	public const double SettleWindow = 0.10;
	public const double MatchShotWindow = 0.08;
	public const double MatchDamageFirstWindow = 0.06;
	public const double PelletWindow = 0.025;
	public const double DeathWindow = 0.25;
	public const double OpeningIdle = 2.0;
	public const double OpeningAfterKill = 0.5;
	public const double EngageTtl = 6.0;
	public const int MaxPending = 512;
	public const int MaxReady = 2048;
	public const int MaxShooters = 256;
	public const int MaxEngagements = 512;

	sealed class PendingPull
	{
		public double OpenedAt;
		public double HitTime;
		public string Shooter = "";
		public string WeaponId = "";
		public string WeaponName = "";
		public string Target = "";
		public bool Shot;
		public bool HasHit;
		public double Damage;
		public double Distance;
		public double DistanceWeight;
		public bool Moving;
		public bool Airborne;
		public double Turn;
		public bool ThroughWorld;
		public bool Kill;
		public bool Opening;
		public bool Explosive;
		public double Ttk = -1.0;
		public double[] ZoneDamage = new double[9];
		public int FirstZone = -1;
	}

	sealed class ShooterState
	{
		public string LastWeapon = "";
		public double LastShotAt = -1000.0;
		public bool LastWasKill;
	}

	sealed class EngageState
	{
		public string Attacker = "";
		public string Victim = "";
		public double StartAt;
		public double LastAt;
	}

	List<PendingPull> _pending = new List<PendingPull>();
	List<SBCombatPull> _ready = new List<SBCombatPull>();
	Dictionary<string, ShooterState> _shooters = new Dictionary<string, ShooterState>();
	Dictionary<string, EngageState> _engagements = new Dictionary<string, EngageState>();
	double _lastPrune;

	public int ReadyCount => _ready.Count;
	public int PendingCount => _pending.Count;

	static readonly string[] ZoneNames = new[] { "head", "neck", "chest", "stomach", "left_arm", "right_arm", "left_leg", "right_leg", "other" };

	public static string ZoneName( int zone ) => zone >= 0 && zone < ZoneNames.Length ? ZoneNames[zone] : "";

	public static int ResolveZone( string bone, IEnumerable<string> tags )
	{
		if ( tags is not null )
		{
			var fromTags = ClassifyTokens( tags );
			if ( fromTags >= 0 && fromTags < 8 ) return fromTags;
		}
		if ( !string.IsNullOrEmpty( bone ) )
		{
			var fromBone = ClassifySingle( bone );
			if ( fromBone >= 0 && fromBone < 8 ) return fromBone;
		}
		return 8;
	}

	static int ClassifyTokens( IEnumerable<string> items )
	{
		bool left = false, right = false, arm = false, leg = false, head = false, neck = false, stomach = false, chest = false;
		foreach ( var raw in items )
		{
			if ( string.IsNullOrEmpty( raw ) ) continue;
			ScanText( raw, ref left, ref right, ref arm, ref leg, ref head, ref neck, ref stomach, ref chest );
		}
		return PickZone( left, right, arm, leg, head, neck, stomach, chest );
	}

	static int ClassifySingle( string raw )
	{
		bool left = false, right = false, arm = false, leg = false, head = false, neck = false, stomach = false, chest = false;
		ScanText( raw, ref left, ref right, ref arm, ref leg, ref head, ref neck, ref stomach, ref chest );
		return PickZone( left, right, arm, leg, head, neck, stomach, chest );
	}

	static int PickZone( bool left, bool right, bool arm, bool leg, bool head, bool neck, bool stomach, bool chest )
	{
		if ( head ) return 0;
		if ( neck ) return 1;
		if ( arm && left && !right ) return 4;
		if ( arm && right && !left ) return 5;
		if ( leg && left && !right ) return 6;
		if ( leg && right && !left ) return 7;
		if ( stomach ) return 3;
		if ( chest ) return 2;
		return 8;
	}

	static void ScanText( string raw, ref bool left, ref bool right, ref bool arm, ref bool leg, ref bool head, ref bool neck, ref bool stomach, ref bool chest )
	{
		var lower = raw.ToLowerInvariant();
		if ( lower == "spine_0" || lower == "spine0" ) { stomach = true; return; }
		if ( lower == "spine_1" || lower == "spine_2" || lower == "spine1" || lower == "spine2" ) { chest = true; return; }
		var start = 0;
		var len = lower.Length;
		while ( start < len )
		{
			while ( start < len && IsSep( lower[start] ) ) start++;
			if ( start >= len ) break;
			var end = start;
			while ( end < len && !IsSep( lower[end] ) ) end++;
			var tok = lower.Substring( start, end - start );
			start = end;
			if ( tok == "left" || tok == "l" ) { left = true; continue; }
			if ( tok == "right" || tok == "r" ) { right = true; continue; }
			if ( tok == "head" || tok == "headshot" || tok == "skull" || tok == "face" || tok == "jaw" ) { head = true; continue; }
			if ( tok == "neck" ) { neck = true; continue; }
			if ( tok == "arm" || tok == "hand" || tok == "shoulder" || tok == "elbow" || tok == "forearm" || tok == "wrist" || tok == "clavicle" || tok == "upperarm" || tok == "lowerarm" || tok == "finger" ) { arm = true; continue; }
			if ( tok == "leg" || tok == "foot" || tok == "thigh" || tok == "calf" || tok == "knee" || tok == "ankle" || tok == "shin" || tok == "toe" ) { leg = true; continue; }
			if ( tok == "stomach" || tok == "abdomen" || tok == "belly" || tok == "pelvis" || tok == "hip" || tok == "waist" || tok == "groin" || tok == "spine0" ) { stomach = true; continue; }
			if ( tok == "chest" || tok == "torso" || tok == "thorax" || tok == "ribs" || tok == "back" || tok == "upperbody" || tok == "spine" || tok == "spine1" || tok == "spine2" ) { chest = true; continue; }
			if ( tok.Contains( "head" ) ) head = true;
			else if ( tok.Contains( "neck" ) ) neck = true;
			else if ( tok.Contains( "arm" ) || tok.Contains( "hand" ) || tok.Contains( "clavicle" ) || tok.Contains( "shoulder" ) ) arm = true;
			else if ( tok.Contains( "leg" ) || tok.Contains( "foot" ) || tok.Contains( "thigh" ) || tok.Contains( "calf" ) || tok.Contains( "shin" ) ) leg = true;
			else if ( tok.Contains( "pelvis" ) || tok.Contains( "stomach" ) || tok.Contains( "abdomen" ) ) stomach = true;
			else if ( tok.Contains( "chest" ) || tok.Contains( "torso" ) || tok.Contains( "spine" ) ) chest = true;
		}
	}

	static bool IsSep( char c ) => c == ' ' || c == '_' || c == '-' || c == '.' || c == '/' || c == ':';

	public static bool IsExplosive( string weaponId, string weaponName, IEnumerable<string> tags )
	{
		if ( tags is not null )
		{
			foreach ( var raw in tags )
			{
				if ( string.IsNullOrEmpty( raw ) ) continue;
				var t = raw.ToLowerInvariant();
				if ( t == "blast" || t == "explosion" || t == "explosive" || t == "burn" || t == "fire" || t == "grenade" || t == "rocket" || t.Contains( "explos" ) || t.Contains( "blast" ) ) return true;
			}
		}
		if ( MatchesExplosiveName( weaponId ) || MatchesExplosiveName( weaponName ) ) return true;
		return false;
	}

	static bool MatchesExplosiveName( string text )
	{
		if ( string.IsNullOrEmpty( text ) ) return false;
		var s = text.ToLowerInvariant();
		return s.Contains( "rpg" ) || s.Contains( "rocket" ) || s.Contains( "grenade" ) || s.Contains( "explos" )
			|| s.Contains( "launcher" ) || s.Contains( "mortar" ) || s.Contains( "c4" ) || s.Contains( "slam" ) || s.Contains( "frag" );
	}

	ShooterState Shooter( string id )
	{
		if ( _shooters.ContainsKey( id ) ) return _shooters[id];
		if ( _shooters.Count >= MaxShooters ) _shooters.Clear();
		var state = new ShooterState();
		_shooters[id] = state;
		return state;
	}

	bool ComputeOpening( ShooterState state, string weaponId, double now )
	{
		var opening = state.LastShotAt < -500.0
			|| state.LastWeapon != weaponId
			|| (now - state.LastShotAt) >= OpeningIdle
			|| (state.LastWasKill && (now - state.LastShotAt) >= OpeningAfterKill);
		state.LastWeapon = weaponId;
		state.LastShotAt = now;
		state.LastWasKill = false;
		return opening;
	}

	static string CleanWeaponId( string id, string name, bool explosive )
	{
		if ( !string.IsNullOrEmpty( id ) ) return SBChatText.Clean( id, 128 );
		if ( explosive ) return "explosive";
		if ( !string.IsNullOrEmpty( name ) ) return SBChatText.Clean( name, 128 );
		return "unknown";
	}

	static string CleanWeaponName( string id, string name, bool explosive )
	{
		if ( !string.IsNullOrEmpty( name ) ) return SBChatText.Clean( name, 64 );
		if ( explosive ) return "Explosive";
		if ( !string.IsNullOrEmpty( id ) ) return SBChatText.Clean( id, 64 );
		return "Unknown";
	}

	public void RecordShot( double now, string shooter, string weaponId, string weaponName, bool explosive, bool moving, bool airborne, double turnDeg )
	{
		if ( string.IsNullOrEmpty( shooter ) ) return;
		var exp = explosive || IsExplosive( weaponId, weaponName, null );
		var wid = CleanWeaponId( weaponId, weaponName, exp );
		var wname = CleanWeaponName( weaponId, weaponName, exp );
		var turn = double.IsFinite( turnDeg ) && turnDeg >= 0.0 ? turnDeg : 0.0;

		// Attach to an existing damage-first pull (e.g. Damage -> Death -> Fired on one-shot kill).
		for ( int i = 0; i < _pending.Count; i++ )
		{
			var p = _pending[i];
			if ( p.Shooter != shooter || p.WeaponId != wid || p.Shot ) continue;
			if ( now - p.OpenedAt > MatchDamageFirstWindow || p.OpenedAt - now > MatchDamageFirstWindow ) continue;
			p.Shot = true;
			p.Explosive |= exp;
			if ( p.WeaponName == "" || p.WeaponName == "Unknown" ) p.WeaponName = wname;
			if ( !p.Moving && moving ) p.Moving = true;
			if ( !p.Airborne && airborne ) p.Airborne = true;
			if ( turn > p.Turn ) p.Turn = turn;
			return;
		}

		if ( _pending.Count >= MaxPending ) FinalizeIndex( 0 );
		var state = Shooter( shooter );
		var opening = ComputeOpening( state, wid, now );
		_pending.Add( new PendingPull
		{
			OpenedAt = now,
			HitTime = now,
			Shooter = shooter,
			WeaponId = wid,
			WeaponName = wname,
			Shot = true,
			Moving = moving,
			Airborne = airborne,
			Turn = turn,
			Opening = opening,
			Explosive = exp
		} );
	}

	public void RecordDamage( double now, string shooter, string weaponId, string weaponName, string victim, double amount, string bone, IEnumerable<string> tags, double distance, bool explosive, bool moving, bool airborne, double turnDeg, bool throughWorld )
	{
		if ( string.IsNullOrEmpty( shooter ) || !double.IsFinite( amount ) || amount <= 0.0 ) return;
		var exp = explosive || IsExplosive( weaponId, weaponName, tags );
		var wid = CleanWeaponId( weaponId, weaponName, exp );
		var wname = CleanWeaponName( weaponId, weaponName, exp );
		var isPlayer = !string.IsNullOrEmpty( victim ) && victim != shooter;
		var zone = isPlayer ? ResolveZone( bone, tags ) : -1;
		var dist = double.IsFinite( distance ) && distance >= 0.0 ? distance : 0.0;
		var turn = double.IsFinite( turnDeg ) && turnDeg >= 0.0 ? turnDeg : 0.0;

		if ( isPlayer ) TouchEngagement( shooter, victim, now );

		PendingPull target = null;

		// 1. Prefer oldest fired-but-unhit pull for (shooter, weaponId) so two bullets in one frame match 1-to-1.
		for ( int i = 0; i < _pending.Count; i++ )
		{
			var p = _pending[i];
			if ( p.Shooter != shooter || p.WeaponId != wid || !p.Shot || p.HasHit ) continue;
			if ( now - p.OpenedAt > MatchShotWindow || p.OpenedAt - now > MatchShotWindow ) continue;
			target = p;
			break;
		}

		// 2. Otherwise merge pellets onto the most recent hit pull within the pellet window.
		if ( target is null )
		{
			for ( int i = _pending.Count - 1; i >= 0; i-- )
			{
				var p = _pending[i];
				if ( p.Shooter != shooter || p.WeaponId != wid || !p.HasHit ) continue;
				if ( now - p.HitTime > PelletWindow || p.HitTime - now > PelletWindow ) continue;
				if ( isPlayer && p.Target != "" && p.Target != victim ) continue;
				target = p;
				break;
			}
		}

		// 3. Otherwise open a damage-first pull (one-shot kill before Fired, or projectile/explosive hit without Fired).
		if ( target is null )
		{
			if ( _pending.Count >= MaxPending ) FinalizeIndex( 0 );
			var state = Shooter( shooter );
			var opening = ComputeOpening( state, wid, now );
			target = new PendingPull
			{
				OpenedAt = now,
				HitTime = now,
				Shooter = shooter,
				WeaponId = wid,
				WeaponName = wname,
				Shot = false,
				Moving = moving,
				Airborne = airborne,
				Turn = turn,
				Opening = opening,
				Explosive = exp
			};
			_pending.Add( target );
		}

		target.HasHit = true;
		target.HitTime = now;
		target.Explosive |= exp;
		if ( isPlayer )
		{
			target.Target = victim;
			target.Damage += amount;
			if ( dist > 0.0 )
			{
				target.Distance += dist * amount;
				target.DistanceWeight += amount;
			}
			if ( zone >= 0 && zone < 9 )
			{
				target.ZoneDamage[zone] += amount;
				if ( target.FirstZone < 0 ) target.FirstZone = zone;
			}
			target.ThroughWorld |= throughWorld;
		}
		if ( moving ) target.Moving = true;
		if ( airborne ) target.Airborne = true;
		if ( turn > target.Turn ) target.Turn = turn;
	}

	public void RecordDeath( double now, string victim, string killer, string weaponId, string weaponName, string bone, IEnumerable<string> tags, bool explosive )
	{
		if ( string.IsNullOrEmpty( victim ) ) return;
		var exp = explosive || IsExplosive( weaponId, weaponName, tags );
		var wid = string.IsNullOrEmpty( weaponId ) ? "" : CleanWeaponId( weaponId, weaponName, exp );
		var ttk = ConsumeEngagement( killer, victim, now );

		if ( !string.IsNullOrEmpty( killer ) && killer != victim )
		{
			if ( _shooters.ContainsKey( killer ) ) _shooters[killer].LastWasKill = true;

			// Attach kill to matching pending pull WITHOUT closing it, so a trailing Fired still joins.
			PendingPull match = null;
			for ( int i = _pending.Count - 1; i >= 0; i-- )
			{
				var p = _pending[i];
				if ( p.Shooter != killer || p.Target != victim ) continue;
				if ( now - p.HitTime > DeathWindow ) continue;
				if ( wid != "" && p.WeaponId != wid ) continue;
				match = p;
				break;
			}
			if ( match is null )
			{
				for ( int i = _pending.Count - 1; i >= 0; i-- )
				{
					var p = _pending[i];
					if ( p.Shooter != killer || p.Target != victim ) continue;
					if ( now - p.HitTime > DeathWindow ) continue;
					match = p;
					break;
				}
			}
			if ( match is not null )
			{
				match.Kill = true;
				match.Explosive |= exp;
				if ( ttk >= 0.0 ) match.Ttk = ttk;
				ClearVictimEngagements( victim );
				return;
			}

			// Fallback: death with no preceding damage event (e.g. instant kill outside damage hook).
			if ( _pending.Count >= MaxPending ) FinalizeIndex( 0 );
			var finalWid = CleanWeaponId( weaponId, weaponName, exp );
			var finalName = CleanWeaponName( weaponId, weaponName, exp );
			var state = Shooter( killer );
			var opening = ComputeOpening( state, finalWid, now );
			state.LastWasKill = true;
			var zone = ResolveZone( bone, tags );
			var pNew = new PendingPull
			{
				OpenedAt = now,
				HitTime = now,
				Shooter = killer,
				WeaponId = finalWid,
				WeaponName = finalName,
				Target = victim,
				Shot = false,
				HasHit = true,
				Kill = true,
				Opening = opening,
				Explosive = exp,
				Ttk = ttk >= 0.0 ? ttk : 0.0,
				FirstZone = zone
			};
			pNew.ZoneDamage[zone] = 1.0;
			_pending.Add( pNew );
		}
		ClearVictimEngagements( victim );
	}

	void TouchEngagement( string attacker, string victim, double now )
	{
		var key = attacker + "\u001f" + victim;
		if ( _engagements.ContainsKey( key ) )
		{
			var e = _engagements[key];
			if ( now - e.LastAt > EngageTtl ) e.StartAt = now;
			e.LastAt = now;
			return;
		}
		if ( _engagements.Count >= MaxEngagements ) PruneEngagements( now );
		if ( _engagements.Count >= MaxEngagements ) _engagements.Clear();
		_engagements[key] = new EngageState { Attacker = attacker, Victim = victim, StartAt = now, LastAt = now };
	}

	double ConsumeEngagement( string attacker, string victim, double now )
	{
		if ( string.IsNullOrEmpty( attacker ) ) return -1.0;
		var key = attacker + "\u001f" + victim;
		if ( !_engagements.ContainsKey( key ) ) return 0.0;
		var e = _engagements[key];
		_engagements.Remove( key );
		if ( now - e.LastAt > EngageTtl ) return 0.0;
		return Math.Max( 0.0, now - e.StartAt );
	}

	void ClearVictimEngagements( string victim )
	{
		if ( _engagements.Count == 0 ) return;
		List<string> drop = null;
		foreach ( var key in _engagements.Keys )
			if ( _engagements[key].Victim == victim ) (drop ??= new List<string>()).Add( key );
		if ( drop is not null ) foreach ( var k in drop ) _engagements.Remove( k );
	}

	void PruneEngagements( double now )
	{
		if ( _engagements.Count == 0 ) return;
		List<string> drop = null;
		foreach ( var key in _engagements.Keys )
			if ( now - _engagements[key].LastAt > EngageTtl ) (drop ??= new List<string>()).Add( key );
		if ( drop is not null ) foreach ( var k in drop ) _engagements.Remove( k );
	}

	public void Step( double now )
	{
		for ( int i = 0; i < _pending.Count; )
		{
			if ( now - _pending[i].OpenedAt >= SettleWindow ) FinalizeIndex( i );
			else i++;
		}
		if ( now - _lastPrune >= 5.0 )
		{
			_lastPrune = now;
			PruneEngagements( now );
		}
	}

	public void FlushAll()
	{
		while ( _pending.Count > 0 ) FinalizeIndex( 0 );
	}

	void FinalizeIndex( int index )
	{
		var p = _pending[index];
		_pending.RemoveAt( index );
		if ( !p.Shot && p.Target == "" ) return;
		var zone = -1;
		if ( p.Target != "" )
		{
			var bestDmg = -1.0;
			var bestZone = p.FirstZone >= 0 ? p.FirstZone : 8;
			for ( int z = 0; z < 9; z++ )
			{
				if ( p.ZoneDamage[z] > bestDmg )
				{
					bestDmg = p.ZoneDamage[z];
					bestZone = z;
				}
			}
			zone = bestDmg > 0.0 ? bestZone : 8;
		}
		var dist = p.DistanceWeight > 0.0 ? p.Distance / p.DistanceWeight : 0.0;
		var record = new SBCombatPull
		{
			Time = p.OpenedAt,
			Shooter = p.Shooter,
			WeaponId = p.WeaponId,
			WeaponName = p.WeaponName,
			Target = p.Target,
			Zone = zone,
			Damage = Math.Round( p.Damage, 2 ),
			Distance = Math.Round( dist, 1 ),
			Moving = p.Moving,
			Airborne = p.Airborne,
			Turn = Math.Round( p.Turn, 1 ),
			ThroughWorld = p.ThroughWorld,
			Kill = p.Kill,
			Opening = p.Opening,
			Explosive = p.Explosive,
			Shot = p.Shot,
			Ttk = p.Kill ? Math.Round( Math.Max( 0.0, p.Ttk ), 3 ) : -1.0
		};
		if ( _ready.Count >= MaxReady ) _ready.RemoveAt( 0 );
		_ready.Add( record );
	}

	public int TakeBatch( List<SBCombatPull> dest, int maxCount )
	{
		dest.Clear();
		if ( _ready.Count == 0 || maxCount <= 0 ) return 0;
		var take = Math.Min( _ready.Count, maxCount );
		for ( int i = 0; i < take; i++ ) dest.Add( _ready[i] );
		_ready.RemoveRange( 0, take );
		return take;
	}

	public void ForgetPlayer( string playerId )
	{
		if ( string.IsNullOrEmpty( playerId ) ) return;
		_shooters.Remove( playerId );
		for ( int i = _pending.Count - 1; i >= 0; i-- )
		{
			if ( _pending[i].Shooter == playerId ) FinalizeIndex( i );
		}
		if ( _engagements.Count > 0 )
		{
			List<string> drop = null;
			foreach ( var key in _engagements.Keys )
				if ( _engagements[key].Attacker == playerId || _engagements[key].Victim == playerId ) (drop ??= new List<string>()).Add( key );
			if ( drop is not null ) foreach ( var k in drop ) _engagements.Remove( k );
		}
	}

	public void Clear()
	{
		_pending.Clear();
		_ready.Clear();
		_shooters.Clear();
		_engagements.Clear();
	}
}
