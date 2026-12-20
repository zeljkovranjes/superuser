/// <summary>The compiler, persisted documents and remote edits share the same string-value grammar.</summary>
public sealed class SBRecordField
{
	public string Id;
	public string Label;
	public string Kind;
	public string Initial;
	public string Options;
	public float Min => (float)_minimum;
	public float Max => (float)_maximum;
	double _minimum;
	double _maximum;
	HashSet<string> _choices;

	public SBRecordField( SBViewWire node )
	{
		Id = node.Arg( "id", 1, "" );
		Label = SBRecordSchema.Label( node, "label", 2 );
		Kind = node.Arg( "kind", 3, "" );
		Initial = node.Arg( "initial", 4, null );
		Options = node.Arg( "options", 5, "" );
		var low = node.Arg( "min", 6, null );
		var high = node.Arg( "max", 7, null );
		if ( !SBParser.IsId( Id ) || Initial is null ) throw new Exception( "An attribute needs a local key and initial value." );
		if ( Kind == "number" )
		{
			_minimum = Number( low ?? "0" );
			_maximum = Number( high ?? "100" );
			if ( _minimum < -1000000 || _maximum > 1000000 || Min >= Max ) throw new Exception( "Use increasing bounds between -1000000 and 1000000." );
		}
		else if ( low is not null || high is not null ) throw new Exception( "Only number attributes accept bounds." );
		if ( Kind == "select" )
		{
			_choices = new HashSet<string>();
			foreach ( var option in Options.Split( '|' ) )
				if ( !SBRecordSchema.ShortText( option ) || !_choices.Add( option ) || _choices.Count > 32 )
					throw new Exception( "Use 1–32 distinct options separated by |." );
		}
		else if ( Kind == "assets" )
		{
			if ( Options != "models" && Options != "prefabs" && Options != "weapons" && Options != "entities" ) throw new Exception( "Choose an asset catalog." );
		}
		else if ( Options != "" && !(Kind == "list" && Options == "registered_tools") ) throw new Exception( "Unsupported attribute options." );
		Validate( Initial );
	}

	static double Number( string text )
	{
		if ( !SuperuserArgumentParser.IsNumber( text ) ) throw new Exception( "Use a plain decimal number." );
		return SuperuserArgumentParser.ReadNumber( text );
	}

	static bool Sound( string path )
	{
		if ( path == "" ) return true;
		if ( path.Length > 256 || !path.EndsWith( ".sound" ) || path.StartsWith( "/" ) || path.Contains( ".." ) || path.Contains( "//" ) ) return false;
		foreach ( var c in path )
			if ( !(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_' || c == '-' || c == '/' || c == '.') ) return false;
		return true;
	}

	static bool ListValue( string text )
	{
		if ( text == "" ) return true;
		if ( text.Length > 4096 || text.Contains( ';' ) ) return false;
		var seen = new HashSet<string>();
		foreach ( var item in text.Split( ',' ) )
			if ( item == "" || item.Trim() != item || SBChatText.Clean( item, 256 ) != item || !seen.Add( item ) || seen.Count > 64 ) return false;
		return true;
	}

	public void Validate( string text )
	{
		if ( Kind == "number" )
		{
			var number = Number( text );
			if ( number >= _minimum && number <= _maximum ) return;
		}
		else if ( Kind == "text" && SBChatText.Clean( text, 512 ) == text ) return;
		else if ( Kind == "toggle" && (text == "true" || text == "false") ) return;
		else if ( Kind == "color" && text.Length == 7 && SuperuserPrefixColor.ParseHex( text ) >= 0 ) return;
		else if ( Kind == "select" && _choices.Contains( text ) ) return;
		else if ( Kind == "sound" && Sound( text ) ) return;
		else if ( (Kind == "list" || Kind == "assets") && ListValue( text ) ) return;
		throw new Exception( "Invalid " + Kind + " value for " + Label + "." );
	}
}
