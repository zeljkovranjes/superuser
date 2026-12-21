/// <summary>Immutable contact view of a validated record. Keep the old view through exit callbacks.</summary>
public sealed class SBContactRow
{
	public string Id;
	public string Name;
	public string Author;
	public string Shape;
	public string Snapshot;
	public SBContactVolume Volume;
	public List<SBValue> Kinds = new List<SBValue>();
	List<JsonObject> _configs = new List<JsonObject>();
	Dictionary<string, HashSet<string>> _lists = new Dictionary<string, HashSet<string>>();

	public SBContactRow( JsonObject row, string author, string snapshot )
	{
		Snapshot = snapshot;
		Author = author;
		Id = row["id"].GetValue<string>();
		Name = row["name"].GetValue<string>();
		Shape = row["shape"].GetValue<string>();
		if ( Shape != "" ) Volume = new SBContactVolume( Shape );
		var parts = (JsonArray)row["parts"];
		for ( int i = 0; i < parts.Count; i++ )
		{
			var part = (JsonObject)parts[i];
			if ( !part["enabled"].GetValue<bool>() ) continue;
			Kinds.Add( SBDataValue.Text( part["type"].GetValue<string>() ) );
			_configs.Add( (JsonObject)part["config"] );
		}
	}

	public string Value( int part, string key )
	{
		var config = _configs[part];
		return config.ContainsKey( key ) ? config[key].GetValue<string>() : "";
	}

	public string Lookup( string kind, string key )
	{
		for ( var i = 0; i < Kinds.Count; i++ ) if ( Kinds[i].Text == kind ) return Value( i, key );
		return "";
	}

	static string Token( string value )
	{
		var token = value.Trim().Replace( '\\', '/' ).ToLowerInvariant();
		if ( token.EndsWith( ".vmdl_c" ) || token.EndsWith( ".prefab_c" ) ) return token.Substring( 0, token.Length - 2 );
		return token;
	}

	// Cache by field value, never an arbitrary script-supplied key. A folder-qualified entry
	// is exact; only a bare list entry can match equivalent names in several folders.
	public HashSet<string> Tokens( string text )
	{
		if ( !_lists.ContainsKey( text ) ) _lists[text] = ParseTokens( text );
		return _lists[text];
	}

	public static HashSet<string> ParseTokens( string text )
	{
		var set = new HashSet<string>();
		foreach ( var item in text.Split( ',' ) )
		{
			var token = Token( item );
			if ( token != "" ) set.Add( token );
		}
		return set;
	}

	public bool Matches( string text, string value ) => text != "" && InSet( Tokens( text ), value );

	// The picker saves the registered type. Manual entries may use its short, spaced name.
	// Keep the namespace: allowing a stock mode must not authorize an unrelated addon.
	public bool MatchesTool( string text, string type )
	{
		if ( text == "" || string.IsNullOrEmpty( type ) ) return false;
		var items = Tokens( text.Replace( " ", "" ) );
		return items.Contains( Token( type ) ) || items.Contains( SuperuserPropProtectionBlocklist.ExemptionKey( type ) );
	}

	public static bool InSet( HashSet<string> set, string value )
	{
		if ( string.IsNullOrEmpty( value ) || set.Count == 0 ) return false;
		var token = Token( value );
		if ( set.Contains( token ) ) return true;
		if ( !token.EndsWith( ".vmdl" ) && !token.EndsWith( ".prefab" ) && !token.EndsWith( ".sent" ) ) return false;
		var file = token.Substring( token.LastIndexOf( '/' ) + 1 );
		return set.Contains( file ) || set.Contains( file.Substring( 0, file.LastIndexOf( '.' ) ) );
	}

	// Only a local, player-permitted notification or signal. A command with targets, an administrative
	// action even on a dead branch, or management access must never borrow a visitor's authority.
	static bool SafeBody( List<SBNode> nodes )
	{
		if ( nodes is null ) return true;
		foreach ( var node in nodes )
		{
			if ( node.Op == "host" && node.Library == 0 )
			{
				var name = node.Name;
				if ( !name.StartsWith( "player." ) && !name.StartsWith( "text." ) && !name.StartsWith( "math." )
					&& !name.StartsWith( "settings." ) && name != "game.jailed" && name != "logs.record" && name != "hooks.emit"
					&& name != "hud.notify" && name != "hud.banner" && name != "chat.sendTo" && name != "chat.span"
					&& name != "space.position" && name != "command.reject" && name != "records.enabled" && name != "records.at"
					&& name != "records.name" && name != "records.count" && name != "records.id" && name != "records.shape"
					&& name != "records.find" && name != "records.center" && name != "records.current" ) return false;
			}
			if ( !SafeBody( node.Children ) || !SafeBody( node.Body ) || !SafeBody( node.Otherwise ) ) return false;
		}
		return true;
	}

	public static bool SafeCommand( SBHandler handler, string management, string value )
	{
		if ( handler.Perm == management || handler.Immunity || handler.PropAction != "" || value.Length > 256 ) return false;
		if ( handler.Args.Count > 1 || handler.Args.Count == 1 && handler.Args[0].Type != "string" || handler.Args.Count == 0 && value != "" ) return false;
		foreach ( var c in value ) if ( char.IsControl( c ) || c == '\\' || c == '\'' || c == '"' || c == ';' || c == '|' || c == '&' ) return false;
		return SafeBody( handler.Body );
	}
}
