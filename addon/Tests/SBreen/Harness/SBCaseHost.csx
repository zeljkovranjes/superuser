public sealed class SBCaseHost : SBHost
{
	string _output;

	public static string Catalog()
	{
		var entries = new List<string>();
		foreach ( var line in SBCompiler.Signatures() )
		{
			var at = line.IndexOf( '(' );
			if ( at < 1 ) continue;
			var name = line.StartsWith( "on(\"" ) ? line.Substring( 4, line.IndexOf( "\")" ) - 4 ) : line.Substring( 0, at );
			var spec = SBCatalog.Find( name );
			if ( spec is not null && spec.Signature == line ) entries.Add( name );
		}
		return string.Join( "\n", entries );
	}

	public static string Evaluate( string expression )
	{
		var program = SBCompiler.Compile( "module \"massprobe\" {} on(\"start\")() { print(" + expression + "); }" );
		var host = new SBCaseHost();
		SBVm.Run( program.Events[0], new Dictionary<string, SBValue>(), host );
		if ( host._output is null ) throw new Exception( "No scalar result." );
		return host._output;
	}

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		if ( name.StartsWith( "math." ) ) return SBMath.Call( name, args );
		if ( name.StartsWith( "space." ) ) return SBSpaceValues.Call( name, args );
		if ( name.StartsWith( "text." ) ) return SBDataText.Call( name, args );
		if ( name != "print" ) return base.Call( name, args, named );
		_output = args[0].Text;
		return null;
	}
}
