/// <summary>One source, filtered before counting or paging. No source text, setting values or players on the wire.</summary>
public sealed class SBStudioInventoryPage
{
	public const int Size = 20;
	public const int MaxQuery = 96;
	public const int Maximum = 32768;
	public List<string> Values = new List<string>();
	public Dictionary<string, string> Help = new Dictionary<string, string>();
	public int Total;
	public string Error = "";
	string _query;
	int _first;
	int _size;

	public static bool Remote( string group )
	{
		if ( group == "game.permissions" || group == "game.ranks" || group == "game.commands" || group == "game.settings" ) return true;
		if ( group == "game.addons" || group == "game.channels" || group == "pins" || group == "modules" ) return true;
		if ( group == "hooks" || group == "labels" || group == "slots" || group == "game.exports" ) return true;
		return group.StartsWith( "game.exports." ) && SBParser.IsId( group.Substring( 13 ) );
	}

	public string Group;
	public string Module;

	// Authorize the wire request before consulting any catalogue or counting any names.
	public static SBStudioInventoryPage Read( string rank, JsonObject input )
	{
		if ( rank != SuperuserGroup.OwnerId ) return null;
		var group = SuperuserJson.Text( input, "source", 64, "Studio" );
		if ( !Remote( group ) ) return null;
		var query = SuperuserJson.Text( input, "query", MaxQuery, "Studio" );
		var module = SuperuserJson.Text( input, "module", 48, "Studio" );
		if ( module != "" && !SBParser.IsId( module ) ) return null;
		var index = SuperuserJson.Long( input, "page", "Studio" );
		if ( index < 0 || index >= Maximum ) return null;
		return new SBStudioInventoryPage( group, query, (int)index ) { Module = module };
	}

	// A versioned reference has two choices: a compatible range, then an exact pin.
	public static int Capacity( string group ) => group == "hooks" || group == "labels" || group == "slots" || group == "modules"
		|| group.StartsWith( "game.exports" ) ? Size / 2 : Size;

	// on(...) merges live events with the complete catalogue; only the table pages that list.
	// A free string browsing the game's event source needs all the actual inventory pages.
	public int Pages( string source ) => source == "game.events" && Group == "game.events" ? 1 : Math.Max( 1, (Total + _size - 1) / _size );

	public SBStudioInventoryPage( string group, string query, int page )
	{
		Group = group;
		_size = Capacity( group );
		if ( page < 0 || page > (Maximum - 1) / _size || query.Length > MaxQuery ) throw new Exception( "Invalid inventory page." );
		_query = query.Trim();
		if ( _size < Size ) _query = _query.Replace( "+/", "/" ).TrimEnd( '+' );
		_first = page * _size;
	}

	public bool Add( string name, bool visible )
	{
		if ( !visible || string.IsNullOrEmpty( name ) || name.Length > 256 || Total >= Maximum ) return false;
		if ( _query != "" && name.IndexOf( _query, System.StringComparison.OrdinalIgnoreCase ) < 0 ) return false;
		var index = Total++;
		if ( index < _first || index >= _first + _size ) return false;
		Values.Add( name );
		return true;
	}

	public void Describe( string name, string description )
	{
		if ( !string.IsNullOrEmpty( description ) ) Help[name] = SBChatText.Clean( description, 160 );
	}

	public void Filter( List<string> names )
	{
		for ( int i = 0; i < names.Count && i < Maximum; i++ ) Add( names[i], true );
	}
}
