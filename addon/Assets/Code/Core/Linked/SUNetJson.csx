/// <summary>Values out of an answer's JSON lists and objects, never an exception: "" or 0 for what is missing or of another kind.</summary>
public static class SUNetJson
{
	public static string TextOf( JsonNode node )
	{
		try
		{
			return node is JsonValue ? node.GetValue<string>() ?? "" : "";
		}
		catch ( Exception )
		{
			return "";
		}
	}

	public static long LongOf( JsonNode node )
	{
		try
		{
			return node is JsonValue ? node.GetValue<long>() : 0;
		}
		catch ( Exception )
		{
			return 0;
		}
	}

	public static double Double( JsonNode node )
	{
		try
		{
			return node is JsonValue ? node.GetValue<double>() : 0.0;
		}
		catch ( Exception )
		{
			return 0.0;
		}
	}

	public static string Text( JsonObject json, string name ) => TextOf( SuperuserRemoteReply.Field( json, name ) );
	public static long Long( JsonObject json, string name ) => LongOf( SuperuserRemoteReply.Field( json, name ) );
	public static bool Flag( JsonObject json, string name ) => SuperuserRemoteReply.Flag( json, name ) == 1;
	public static JsonArray List( JsonObject json, string name ) => SuperuserRemoteReply.Field( json, name ) as JsonArray;

	public static List<string> Texts( JsonNode node, int most )
	{
		var texts = new List<string>();
		if ( node is JsonArray list )
			for ( var i = 0; i < list.Count && i < most; i++ ) texts.Add( TextOf( list[i] ) );
		return texts;
	}

	/// <summary>Milliseconds since 1970 as the seconds Superuser's records use.</summary>
	public static long Seconds( long ms ) => ms <= 0 ? 0 : ms / 1000;
}
