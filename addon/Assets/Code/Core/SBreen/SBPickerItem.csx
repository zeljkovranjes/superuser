/// <summary>Plain, bounded picker records. Metadata remains on the host, not in a view snapshot or setting value.</summary>
public static class SBPickerItem
{
	static readonly SBValue Empty = SBDataValue.Text( "" );
	static readonly SBValue Off = SBDataValue.Bool( false );
	static readonly SBValue NoTags = new SBValue( "set", "" ) { Items = new List<SBValue>() };

	public static string Type( string key )
	{
		if ( key == "disabled" ) return "bool";
		if ( key == "tags" ) return "set";
		return key == "id" || key == "label" || key == "subtitle" || key == "thumbnail" || key == "icon" || key == "category" || key == "badge" ? "string" : "";
	}

	public static SBValue Field( SBValue item, string key )
	{
		if ( key.StartsWith( "meta." ) )
		{
			if ( !item.Fields.ContainsKey( "meta" ) ) return Empty;
			var meta = item.Fields["meta"].Fields;
			var name = key.Substring( 5 );
			return meta.ContainsKey( name ) ? meta[name] : Empty;
		}
		if ( item.Fields.ContainsKey( key ) ) return item.Fields[key];
		return key == "disabled" ? Off : key == "tags" ? NoTags : Empty;
	}

	public static SBValue Make( string id, string label )
	{
		var value = new SBValue( "item", "" );
		value.Fields = new Dictionary<string, SBValue>();
		value.Fields["id"] = SBDataValue.Text( id );
		value.Fields["label"] = SBDataValue.Text( label );
		return value;
	}

	public static string Clean( string value, int max, bool required, string name )
	{
		if ( required && string.IsNullOrWhiteSpace( value ) || value.Length > max || SBChatText.Clean( value, max ) != value )
			throw new Exception( "Use single-line " + name + " text of up to " + max + " characters." );
		return value;
	}

	public static string Id( string id )
	{
		Clean( id, 256, true, "id" );
		if ( id != id.Trim() || id.Contains( ',' ) || id.Contains( ';' ) ) throw new Exception( "Use a trimmed picker ID without list separators." );
		return id;
	}

	public static void Check( SBValue item )
	{
		foreach ( var key in item.Fields.Keys )
		{
			var value = item.Fields[key];
			if ( key == "id" ) Id( value.Text );
			else if ( key == "tags" )
			{
				foreach ( var tag in value.Items ) Clean( tag.Text, 48, true, "tag" );
			}
			else if ( key == "meta" )
			{
				foreach ( var field in value.Fields.Values ) Clean( field.Text, 128, false, "meta" );
			}
			else if ( key != "disabled" ) Clean( value.Text, key == "label" ? 128 : key == "category" || key == "icon" ? 48 : key == "badge" ? 32 : 256, key == "label", key );
		}
	}

	public static void CheckList( List<SBValue> items )
	{
		var ids = new HashSet<string>();
		foreach ( var item in items )
		{
			Check( item );
			if ( !ids.Add( item.Fields["id"].Text.ToLowerInvariant() ) ) throw new Exception( "Picker IDs must be unique, ignoring case." );
		}
	}

	static bool Symbol( char c ) => c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_';

	public static string Icon( string name )
	{
		if ( name.Length > 48 ) return "";
		foreach ( var c in name ) if ( !Symbol( c ) ) return "";
		return name;
	}

	// Mounted image assets only. Never turn a script string into a network, file, package or generated texture URL.
	public static string Image( string path )
	{
		if ( path == "" || path.Length > 256 || path.Contains( ".." ) || path.Contains( "//" ) || path.StartsWith( "." ) || path.Contains( "/." ) ) return "";
		if ( path.StartsWith( "/" ) ) path = path.Substring( 1 );
		var lower = path.ToLowerInvariant();
		if ( !lower.EndsWith( ".png" ) && !lower.EndsWith( ".jpg" ) && !lower.EndsWith( ".jpeg" ) && !lower.EndsWith( ".webp" ) && !lower.EndsWith( ".vtex" ) ) return "";
		foreach ( var c in lower ) if ( !Symbol( c ) && c != '-' && c != '.' && c != '/' && c != ' ' ) return "";
		return path;
	}

	public static JsonObject Display( SBValue item, bool manual )
	{
		var row = new JsonObject();
		foreach ( var key in item.Fields.Keys )
		{
			if ( key == "meta" || key == "tags" ) continue;
			var value = item.Fields[key].Text;
			if ( key == "thumbnail" ) value = Image( value );
			if ( key == "icon" ) value = Icon( value );
			if ( key == "disabled" ) row[key] = JsonValue.Create( value == "true" );
			else if ( value != "" ) row[key] = JsonValue.Create( value );
		}
		if ( manual ) row["manual"] = JsonValue.Create( true );
		return row;
	}

	public static bool InTab( string tab, string category, bool selected ) => tab == "all" || (tab == "blocked" ? selected : tab == "allowed" ? !selected : category == tab);

	public static bool Matches( SBValue item, string query )
	{
		if ( query == "" || item.Fields["id"].Text.ToLowerInvariant().Contains( query ) || item.Fields["label"].Text.ToLowerInvariant().Contains( query )
			|| Field( item, "subtitle" ).Text.ToLowerInvariant().Contains( query ) ) return true;
		foreach ( var tag in Field( item, "tags" ).Items ) if ( tag.Text.ToLowerInvariant().Contains( query ) ) return true;
		return false;
	}
}
