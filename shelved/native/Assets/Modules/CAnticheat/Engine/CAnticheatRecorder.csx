/// <summary>
/// Host-only replay tracks keyed by connection, not Steam ID or body. The regular evidence pass supplies the
/// controllers; attacks and damage arrive independently and are recorded before the checks can freeze a clip.
/// </summary>
public sealed class CAnticheatRecorder
{
	Dictionary<Guid, CAnticheatRecording> _tracks = new Dictionary<Guid, CAnticheatRecording>();
	CAnticheatWeaponView _view;
	public bool Enabled { get; set; } = true;

	// As with the weapon catalog, the Sandbox adapter only exists when those scripts are loaded.
	static CAnticheatWeaponView FindView()
	{
		foreach ( var type in TypeLibrary.GetTypes<CAnticheatWeaponView>() )
		{
			var name = type.ToString();
			if ( name == "CAnticheatWeaponView" ) continue;
			var view = TypeLibrary.Create<CAnticheatWeaponView>( name );
			if ( view is not null ) return view;
		}

		return new CAnticheatWeaponView();
	}

	CAnticheatRecording Track( Guid id )
	{
		if ( _tracks.ContainsKey( id ) ) return _tracks[id];
		if ( _tracks.Count >= CAnticheatEvidence.MostPlayers && !FreeStale() ) return null;
		if ( _view is null ) _view = FindView();
		var track = new CAnticheatRecording();
		_tracks[id] = track;
		return track;
	}

	// A disappearing body may still have been sampled once after OnLeave. Don't let those orphaned rings
	// lock out new arrivals forever on a long-running server.
	bool FreeStale()
	{
		var cutoff = RealTime.NowDouble - CAnticheatEvidence.StaleSeconds;
		foreach ( var id in _tracks.Keys )
		{
			if ( _tracks[id].LastSeen >= cutoff ) continue;
			Forget( id );
			return true;
		}

		return false;
	}

	public void Sample( CAnticheatModule module, Connection owner, PlayerController controller, double now, Vector3 feet, Angles eyes, bool grounded )
	{
		var track = Track( owner.Id );
		if ( track is not null ) track.Sample( module, _view, controller, now, feet, eyes, grounded );
	}

	public void Died( GameObject victim )
	{
		if ( !Enabled ) return;
		if ( victim is null || !victim.IsValid() ) return;
		var owner = victim.Network.Owner;
		if ( owner is not null && _tracks.ContainsKey( owner.Id ) ) _tracks[owner.Id].Died( victim, RealTime.NowDouble );
	}

	public void Attack( Connection owner, BaseCombatWeapon weapon, Ray aim )
	{
		if ( !Enabled ) return;
		var config = weapon.Ballistics;
		var far = aim.Position + aim.Forward * config.Range;
		if ( !CAnticheatClipBuffer.Point( aim.Position ) || !CAnticheatClipBuffer.Point( far ) || !float.IsFinite( config.Radius ) ) return;
		var track = Track( owner.Id );
		if ( track is null ) return;
		var now = RealTime.NowDouble;
		var trace = weapon.Scene.Trace.Ray( aim.Position, far );
		var result = _view.Filter( weapon, trace ).Radius( config.Radius ).UseHitboxes().Run();
		track.Trace( now, aim.Position, result.EndPosition, false );
	}

	public void Hit( Connection owner, Vector3 origin, Vector3 position )
	{
		if ( !Enabled ) return;
		var track = Track( owner.Id );
		if ( track is not null ) track.Trace( RealTime.NowDouble, origin, position, true );
	}

	public void Incident( Connection player, string check, double at )
	{
		if ( Enabled && player is not null && _tracks.ContainsKey( player.Id ) ) _tracks[player.Id].Buffer.Events.Flag( at, check );
	}

	public void Wound( GameObject victim, Connection attacker )
	{
		if ( !Enabled ) return;
		if ( victim is null || !victim.IsValid() ) return;
		var controller = victim.Components.Get<PlayerController>( FindMode.EnabledInSelfAndAncestors );
		if ( controller is null ) return;
		var owner = controller.GameObject.Network.Owner;
		if ( owner is null || owner == attacker || !_tracks.ContainsKey( owner.Id ) ) return;
		_tracks[owner.Id].Buffer.Events.Wound( RealTime.NowDouble, attacker.Id );
	}

	public string Freeze( Connection target )
	{
		if ( !Enabled || target is null || !_tracks.ContainsKey( target.Id ) ) return null;
		return CAnticheatReplayCast.Capture( _tracks, target, RealTime.NowDouble );
	}

	public void Forget( Guid id )
	{
		if ( !_tracks.ContainsKey( id ) ) return;
		_tracks[id].Detach();
		_tracks.Remove( id );
	}

	public void Clear()
	{
		foreach ( var track in _tracks.Values ) track.Detach();
		_tracks.Clear();
	}
}
