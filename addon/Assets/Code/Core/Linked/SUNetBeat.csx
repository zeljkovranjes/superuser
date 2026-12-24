/// <summary>This server's state, sent with every sync.</summary>
public sealed class SUNetBeat
{
	public int Players { get; set; }
	public int MostPlayers { get; set; }
	/// <summary>When this process started, milliseconds since 1970: a change of it tells a restart.</summary>
	public long StartedMs { get; set; }
	/// <summary>Remote management.</summary>
	public bool Remote { get; set; }
	public double Tickrate { get; set; }
	public double FrameMs { get; set; }
	public string Map { get; set; } = "";

	public string Text()
	{
		var row = new JsonArray();
		row.Add( JsonValue.Create( Players ) );
		row.Add( JsonValue.Create( MostPlayers ) );
		row.Add( JsonValue.Create( StartedMs ) );
		row.Add( JsonValue.Create( Remote ? 1 : 0 ) );
		row.Add( JsonValue.Create( Math.Round( Tickrate, 1 ) ) );
		row.Add( JsonValue.Create( Math.Round( FrameMs, 2 ) ) );
		row.Add( JsonValue.Create( Map.Length > 128 ? Map.Substring( 0, 128 ) : Map ) );
		return row.ToJsonString();
	}
}
