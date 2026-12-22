/// <summary>The current resolver exposes Key and Value even on a JsonObject's pairs.</summary>
public static class SuCalJson
{
	public static string Names( System.Text.Json.Nodes.JsonObject json, Dictionary<string, string> map )
	{
		var names = "";
		foreach ( var pair in json ) names += pair.Key;
		foreach ( var pair in json ) names += pair.NoSuchKey; // expect SCR_MEMBER // expect SCR_BIND
		foreach ( var kv in map ) names += kv.Key + kv.Value;
		return names;
	}
}
