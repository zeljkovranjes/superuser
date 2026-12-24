/// <summary>One line of the network's log: who did what, and on which server.</summary>
public sealed class SUNetEntry
{
	public long Seq { get; private set; }
	public string Id { get; private set; } = "";
	public string Action { get; private set; } = "";
	public string Actor { get; private set; } = "";
	public string ActorName { get; private set; } = "";
	public string Origin { get; private set; } = "";
	public string SteamId { get; private set; } = "";
	public string Summary { get; private set; } = "";
	public long Created { get; private set; }
	public JsonArray Row { get; private set; }

	public static SUNetEntry Read( JsonArray row )
	{
		if ( row is null || row.Count != 9 ) return null;
		var read = new SUNetEntry();
		read.Seq = SUNetJson.LongOf( row[0] );
		read.Id = SUNetJson.TextOf( row[1] );
		read.Action = SUNetJson.TextOf( row[2] );
		read.Actor = SUNetJson.TextOf( row[3] );
		read.ActorName = SUNetJson.TextOf( row[4] );
		read.Origin = SUNetJson.TextOf( row[5] );
		read.SteamId = SUNetJson.TextOf( row[6] );
		read.Summary = SUNetJson.TextOf( row[7] );
		read.Created = SUNetJson.Seconds( SUNetJson.LongOf( row[8] ) );
		read.Row = row;
		return read.Seq > 0 && read.Id != "" ? read : null;
	}
}
