/// <summary>The network's settings, kept by the backend: host mode, limits, the owner, the main server and which rank holds which network permission.</summary>
public sealed class SUNetRules
{
	public string Mode { get; private set; } = "cf_free";
	public long Budget { get; private set; }
	public long BasePollMs { get; private set; }
	public string Owner { get; private set; } = "";
	public string Main { get; private set; } = "";
	public bool ConfirmAll { get; private set; }
	public int Servers { get; private set; }
	/// <summary>What the backend runs on, e.g. "Cloudflare D1".</summary>
	public string Service { get; private set; } = "";
	Dictionary<string, List<string>> _ranks = new Dictionary<string, List<string>>();
	public string Text { get; private set; } = "";

	public List<string> Held( string rank ) => rank is not null && _ranks.ContainsKey( rank ) ? _ranks[rank] : new List<string>();
	public bool Holds( string rank, string permission ) => Held( rank ).Contains( permission );

	/// <summary>Whether the backend knows these grants, and no others.</summary>
	public bool Same( Dictionary<string, List<string>> ranks )
	{
		if ( ranks.Count != _ranks.Count ) return false;
		foreach ( var rank in ranks.Keys )
		{
			if ( !_ranks.ContainsKey( rank ) || _ranks[rank].Count != ranks[rank].Count ) return false;
			foreach ( var permission in ranks[rank] )
				if ( !_ranks[rank].Contains( permission ) ) return false;
		}
		return true;
	}

	public static SUNetRules Read( JsonObject json )
	{
		var read = new SUNetRules();
		read.Mode = SUNetJson.Text( json, "host_mode" );
		read.Budget = SUNetJson.Long( json, "daily_budget" );
		read.BasePollMs = SUNetJson.Long( json, "base_poll_ms" );
		read.Owner = SUNetJson.Text( json, "owner_steam_id" );
		read.Main = SUNetJson.Text( json, "main_server_id" );
		read.ConfirmAll = SUNetJson.Flag( json, "confirm_all" );
		read.Servers = (int)SUNetJson.Long( json, "active_servers" );
		read.Service = SUNetJson.Text( json, "service" );
		if ( SuperuserRemoteReply.Field( json, "rank_permissions" ) is JsonObject ranks )
			foreach ( var pair in ranks ) read._ranks[pair.Key] = SUNetJson.Texts( pair.Value, 16 );
		read.Text = json.ToJsonString();
		return read;
	}

	/// <summary>The time between two requests with this many servers, as the backend works it out (services/network/src/poll.ts).</summary>
	public static long PollMs( string mode, long basePoll, long budget, int servers )
	{
		if ( mode == "self_hosted" || budget <= 0 ) return basePoll;
		return Math.Max( basePoll, (servers * 86400000L + budget - 1) / budget );
	}

	public static long DefaultPollMs( string mode ) => mode == "cf_free" ? 15000 : mode == "cf_paid" ? 5000 : 3000;
	public static long DefaultBudget( string mode ) => mode == "cf_free" ? 80000 : mode == "cf_paid" ? 300000 : 0;
}
