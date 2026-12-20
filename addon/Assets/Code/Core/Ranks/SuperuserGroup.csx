/// <summary>
/// A rank: an id, parent groups it inherits from, an immunity level (0-99; owners are 100) and exact permission
/// entries. `owner` is reserved: owners come from the owner list, never from a group.
/// </summary>
public sealed class SuperuserGroup
{
	public const int MaximumImmunity = 99;
	public const int MaximumParents = 16;
	public const int MaximumDisplayNameLength = 48;
	public const string OwnerId = "owner";

	public string Id { get; private set; }
	/// <summary>Optional presentation only. Membership, inheritance, permissions and settings always use Id.</summary>
	public string DisplayName { get; private set; } = "";
	public string ColorHex { get; private set; } = "";
	public int Immunity { get; private set; }
	public SuperuserPermissionEntries Permissions { get; private set; }

	List<string> _parents = new List<string>();
	int _edits;

	/// <summary>Changes to the definition, including its presentation (for <see cref="SuperuserRanks.Revision"/>).</summary>
	public int Changes => _edits + Permissions.Changes;

	public SuperuserGroup( string id, int immunity )
	{
		if ( !SuperuserKey.IsValid( id ) || id == OwnerId ) throw new Exception( $"Group id '{id}' must be a lowercase key other than '{OwnerId}'." );
		SetImmunity( immunity );
		Id = id;
		Permissions = new SuperuserPermissionEntries();
	}

	public static bool ValidDisplayName( string name ) => name == "" || (name is not null && name.Length <= MaximumDisplayNameLength
		&& SuperuserModerationRecord.IsReason( name ) && !name.Contains( "\u2028" ) && !name.Contains( "\u2029" ));

	public static bool ValidColorHex( string color )
	{
		if ( color == "" ) return true;
		if ( color is null || color.Length != 7 || color[0] != '#' ) return false;
		for ( var i = 1; i < color.Length; i++ )
		{
			var c = color[i];
			if ( !(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f') && !(c >= 'A' && c <= 'F') ) return false;
		}
		return true;
	}

	public void SetAppearance( string name, string color )
	{
		if ( !ValidDisplayName( name ) ) throw new Exception( $"A rank name must be at most {MaximumDisplayNameLength} visible characters." );
		if ( !ValidColorHex( color ) ) throw new Exception( "A rank color must be #rrggbb or empty." );
		var hex = color.ToLowerInvariant();
		if ( name == DisplayName && hex == ColorHex ) return;
		DisplayName = name;
		ColorHex = hex;
		_edits++;
	}

	public void SetImmunity( int immunity )
	{
		if ( immunity < 0 || immunity > MaximumImmunity ) throw new Exception( $"Immunity must be 0-{MaximumImmunity}." );
		Immunity = immunity;
		_edits++;
	}

	/// <summary>Inherits another group's entries and immunity. The ranks check that it exists and that no cycle forms.</summary>
	public SuperuserGroup Inherit( string parentId )
	{
		if ( !SuperuserKey.IsValid( parentId ) || parentId == OwnerId || parentId == Id ) throw new Exception( $"Group '{Id}' can't inherit '{parentId}'." );
		if ( _parents.Contains( parentId ) ) return this;
		if ( _parents.Count >= MaximumParents ) throw new Exception( $"Group '{Id}' has more than {MaximumParents} parents." );
		_parents.Add( parentId );
		_edits++;
		return this;
	}

	public void RemoveParent( string parentId )
	{
		if ( _parents.Remove( parentId ) ) _edits++;
	}

	public SuperuserGroup Allow( string permission )
	{
		Permissions.Set( permission, SuperuserPermissionEffect.Allow );
		return this;
	}

	public SuperuserGroup Deny( string permission )
	{
		Permissions.Set( permission, SuperuserPermissionEffect.Deny );
		return this;
	}

	/// <summary>The direct parents, in the order added (a copy).</summary>
	public List<string> Parents() => _parents.ToList();
}
