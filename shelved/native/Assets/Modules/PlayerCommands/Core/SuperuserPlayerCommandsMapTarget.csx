/// <summary>A requested map is a package ident. Restarts can also use the active Workshop item or map scene.</summary>
public static class SuperuserPlayerCommandsMapTarget
{
	public static string Current( string name )
	{
		name = (name ?? "").Trim().ToLowerInvariant();
		var hash = name.IndexOf( '#' );
		if ( hash > 0 ) name = name.Substring( 0, hash );
		if ( name.StartsWith( "workshop://" ) ) name = name.Substring( 11 );
		return name;
	}

	public static bool Workshop( string name )
	{
		if ( string.IsNullOrEmpty( name ) || name.Length > 20 || name[0] == '0' ) return false;
		foreach ( var c in name ) if ( c < '0' || c > '9' ) return false;
		return name.Length < 20 || string.CompareOrdinal( name, "18446744073709551615" ) <= 0;
	}

	public static bool MapScene( string name ) => !string.IsNullOrEmpty( name ) && name.StartsWith( "maps/" )
		&& name.EndsWith( ".scene" ) && !name.Contains( ".." ) && name.LastIndexOf( '/' ) < name.Length - 7;

	public static bool CanRestart( string name ) => SuperuserMapsLists.IsIdent( name ) || Workshop( name ) || MapScene( name );

	public static string Title( string name )
	{
		if ( !MapScene( name ) ) return name;
		var start = name.LastIndexOf( '/' ) + 1;
		return name.Substring( start, name.Length - start - 6 );
	}

	/// <summary>Point the fresh Sandbox scene's map loader at the requested map, not the server's old launch argument.</summary>
	public static bool SetMap( JsonObject[] objects, string name )
	{
		if ( objects is null || (!SuperuserMapsLists.IsIdent( name ) && !Workshop( name )) ) return false;
		foreach ( var root in objects )
		{
			var components = root["Components"] as JsonArray;
			if ( components is null ) continue;
			foreach ( var node in components )
			{
				var component = node as JsonObject;
				if ( component is null || component["__type"] is null || component["__type"].GetValue<string>() != "Sandbox.MapInstance" ) continue;
				if ( component["UseMapFromLaunch"] is null || !component["UseMapFromLaunch"].GetValue<bool>() ) continue;
				component["UseMapFromLaunch"] = JsonValue.Create( false );
				component["MapName"] = JsonValue.Create( name );
				return true;
			}
		}

		return false;
	}
}
