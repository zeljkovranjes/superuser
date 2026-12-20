/// <summary>One entry in the closed sBreen ABI. A '?' is optional, '@' marks a named host option.</summary>
public sealed class SBSpec
{
	public string Name;
	public string Result;
	public string Context;
	public string Signature;
	public List<string> Keys = new List<string>();
	public List<string> Types = new List<string>();
	public List<bool> Required = new List<bool>();
	public int Positional;

	public SBSpec( string name, string parameters, string result, string context, string help )
	{
		Name = name;
		Result = result;
		Context = context;
		var label = context == "event" ? "on(\"" + name + "\")" : name;
		Signature = label + "(" + parameters.Replace( "@", "" ).Replace( " ", ", " ) + ")";
		if ( result != "void" ) Signature += " → " + result;
		Signature += " - " + help;
		if ( parameters == "" ) return;
		foreach ( var p in parameters.Split( ' ' ) )
		{
			var parts = p.Split( ':' );
			if ( !p.StartsWith( "@" ) ) Positional++;
			Keys.Add( parts[0].Replace( "@", "" ).Replace( "?", "" ) );
			Required.Add( !parts[0].EndsWith( "?" ) );
			Types.Add( parts[1] );
		}
	}
}
