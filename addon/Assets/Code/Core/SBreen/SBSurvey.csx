/// <summary>
/// A rough outline of fixed surroundings: a square grid of floors, each with the walls around it. Rows are
/// "x,y,z,step,size,first" and then nodes. A node lists floors as "height" plus walls as side, distance and top.
/// </summary>
public sealed class SBSurvey
{
	public const int Step = 48;
	public const int MaximumSize = 48;
	public const int MaximumLayers = 5;
	/// <summary>Wall heights worth telling apart.</summary>
	public static readonly int[] Tops = new int[] { 72, 112, 176, 304, 512 };
	public double X;
	public double Y;
	public double Z;
	public int Size;
	/// <summary>Per node: floor heights relative to Z, lowest last.</summary>
	public List<int>[] Floors;
	/// <summary>Per node and floor: eight numbers, distance in tenths of a step and top index for each side, or -1.</summary>
	public List<int[]>[] Walls;

	public SBSurvey( double x, double y, double z, int size )
	{
		X = x;
		Y = y;
		Z = z;
		Size = size;
		Floors = new List<int>[size * size];
		Walls = new List<int[]>[size * size];
	}

	string Node( int index )
	{
		var floors = Floors[index];
		if ( floors is null ) return "";
		var text = "";
		for ( int i = 0; i < floors.Count; i++ )
		{
			text += (i == 0 ? "" : "+") + SuperuserArgumentParser.Whole( floors[i] );
			var walls = Walls[index][i];
			for ( int side = 0; side < 4; side++ )
				if ( walls[side * 2] >= 0 ) text += "abcd"[side].ToString() + walls[side * 2] + walls[side * 2 + 1];
		}
		return text;
	}

	public List<string> Write()
	{
		var rows = new List<string>();
		var text = new StringBuilder();
		for ( int i = 0; i < Floors.Length; i++ )
		{
			var node = Node( i );
			if ( text.Length > 0 && text.Length + node.Length + 1 > SBVm.MaximumText ) { rows.Add( text.ToString() ); text.Clear(); }
			if ( text.Length == 0 ) text.Append( SBGeometry.Point( X, Y, Z ) ).Append( "," + Step + "," + Size + "," + i );
			text.Append( ";" ).Append( node );
		}
		if ( text.Length > 0 ) rows.Add( text.ToString() );
		return rows;
	}

	void Fill( int index, string node )
	{
		Floors[index] = new List<int>();
		Walls[index] = new List<int[]>();
		foreach ( var part in node.Split( '+' ) )
		{
			var at = part.IndexOfAny( new char[] { 'a', 'b', 'c', 'd' } );
			var height = at < 0 ? part : part.Substring( 0, at );
			if ( Floors[index].Count >= MaximumLayers || !SuperuserArgumentParser.IsNumber( height ) ) return;
			var walls = new int[] { -1, 0, -1, 0, -1, 0, -1, 0 };
			for ( int i = at; at >= 0 && i + 2 < part.Length; i += 3 )
			{
				var side = part[i] - 'a';
				var far = part[i + 1] - '0';
				var top = part[i + 2] - '0';
				if ( side < 0 || side > 3 || far < 0 || far > 9 || top < 0 || top >= Tops.Length ) return;
				walls[side * 2] = far;
				walls[side * 2 + 1] = top;
			}
			Floors[index].Add( (int)SuperuserArgumentParser.ReadNumber( height ) );
			Walls[index].Add( walls );
		}
	}

	/// <summary>Null when the stream holds no complete outline.</summary>
	public static SBSurvey Read( SBArchiveStream stream )
	{
		SBSurvey survey = null;
		for ( int i = 0; stream is not null && i < stream.Count; i++ )
		{
			var nodes = stream.At( i ).Split( ';' );
			var head = nodes[0].Split( ',' );
			if ( head.Length != 6 ) return null;
			foreach ( var number in head ) if ( !SuperuserArgumentParser.IsNumber( number ) ) return null;
			var size = (int)SuperuserArgumentParser.ReadNumber( head[4] );
			var first = (int)SuperuserArgumentParser.ReadNumber( head[5] );
			if ( size < 2 || size > MaximumSize || head[3] != SuperuserArgumentParser.Whole( Step ) || first < 0 || first + nodes.Length - 1 > size * size ) return null;
			survey ??= new SBSurvey( SuperuserArgumentParser.ReadNumber( head[0] ), SuperuserArgumentParser.ReadNumber( head[1] ), SuperuserArgumentParser.ReadNumber( head[2] ), size );
			if ( survey.Size != size ) return null;
			for ( int j = 1; j < nodes.Length; j++ ) if ( nodes[j] != "" ) survey.Fill( first + j - 1, nodes[j] );
		}
		return survey;
	}

	/// <summary>The floor of a node a person could step to from this height, or null.</summary>
	public int? Floor( int x, int y, int height )
	{
		if ( x < 0 || y < 0 || x >= Size || y >= Size || Floors[y * Size + x] is null ) return null;
		int? best = null;
		foreach ( var floor in Floors[y * Size + x] )
			if ( Math.Abs( floor - height ) <= Step * 5 / 4 && (best is null || Math.Abs( floor - height ) < Math.Abs( best.Value - height )) ) best = floor;
		return best;
	}
}
