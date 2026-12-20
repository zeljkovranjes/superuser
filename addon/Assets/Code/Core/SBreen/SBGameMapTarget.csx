/// <summary>Only package identifiers are accepted. Never treat script input as a scene path or a launch argument.</summary>
public static class SBGameMapTarget
{
	// Zero means an invalid request, never an immediate change.
	public static int Seconds( string text )
	{
		if ( string.IsNullOrEmpty( text ) || !SuperuserArgumentParser.IsInteger( text ) ) return 0;
		var seconds = SuperuserArgumentParser.ReadInteger( text );
		return seconds >= 5 && seconds <= 300 ? (int)seconds : 0;
	}

	public static bool Valid( string ident )
	{
		if ( string.IsNullOrEmpty( ident ) || ident.Length > 65 ) return false;
		var dot = ident.IndexOf( '.' );
		if ( dot < 1 || dot > 32 || dot != ident.LastIndexOf( '.' ) || ident.Length == dot + 1 || ident.Length - dot > 33 ) return false;
		foreach ( var c in ident )
			if ( !(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '-' && c != '_' && c != '.' ) return false;
		return true;
	}

	// The game's scene can also contain fixed map instances. Replace exactly one launch-selected instance.
	public static bool Configure( JsonObject[] objects, string ident )
	{
		if ( !Valid( ident ) || objects is null ) return false;
		JsonObject launch = null;
		foreach ( var root in objects )
		{
			var components = root["Components"] as JsonArray;
			if ( components is null ) continue;
			foreach ( var node in components )
			{
				var item = node as JsonObject;
				if ( item is null || item["__type"] is null || item["__type"].GetValue<string>() != "Sandbox.MapInstance" ) continue;
				if ( item["UseMapFromLaunch"] is null || !item["UseMapFromLaunch"].GetValue<bool>() ) continue;
				if ( launch is not null ) return false;
				launch = item;
			}
		}
		if ( launch is null ) return false;
		launch["MapName"] = JsonValue.Create( ident );
		launch["UseMapFromLaunch"] = JsonValue.Create( false );
		return true;
	}
}
