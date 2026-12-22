/// <summary>Immutable once installed. Dynamic script lookups require the open set; compiled plans never do.</summary>
public sealed class SBPublicKeys
{
	public bool Dynamic, Body, Properties, Ranks, Buddy;
	public bool Team, Weapon, MaxHealth, Playtime, Role, Roles, Rank, Labels;
	public float Far;
	public int Hot;
	public readonly HashSet<string> Names = new HashSet<string>();
	public readonly HashSet<string> Publications = new HashSet<string>();

	public bool Has( string key ) => Dynamic || Names.Contains( key );
	public bool Number( int index ) => (Hot & (1 << index)) != 0;
	public bool Uses( HashSet<string> fields )
	{
		if ( Dynamic ) return true;
		foreach ( var field in fields ) if ( Names.Contains( field ) ) return true;
		return false;
	}

	public void All()
	{
		Dynamic = Body = Properties = Ranks = Buddy = true;
		Team = Weapon = MaxHealth = Playtime = Role = Roles = Rank = Labels = true;
		Hot = 255;
		Far = float.MaxValue;
	}

	public void Add( string key )
	{
		if ( key == "" || key == "clear" || key == "distance" || key == "aimed" || !Names.Add( key ) ) return;
		var index = SBPublicRow.Index( key );
		if ( index >= 0 ) Hot |= 1 << index;
		if ( key == "role" ) Ranks = Role = true;
		if ( key == "roles" ) Ranks = Roles = true;
		if ( key == "rank" ) Ranks = Rank = true;
		if ( key == "team" ) Team = true;
		if ( key == "weapon" ) Weapon = true;
		if ( key == "maxHealth" ) MaxHealth = true;
		if ( key == "playtime" ) Playtime = true;
		if ( key == "prefixName" || key == "styledName" || key == "styledLabel" ) Labels = true;
		if ( key == "buddy" ) Buddy = true;
		if ( key.Contains( ':' ) ) Publications.Add( key );
		if ( key.Contains( '.' ) || key == "stamina" || key == "maxHealth" || key == "team" || key == "weapon" || index >= 0 && index != SBPublicRow.Ping ) Properties = Body = true;
	}

	public void Include( SBPublicKeys other )
	{
		if ( other.Dynamic ) { All(); return; }
		foreach ( var key in other.Names ) Add( key );
		Far = Math.Max( Far, other.Far );
	}
}
