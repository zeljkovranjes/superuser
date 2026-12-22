/// <summary>One header per section. Nested evidence stays JSON; user text never becomes a formula.</summary>
public static class SUPerfReport
{
	/// <summary>Characters in one report, on both machines.</summary>
	public const int Maximum = 2097152;
	public static string Quote( string value )
	{
		var first = value.TrimStart();
		if ( first.Length > 0 && "=+-@".Contains( first.Substring( 0, 1 ) ) ) value = "'" + value;
		return "\"" + value.Replace( "\"", "\"\"" ) + "\"";
	}
}

/// <summary>Writes a report one row at a time, so a full window never has to be encoded in a single frame.</summary>
public sealed class SUPerfReportWriter
{
	public static readonly string[] Sections = new string[] {
		"summary,name,health,limited,rowsLimited,stale,unavailable,budgetMs,windowSec,scanStart,scanTime,ownership,avgMs,peakMs,p99Ms,clusterSize,fastSpeed,spikeMs,warningPct",
		"timeline," + string.Join( ",", SUPerfWindow.Fields ), "modules,name,instances,avgMs,peakMs,budgetPct,calls,perSec,hooks,enabled",
		"components,name,instances,avgMs,peakMs,budgetPct", "players,name,total,props,npcs,ragdolls,awake,estimatedAwakeSharePct",
		"models,name,total,awake,players", "clusters,name,position,cell,total,awake,fast,deepPairs,testedPairs,primary",
		"network,name,pingMs,jitterMs,lossEstimatePct,inKBs,outKBs,sentPerSec,receivedPerSec", "commands,name,perSec",
		"spikes,at,ms,part,cause,physicsMs,scriptMs,gameMs,normalPhysicsMs,normalScriptMs,normalGameMs,likelyPile,likelyOwner,change,scanStart,scanTime,scanOffsetSec,limited,awake,total,clusters,players,models,modules,components", "custom,name,times,values" };
	StringBuilder _text = new StringBuilder();
	bool _csv;
	int _maximum;
	int _rows;
	string[] _fields;
	public bool Full;

	public SUPerfReportWriter( bool csv, int maximum )
	{
		_csv = csv;
		_maximum = maximum;
	}

	public void Begin( string section )
	{
		if ( _csv )
		{
			_fields = section.Split( ',' );
			Add( section + "\r\n" );
			return;
		}
		Add( (_fields is null ? "{" : "],") + "\"" + section.Substring( 0, section.IndexOf( ',' ) ) + "\":[" );
		_fields = section.Split( ',' );
		_rows = 0;
	}

	public void Row( JsonNode row )
	{
		if ( !_csv )
		{
			Add( (_rows++ > 0 ? "," : "") + row.ToJsonString() );
			return;
		}
		var line = new StringBuilder( _fields[0] );
		for ( int i = 1; i < _fields.Length; i++ )
		{
			var cell = row[_fields[i]];
			line.Append( "," );
			line.Append( cell is null ? "unavailable" : SUPerfReport.Quote( cell is JsonArray ? cell.ToJsonString() : cell.ToString() ) );
		}
		Add( line.Append( "\r\n" ).ToString() );
	}

	void Add( string value )
	{
		if ( _text.Length + value.Length > _maximum ) Full = true;
		if ( !Full ) _text.Append( value );
	}

	/// <summary>Null when the report does not fit.</summary>
	public string Finish()
	{
		if ( !_csv ) Add( "]}" );
		return Full ? null : _text.ToString();
	}
}
