/// <summary>Recent combat for the Kills log. No history follows a player into another life.</summary>
public sealed class SuperuserCombat
{
	const int Capacity = 512;
	const double Idle = 30;
	List<SuperuserFight> _pairs = new List<SuperuserFight>();

	public void Hit( string actor, string target, double now, double damage, Vector3 from, Vector3 to )
	{
		if ( actor is null || target is null || actor == target || !(damage > 0) ) return;
		var pair = Find( actor, target, now );
		if ( pair is null )
		{
			if ( _pairs.Count >= Capacity )
			{
				var oldest = 0;
				for ( int i = 1; i < _pairs.Count; i++ )
					if ( _pairs[i].Last < _pairs[oldest].Last ) oldest = i;
				_pairs.RemoveAt( oldest );
			}
			pair = new SuperuserFight( actor, target, now, from, to );
			_pairs.Add( pair );
		}
		pair.Hit( actor, now, damage );
	}

	SuperuserFight Find( string actor, string target, double now )
	{
		for ( int i = _pairs.Count - 1; i >= 0; i-- )
		{
			var pair = _pairs[i];
			if ( now < pair.Last || now - pair.Last > Idle ) _pairs.RemoveAt( i );
			else if ( (pair.First == actor && pair.Other == target) || (pair.First == target && pair.Other == actor) ) return pair;
		}
		return null;
	}

	public string Finish( string killer, string victim, double now, Vector3 from, Vector3 to )
	{
		var pair = Find( killer, victim, now );
		Forget( victim );
		return pair is null ? "killed" : pair.Describe( killer, now, from, to );
	}

	public void Forget( string id )
	{
		for ( int i = _pairs.Count - 1; i >= 0; i-- )
			if ( _pairs[i].First == id || _pairs[i].Other == id ) _pairs.RemoveAt( i );
	}
}
