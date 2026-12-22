/// <summary>One entry in the closed sBreen ABI. A '?' is optional, '@' marks a named host option.</summary>
public sealed class SBSpec
{
	public string Name;
	public string Result;
	public string Context;
	public string Since = SBProgram.Baseline;
	public int Library;
	public string Signature;
	public List<string> Keys = new List<string>();
	public List<string> Types = new List<string>();
	public List<string> Choices = new List<string>();
	public List<bool> Required = new List<bool>();
	public int Positional;

	public string Access()
	{
		if ( Context == "pure" ) return "Pure, no permissions";
		if ( Name == "ui.web_view" || Name == "ui.webView" ) return "Manifest: ui.web_view, trusted domains and player consent";
		if ( Name == "http.get" || Name == "http.head" ) return "Manifest: http.read, trusted public URL";
		if ( Context == "page" ) return "Joining player or command caller only";
		if ( Context == "command" ) return "Authorized command and host checks";
		if ( Context == "view" ) return "Declarative UI, local perm if set";
		if ( Context == "event" ) return "Event, no caller authority";
		if ( Name.StartsWith( "timers." ) || Name.StartsWith( "kv." ) || Name.StartsWith( "ledger." ) || Name.StartsWith( "buffer." ) ) return "Module-private, rate limited";
		return Context == "any" ? "Host policy" : Context + " only";
	}

	public SBSpec( string name, string parameters, string result, string context, string help )
	{
		Name = name;
		Result = result;
		Context = context;
		var label = context == "event" ? "on(\"" + name + "\")" : name;
		Signature = label + "(" + parameters.Replace( "@", "" ).Replace( " ", ", " ) + ")";
		if ( result != "void" ) Signature += " → " + result;
		Signature += " - " + help + " [" + Access() + "]";
		if ( parameters == "" ) return;
		foreach ( var p in parameters.Split( ' ' ) )
		{
			var parts = p.Split( ':' );
			if ( !p.StartsWith( "@" ) ) Positional++;
			Keys.Add( parts[0].Replace( "@", "" ).Replace( "?", "" ) );
			Required.Add( !parts[0].EndsWith( "?" ) );
			Types.Add( parts[1] );
			Choices.Add( SBStudioChoices.Source( name, context, Keys[Keys.Count - 1], parts[1] ) );
		}
	}
}
