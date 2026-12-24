/// <summary>
/// One ban, gag or warning of the network, as the backend last sent it. Times are UTC Unix seconds like the ledger's.
/// <see cref="Target"/> "" counts on every server, else on that server only. <see cref="Text"/> is the row as it came,
/// which is also how it is saved.
/// </summary>
public sealed class SUNetPunishment
{
	public long Seq { get; private set; }
	public string Id { get; private set; } = "";
	/// <summary>ban, gag or warn.</summary>
	public string Type { get; private set; } = "";
	public string SteamId { get; private set; } = "";
	public string Name { get; private set; } = "";
	public string Reason { get; private set; } = "";
	/// <summary>0: never.</summary>
	public long Expires { get; private set; }
	public string Actor { get; private set; } = "";
	public string ActorName { get; private set; } = "";
	/// <summary>The server it was made on.</summary>
	public string Origin { get; private set; } = "";
	public string Target { get; private set; } = "";
	public int Points { get; private set; }
	public bool Revoked { get; private set; }
	public string RevokedBy { get; private set; } = "";
	public string RevokeReason { get; private set; } = "";
	public long Created { get; private set; }
	public long Updated { get; private set; }
	/// <summary>Its place among the rows of the book, set when it gets there.</summary>
	public long Order { get; set; }
	public string Text { get; private set; } = "";
	/// <summary>What a search looks through, in lower case: the player, the reason and the staff member. Made once, because a list may search ten thousand of these.</summary>
	public string Words { get; private set; } = "";

	public bool Everywhere => Target == "";

	public bool InForce( long now ) => !Revoked && (Expires == 0 || Expires > now);

	/// <summary>Whether it counts on this server.</summary>
	public bool Counts( string here ) => Target == "" || Target == here;

	public string ShortId => Id.Length > SuperuserModerationRecord.ShortIdLength ? Id.Substring( 0, SuperuserModerationRecord.ShortIdLength ) : Id;

	/// <summary>A row in the wire's order (services/network/src/pack.ts); null when it isn't one.</summary>
	public static SUNetPunishment Read( JsonArray row )
	{
		if ( row is null || row.Count != 17 ) return null;
		var read = new SUNetPunishment();
		read.Seq = SUNetJson.LongOf( row[0] );
		read.Id = SUNetJson.TextOf( row[1] );
		read.Type = SUNetJson.TextOf( row[2] );
		read.SteamId = SUNetJson.TextOf( row[3] );
		read.Name = SUNetJson.TextOf( row[4] );
		read.Reason = SUNetJson.TextOf( row[5] );
		read.Expires = SUNetJson.Seconds( SUNetJson.LongOf( row[6] ) );
		read.Actor = SUNetJson.TextOf( row[7] );
		read.ActorName = SUNetJson.TextOf( row[8] );
		read.Origin = SUNetJson.TextOf( row[9] );
		read.Target = SUNetJson.TextOf( row[10] );
		read.Points = (int)SUNetJson.LongOf( row[11] );
		read.Revoked = SUNetJson.LongOf( row[12] ) == 1;
		read.RevokedBy = SUNetJson.TextOf( row[13] );
		read.RevokeReason = SUNetJson.TextOf( row[14] );
		read.Created = SUNetJson.Seconds( SUNetJson.LongOf( row[15] ) );
		read.Updated = SUNetJson.Seconds( SUNetJson.LongOf( row[16] ) );
		var known = read.Type == "ban" || read.Type == "gag" || read.Type == "warn";
		if ( read.Seq <= 0 || !known || !SuperuserModerationRecord.IsId( read.Id ) || !SuperuserSteamId.IsValid( read.SteamId ) ) return null;
		read.Text = row.ToJsonString();
		read.Words = string.Join( "\n", new string[] { read.Name, read.SteamId, read.Reason, read.ActorName, read.Actor } ).ToLowerInvariant();
		return read;
	}
}
