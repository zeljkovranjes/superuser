/// <summary>One header per section. Nested evidence stays JSON; user text never becomes a formula.</summary>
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
		foreach ( var schema in new string[] {
			"summary,name,health,limited,rowsLimited,stale,unavailable,budgetMs,windowSec,scanStart,scanTime,ownership,avgMs,peakMs,p99Ms,clusterSize,fastSpeed,spikeMs,warningPct",
			"timeline," + string.Join( ",", SUPerfWindow.Fields ), "modules,name,instances,avgMs,peakMs,budgetPct,calls,perSec,hooks,enabled",
			"components,name,instances,avgMs,peakMs,budgetPct", "players,name,total,props,npcs,ragdolls,awake,estimatedAwakeSharePct",
			"models,name,total,awake,players", "clusters,name,position,cell,total,awake,fast,deepPairs,testedPairs,primary",
			"network,name,pingMs,jitterMs,lossEstimatePct,inKBs,outKBs,sentPerSec,receivedPerSec", "commands,name,perSec",
			"spikes,at,ms,part,cause,physicsMs,scriptMs,gameMs,normalPhysicsMs,normalScriptMs,normalGameMs,likelyPile,likelyOwner,change,scanStart,scanTime,scanOffsetSec,limited,awake,total,clusters,players,models,modules,components", "custom,name,times,values" } )
		{
			var fields = schema.Split( ',' );
			var rows = report[fields[0]] as JsonArray;
			if ( rows is null ) continue;
			text.Append( schema + "\r\n" );
			foreach ( var row in rows )
			{
				text.Append( fields[0] );
				for ( int i = 1; i < fields.Length; i++ )
				{
					var cell = row[fields[i]];
					text.Append( "," );
					text.Append( cell is null ? "unavailable" : Quote( cell is JsonArray ? cell.ToJsonString() : cell.ToString() ) );
				}
				text.Append( "\r\n" );
				if ( text.Length > maxBytes ) return null;
			}
		}
		return Bound( text.ToString(), maxBytes );
	}

	static string Bound( string value, int maximum )
	{
		return value.Length <= maximum && (value.Length <= maximum / 3 || SBCompiler.Bytes( value ) <= maximum) ? value : null;
	}
}
