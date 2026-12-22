/// <summary>Only the bounded manifest is decoded on arrival. Typed cells are staged one per
/// client tick; no session can see them until the complete message has validated.</summary>
public sealed class SBDesignPacket
{
	public JsonObject Header;
	public string Op;
	public bool Public;
	public List<string> Names, Refs;
	public Dictionary<string, SBDesign> Values;
	string[] _lines;
	int _next = 1;

	public SBDesignPacket( string text )
	{
		_lines = text.Split( '\n' );
		Header = SuperuserJson.Parse( _lines[0] );
		Op = SuperuserJson.Text( Header, "op", 10, "documents" );
		Public = Op == "live" || Op == "defaults" || Op == "settings";
		if ( Public || Op == "list" )
		{
			Names = SuperuserJson.Texts( Header, "names", SBDesignBook.MaxSaved, 40, "documents" );
			Values = new Dictionary<string, SBDesign>();
			if ( Public )
			{
				Refs = SuperuserJson.Texts( Header, "refs", SBDesignBook.MaxSaved + 2, 16, "documents" );
				if ( Refs.Count != Names.Count + (Header.ContainsKey( "shared" ) ? 2 : 1) || _lines.Length % 2 == 0 || _lines.Length > 1 + Refs.Count * 2 ) throw new Exception( "Incomplete publication." );
			}
			else if ( _lines.Length != Names.Count + 1 ) throw new Exception( "Incomplete saved list." );
		}
		else if ( _lines.Length != (Op == "save" || Header.ContainsKey( "copy" ) ? 2 : 1) ) throw new Exception( "Invalid document update." );
	}

	public bool Advance( SBDesignSchema schema )
	{
		if ( _next == _lines.Length ) return true;
		string key;
		if ( Public )
		{
			key = _lines[_next++];
			if ( !Refs.Contains( key ) ) throw new Exception( "Unexpected published document." );
		}
		else if ( Names is null )
		{
			key = SuperuserJson.Text( Header, "name", 40, "documents" );
			Values = new Dictionary<string, SBDesign>();
		}
		else
		{
			key = Names[_next - 1];
			if ( !SBDesignSchema.ValidName( key ) || SBDesignSchema.Taken( Values, key ) ) throw new Exception( "Invalid saved document name." );
		}
		Values.Add( key, schema.Read( _lines[_next], false ) );
		_lines[_next++] = null;
		return _next == _lines.Length;
	}
}
