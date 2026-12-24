/// <summary>The warnings a player got on other servers of the network, for this server's escalation rules.</summary>
public sealed class SUNetWarnings
{
	public SUNetBook Book { get; set; }
	public SUNetOutbox Outbox { get; set; }
	public string Here { get; set; } = "";

	/// <summary>Points of warnings after <paramref name="since"/> (0: ever) that count here and were made elsewhere.</summary>
	public int Points( string steamId, long since )
	{
		var rows = Book?.Of( steamId );
		if ( rows is null || steamId == Book.Rules.Owner ) return 0;
		var points = 0;
		foreach ( var row in rows )
			if ( row.Type == "warn" && row.Created > since && row.Origin != Here && !row.Revoked && row.Counts( Here ) && !Outbox.Lifted( row.Id ) ) points += row.Points;
		return points;
	}
}
