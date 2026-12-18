/// <summary>One life, one pair. Only settled PvP hits count; armour can absorb the health loss.</summary>
public sealed class SuperuserFight
{
	public string First { get; private set; }
	public string Other { get; private set; }
	public double Last { get; private set; }
	double _start;
	Vector3 _origin;
	Vector3 _target;
	int _firstHits;
	int _otherHits;
	double _firstDamage;
	double _otherDamage;

	public SuperuserFight( string first, string other, double now, Vector3 origin, Vector3 target )
	{
		First = first;
		Other = other;
		_start = now;
		_origin = origin;
		_target = target;
	}

	public void Hit( string actor, double now, double damage )
	{
		Last = now;
		if ( actor == First )
		{
			_firstHits++;
			_firstDamage += damage;
		}
		else
		{
			_otherHits++;
			_otherDamage += damage;
		}
	}

	public string Describe( string killer, double now, Vector3 from, Vector3 to )
	{
		var first = killer == First ? "killer" : "victim";
		var response = _otherHits == 0 ? "one-sided" : "both hit";
		var length = Math.Round( now - _start, 1 );
		var start = $"{first} hit first at {Place( _origin )} → {Place( _target )}";
		var hits = $"first attacker: {Totals( _firstHits, _firstDamage )}; reply: {Totals( _otherHits, _otherDamage )}";
		return $"killed ({response}, {length}s; {start}; {hits}; kill at {Place( from )} → {Place( to )})";
	}

	static string Totals( int hits, double damage ) => hits + (hits == 1 ? " hit" : " hits") + " / " + Math.Round( damage ) + " damage";

	static string Place( Vector3 point ) => $"({Math.Round( point.x )}, {Math.Round( point.y )}, {Math.Round( point.z )})";
}
