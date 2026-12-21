/// <summary>Desired values are rebuilt on each visit, including the empty set. Pulse clocks belong to this spawn only.</summary>
public sealed class SBContactLease
{
	public SBContactPawn Pawn;
	public SBInstance Script;
	public float Walk = 1f;
	public float Run = 1f;
	public float Jump = 1f;
	public float Gravity = 1f;
	public bool BlockPush;
	public int Ghost;
	public float FrozenUntil;
	public SBContactRow FreezeIssuer;
	public int FreezeRevision;
	public Vector3 Anchor;
	public bool Inside;
	public float Health;
	public bool Kill;
	public bool Fire;
	public Guid Weapon;
	public bool Holster;
	float _dt;
	int _pulse;
	List<float> _elapsed;
	int _filters;
	List<string> _items;
	List<HashSet<string>> _tokens;
	List<bool> _except;

	public void Reset( float dt )
	{
		Inside = true;
		Walk = 1f;
		Run = 1f;
		Jump = 1f;
		Gravity = 1f;
		BlockPush = false;
		Ghost = 0;
		Health = 0f;
		Kill = false;
		Fire = false;
		Holster = false;
		Weapon = Guid.Empty;
		_filters = 0;
		_dt = Math.Clamp( dt, 0f, 0.5f );
		_pulse = 0;
		if ( dt == 0f && _elapsed is not null ) _elapsed.Clear();
	}

	public void Vital( float amount, float interval )
	{
		if ( !float.IsFinite( amount ) || MathF.Abs( amount ) > 1000f ) return;
		if ( interval == 0f ) Health += amount * _dt;
		else if ( interval >= 0.1f && interval <= 60f && _pulse < 64 )
		{
			_elapsed ??= new List<float>();
			if ( _elapsed.Count <= _pulse ) _elapsed.Add( 0f );
			var clock = _elapsed[_pulse] + _dt;
			var count = MathF.Floor( clock / interval );
			_elapsed[_pulse] = clock - count * interval;
			_pulse++;
			Health += amount * count;
		}
	}

	public void Motion( string axis, float value )
	{
		if ( !(value >= 0f && value <= 10f) ) return;
		if ( axis == "walk" ) Walk = value;
		else if ( axis == "run" ) Run = value;
		else if ( axis == "jump" ) Jump = value;
		else if ( axis == "gravity" ) Gravity = value;
	}

	// A bounded slot per call site in the current pass, not a cache keyed by untrusted history.
	public void Disarm( string items, bool except )
	{
		if ( items.Length > 4096 || _filters >= 64 ) throw new Exception( "Too many weapon filters." );
		_items ??= new List<string>();
		_tokens ??= new List<HashSet<string>>();
		_except ??= new List<bool>();
		if ( _items.Count <= _filters )
		{
			_items.Add( items );
			_tokens.Add( SBContactRow.ParseTokens( items ) );
			_except.Add( except );
		}
		else
		{
			if ( _items[_filters] != items )
			{
				_tokens[_filters] = SBContactRow.ParseTokens( items );
				_items[_filters] = items;
			}
			_except[_filters] = except;
		}
		_filters++;
	}

	public void Probe( BaseCombatWeapon weapon )
	{
		Weapon = Guid.Empty;
		Holster = false;
		Fire = false;
		if ( !Inside || weapon is null || !Script.Listens( "contact.attempt" ) ) return;
		Weapon = weapon.GameObject.Id;
		var path = SBGameExports.Path( weapon.GameObject );
		var hooks = Script.Contacts;
		Holster = hooks.Probe( Pawn.Owner, "weapon.equip", path );
		if ( !Script.Failed && !Holster ) Fire = hooks.Probe( Pawn.Owner, "weapon.fire", path );
		if ( !Script.Failed && !Holster && !Fire && weapon is Toolgun gun )
		{
			var mode = gun.GetCurrentMode();
			if ( mode is not null ) Fire = hooks.Probe( Pawn.Owner, "tool", mode.TypeDescription.ToString() );
		}
	}

	public bool Denies( string path )
	{
		for ( var i = 0; i < _filters; i++ )
		{
			var tokens = _tokens[i];
			var match = tokens.Contains( "*" ) || path != "" && SBContactRow.InSet( tokens, path );
			if ( match != _except[i] ) return true;
		}
		return false;
	}
}
