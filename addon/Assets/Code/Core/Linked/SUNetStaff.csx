/// <summary>A player's network rank: on every server, or on the listed ones.</summary>
public sealed class SUNetStaff
{
	public long Seq { get; set; }
	public string SteamId { get; set; } = "";
	public string Name { get; set; } = "";
	/// <summary>"" once removed.</summary>
	public string Rank { get; set; } = "";
	public bool Scoped { get; set; }
	public List<string> Servers { get; set; } = new List<string>();
	public string Origin { get; set; } = "";
	public string UpdatedBy { get; set; } = "";
	public long Updated { get; set; }
	/// <summary>Made here and not confirmed by the backend yet.</summary>
	public bool Waiting { get; set; }

	public bool Counts( string here ) => Rank != "" && (!Scoped || Servers.Contains( here ));

	public static SUNetStaff Read( JsonArray row )
	{
		if ( row is null || row.Count != 9 ) return null;
		var read = new SUNetStaff();
		read.Seq = SUNetJson.LongOf( row[0] );
		read.SteamId = SUNetJson.TextOf( row[1] );
		read.Name = SUNetJson.TextOf( row[2] );
		read.Rank = SUNetJson.TextOf( row[3] );
		read.Scoped = SUNetJson.TextOf( row[4] ) == "scoped";
		read.Servers = SUNetJson.Texts( row[5], 200 );
		read.Origin = SUNetJson.TextOf( row[6] );
		read.UpdatedBy = SUNetJson.TextOf( row[7] );
		read.Updated = SUNetJson.Seconds( SUNetJson.LongOf( row[8] ) );
		if ( !SuperuserSteamId.IsValid( read.SteamId ) || read.Rank != "" && !SuperuserKey.IsValid( read.Rank ) ) return null;
		return read;
	}

	public JsonArray Write()
	{
		var row = new JsonArray();
		row.Add( JsonValue.Create( Seq ) );
		row.Add( JsonValue.Create( SteamId ) );
		row.Add( JsonValue.Create( Name ) );
		row.Add( JsonValue.Create( Rank ) );
		row.Add( JsonValue.Create( Scoped ? "scoped" : "global" ) );
		row.Add( SuperuserJson.TextArray( Servers ) );
		row.Add( JsonValue.Create( Origin ) );
		row.Add( JsonValue.Create( UpdatedBy ) );
		row.Add( JsonValue.Create( Updated * 1000 ) );
		return row;
	}
}
