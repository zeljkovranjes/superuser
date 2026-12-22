/// <summary>One cell is 128 world units. The centre is the mean position, not the grid origin.</summary>
public sealed class SUPerfCell
{
	public Vector3 Sum;
	public int Count;
	public int Fast;
	public int Tested;
	public int Deep;
	public string Owner = "";
	public int Most;
	public List<Vector3> Keys;
	Dictionary<string, int> _owners;
	public Vector3 Center => Sum / Count;
	public int Minimum = 5;
	public double Speed = 750;
	public bool Hot => Count >= Minimum || Fast >= 2 || Deep > 0;

	public void Include( Vector3 position, double speed, string owner )
	{
		Sum += position;
		Count++;
		if ( speed >= Speed ) Fast++;
		if ( !string.IsNullOrEmpty( owner ) ) AddOwner( owner, 1 );
	}

	public void Merge( Vector3 key, SUPerfCell other )
	{
		Keys ??= new List<Vector3>();
		Keys.Add( key );
		Sum += other.Sum;
		Count += other.Count;
		Fast += other.Fast;
		Tested += other.Tested;
		Deep += other.Deep;
		if ( other._owners is not null ) foreach ( var id in other._owners.Keys ) AddOwner( id, other._owners[id] );
	}

	void AddOwner( string owner, int count )
	{
		_owners ??= new Dictionary<string, int>();
		var total = _owners.ContainsKey( owner ) ? _owners[owner] + count : count;
		_owners[owner] = total;
		if ( total > Most ) { Owner = owner; Most = total; }
		else if ( total == Most && Owner != owner ) Owner = "";
	}
}

public sealed class SUPerfGrid
{
	public const int Limit = 1024;
	Dictionary<Vector3, SUPerfCell> _cells = new Dictionary<Vector3, SUPerfCell>();
	public bool Limited;
	public int Minimum = 5;
	public double Speed = 750;
	public static Vector3 Key( Vector3 at ) => new Vector3( MathF.Floor( at.x / 128f ), MathF.Floor( at.y / 128f ), MathF.Floor( at.z / 128f ) );
	public void Include( Vector3 position, double speed, string owner )
	{
		var key = Key( position );
		if ( !_cells.ContainsKey( key ) )
		{
			if ( _cells.Count == Limit ) { Limited = true; return; }
			_cells[key] = new SUPerfCell { Minimum = Minimum, Speed = Speed };
		}
		_cells[key].Include( position, speed, owner );
	}

	public void Probe( Vector3 key, bool deep )
	{
		if ( !_cells.ContainsKey( key ) ) return;
		var cell = _cells[key];
		cell.Tested++;
		if ( deep ) cell.Deep++;
	}

	public List<SUPerfCell> Hot()
	{
		var result = new List<SUPerfCell>();
		// Merge neighbours whose centres are actually close, not every occupied adjacent cell.
		var seen = new HashSet<Vector3>();
		foreach ( var key in _cells.Keys )
		{
			if ( seen.Contains( key ) ) continue;
			var group = new SUPerfCell { Minimum = Minimum };
			group.Merge( key, _cells[key] );
			seen.Add( key );
			for ( int i = 0; i < group.Keys.Count; i++ )
			{
				var from = group.Keys[i];
				var center = _cells[from].Center;
				for ( int x = -1; x <= 1; x++ )
				for ( int y = -1; y <= 1; y++ )
				for ( int z = -1; z <= 1; z++ )
				{
					var next = from + new Vector3( x, y, z );
					if ( !_cells.ContainsKey( next ) || seen.Contains( next ) || (_cells[next].Center - center).Length > 128 ) continue;
					seen.Add( next );
					group.Merge( next, _cells[next] );
				}
			}
			if ( group.Hot ) result.Add( group );
		}
		result.Sort( ( a, b ) => b.Count - a.Count );
		return result;
	}
}
