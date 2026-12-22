/// <summary>JSON and long-form CSV carry the same sections. Complex cells contain JSON, never executable formulas.</summary>
public static class SUPerfReport
{
	public const int MaximumBytes = 2097152;
	public static string Quote( string value )
	{
		var first = value.TrimStart();
		if ( first.Length > 0 && "=+-@".Contains( first.Substring( 0, 1 ) ) ) value = "'" + value;
		return "\"" + value.Replace( "\"", "\"\"" ) + "\"";
	}

	public static string Encode( JsonObject report, bool csv, int maxBytes )
	{
		if ( !csv ) return Bound( report.ToJsonString(), maxBytes );
		var text = new StringBuilder();
		text.Append( "section,row,field,value\r\n" );
		foreach ( var section in new string[] { "summary", "timeline", "modules", "components", "players", "models", "clusters", "network", "commands", "spikes", "custom" } )
		{
			var rows = report[section] as JsonArray;
			if ( rows is null ) continue;
			// Breen cannot enumerate JsonObject keys. Use the same column schema as the sampler.
			var fields = section == "timeline" ? SUPerfWindow.Fields :
				"name,health,limited,unavailable,budgetMs,at,ms,awake,fast,deepPairs,testedPairs,total,props,ragdolls,npcs,estimatedAwakeSharePct,instances,avgMs,peakMs,budgetPct,calls,hooks,primary,position,players,clusters,modules,components,pingMs,jitterMs,lossEstimatePct,inKBs,outKBs,sentPerSec,receivedPerSec,perSec,values,windowSec,scanTime".Split( ',' );
			for ( int i = 0; i < rows.Count; i++ )
			{
				var row = rows[i] as JsonObject;
				var prefix = section + "," + i + ",";
				foreach ( var field in fields )
				{
					if ( !row.ContainsKey( field ) ) continue;
					var cell = row[field];
					text.Append( prefix + field + "," + Quote( cell is null ? "unavailable" : cell.ToString() ) + "\r\n" );
					if ( text.Length > maxBytes ) return null;
				}
			}
		}
		return Bound( text.ToString(), maxBytes );
	}

	static string Bound( string value, int maximum )
	{
		return value.Length <= maximum && (value.Length <= maximum / 3 || SBCompiler.Bytes( value ) <= maximum) ? value : null;
	}
}
