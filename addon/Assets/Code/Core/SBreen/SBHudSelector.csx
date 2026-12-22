/// <summary>A selector is one literal element name or class token. It is never parsed as CSS.</summary>
public static class SBHudSelector
{
	public static bool Valid( string area ) => area is not null && area.StartsWith( "panel:" ) && Token( area.Substring( 6 ) );

	public static bool Token( string name )
	{
		if ( string.IsNullOrWhiteSpace( name ) || name.Length > 56 || name.Length < 2 || Sensitive( name ) ) return false;
		var lower = name.ToLowerInvariant();
		if ( lower == "panel" || lower == "root" || lower == "label" || lower == "image" || lower == "active" || lower == "visible" || lower == "hidden" || lower == "icon" ) return false;
		for ( int i = 0; i < name.Length; i++ )
		{
			char c = name[i];
			if ( c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c == '_' || c == '-' || i > 0 && c >= '0' && c <= '9' ) continue;
			return false;
		}
		return true;
	}

	public static bool Sensitive( string name )
	{
		if ( string.IsNullOrEmpty( name ) ) return false;
		var key = name.ToLowerInvariant();
		return key.StartsWith( "sb" ) || key.StartsWith( "su-" ) || key.Contains( "superuser" ) || key.Contains( "sgui-" ) || key.Contains( "menu" )
			|| key.Contains( "permission" ) || key.Contains( "modal" ) || key.Contains( "dialog" ) || key.Contains( "popup" ) || key.Contains( "prompt" )
			|| key.Contains( "safety" ) || key.Contains( "consent" ) || key.Contains( "confirm" ) || key.Contains( "report" ) || key.Contains( "warning" )
			|| key.Contains( "vote" ) || key.Contains( "disconnect" ) || key.Contains( "capture" ) || key.Contains( "admin" ) || key.Contains( "auth" )
			|| key.Contains( "chat" ) || key.Contains( "button" ) || key.Contains( "textentry" ) || key.Contains( "binding" ) || key.Contains( "settings" );
	}
}
