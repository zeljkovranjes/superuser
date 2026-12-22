public sealed class SBNode
{
	// Expressions and statements keep their source location for runtime failures.
	public SBToken Site;
	public string Op;
	public string Name;
	public string Key = "";
	public string Type;
	public string Constant;
	public SBValue Literal;
	public SBHandler Function;
	public int Height = 1;
	public int Library;
	public List<SBNode> Children;
	public List<SBNode> Body;
	public List<SBNode> Otherwise;

	public SBNode( SBToken site, string op, string name )
	{
		Site = site;
		Op = op;
		Name = name;
	}

	public void Add( SBNode child )
	{
		if ( child.Height >= 24 ) throw new Exception( Site.At + "Expression exceeds 24 levels." );
		if ( child.Height >= Height ) Height = child.Height + 1;
		if ( Children is null ) Children = new List<SBNode>();
		Children.Add( child );
	}
}
