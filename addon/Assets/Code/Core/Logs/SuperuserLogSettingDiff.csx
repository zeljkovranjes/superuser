/// <summary>Presentation only. The raw audit line remains the source for search, copy and the inspector.</summary>
public sealed class SuperuserLogSettingDiff
{
	public string Key { get; private set; }
	public string Old { get; private set; }
	public string Value { get; private set; }

	// /set replies include either the ConVar name or a localized setting title followed by (key).
	// Older rows store only `key new was old`. Never guess a value from a command argument.
	public static SuperuserLogSettingDiff Read( string text )
	{
		if ( string.IsNullOrEmpty( text ) || text.Contains( '\n' ) || text.Contains( '\r' ) ) return null;
		const string now = " is now ";
		const string reset = " is back to its default, ";
		var at = text.IndexOf( now );
		var shift = now.Length;
		if ( at < 0 ) { at = text.IndexOf( reset ); shift = reset.Length; }
		var first = at < 0 ? text.IndexOf( ' ' ) : at;
		if ( first <= 0 ) return null;
		var key = text.Substring( 0, first );
		if ( key.EndsWith( ")" ) )
		{
			var paren = key.LastIndexOf( '(' );
			if ( paren < 0 ) return null;
			key = key.Substring( paren + 1, key.Length - paren - 2 );
		}
		else if ( key.Contains( ": " ) ) key = key.Substring( key.LastIndexOf( ": " ) + 2 );
		if ( key.Length == 0 || key.Length > 128 ) return null;
		for ( int i = 0; i < key.Length; i++ )
		{
			var c = key[i];
			if ( !(c >= 'a' && c <= 'z') && !(c >= 'A' && c <= 'Z') && !(c >= '0' && c <= '9') && c != '.' && c != '-' && c != '_' ) return null;
		}
		var start = first + (at < 0 ? 1 : shift);
		var bracket = text.IndexOf( " (was ", start );
		if ( at >= 0 && bracket < 0 ) return null;
		var stop = bracket >= 0 ? bracket : text.IndexOf( " was ", start );
		if ( stop <= start ) return null;
		var old = stop + (bracket >= 0 ? 6 : 5);
		var end = bracket < 0 ? text.Length : text.IndexOf( ").", old );
		if ( end < 0 && text.EndsWith( ")" ) ) end = text.Length - 1;
		if ( end <= old || text.IndexOf( " was ", old ) >= 0 || text.IndexOf( " (was ", old ) >= 0 ) return null;
		var before = text.Substring( old, end - old ).Trim();
		var after = text.Substring( start, stop - start ).Trim();
		if ( before == "" || after == "" ) return null;
		var result = new SuperuserLogSettingDiff();
		result.Key = key;
		result.Old = before;
		result.Value = after;
		return result;
	}
}
