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
		if ( string.IsNullOrEmpty( owner ) ) return;
		_owners ??= new Dictionary<string, int>();
		var total = _owners.ContainsKey( owner ) ? _owners[owner] + 1 : 1;
		_owners[owner] = total;
		if ( total > Most ) { Owner = owner; Most = total; }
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
		foreach ( var cell in _cells.Values ) if ( cell.Hot ) result.Add( cell );
		result.Sort( ( a, b ) => b.Count - a.Count );
		return result;
	}
}
