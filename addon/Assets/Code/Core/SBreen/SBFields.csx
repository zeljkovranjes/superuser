/// <summary>The host supplies the module id separately. Neither a version nor a field can select another file.</summary>
public static class SBFields
{
	public static string File( string version )
	{
		if ( !SBRegistryWire.Version( version ) ) throw new Exception( "Invalid storage release." );
		return "sbreen-kv-" + version.Replace( '.', '_' );
	}

	public static string Field( JsonObject values, string key ) => values.ContainsKey( key ) ? SuperuserJson.Text( values, key, 1024, "sBreen" ) : "";

	public static JsonObject Load( string data )
	{
		if ( data is null ) return new JsonObject();
		if ( data.Length > 32768 ) throw new Exception( "Saved module data exceeds the limit. Restore a compatible backup." );
		var values = SuperuserJson.Parse( data );
		if ( values.Count > 128 ) throw new Exception( "Too many saved module fields. Restore a compatible backup." );
		return values;
	}
}
