/// <summary>One host-side log query. Resolve current audit target names only for a name search or a returned row.</summary>
public sealed class SuperuserLogFilter
{
	const long Radius = 300000000L;
	SuperuserMenuRequest _request;
	Func<string, string> _name;
	Dictionary<string, string> _names = new Dictionary<string, string>();
	string _actor;
	string _target;
	string _search;

	public SuperuserLogFilter( SuperuserMenuRequest request, Func<string, string> name )
	{
		_request = request;
		_name = name;
		_actor = request.Actor.ToLowerInvariant();
		_target = request.Target.ToLowerInvariant();
		_search = request.Search.ToLowerInvariant();
	}

	// The audit stream itself is open to staff; each individual command still needs CanReadAudit.
	public static bool CanRead( string kind, bool audit, bool chat, bool view )
	{
		switch ( kind )
		{
			case "all":
			case "audit": return true;
			case "chat": return chat;
			case "anticheat": return audit && view;
			case "connections":
			case "network":
			case "kills":
			case "damage":
			case "pickups":
			case "respawns":
			case "spawns":
			case "performance":
			case "tools": return audit;
		}
		return false;
	}

	// A review command may contain the entire staff note, including in the recent-activity push.
	public static bool CanReadAudit( string viewer, string actor, string command, bool audit, bool view )
	{
		if ( command == "acreview" || command == "acclip" ) return audit && view;
		return audit || viewer == actor;
	}

	public static string OutcomeGroup( string outcome )
	{
		switch ( outcome )
		{
			case "success": return "success";
			case "nochange": return "nochange";
			case "invalid":
			case "denied":
			case "notfound":
			case "unsupported":
			case "cancelled":
			case "conflict": return "refused";
			case "failed":
			case "storage": return "failed";
		}
		return "unknown";
	}

	static bool Punishment( string command )
	{
		switch ( command )
		{
			case "kick":
			case "ban":
			case "banip":
			case "unban":
			case "gag":
			case "ungag":
			case "warn":
			case "unwarn":
			case "amend":
			case "rollback":
			case "punish": return true;
		}
		return false;
	}

	public bool Includes( string kind )
	{
		if ( _request.List != "all" && _request.List != kind ) return false;
		if ( _request.Stream != "" && _request.Stream != kind ) return false;
		if ( _request.Category == "anticheat" ) return kind == "anticheat";
		if ( _request.Category == "admin" || _request.Category == "punishments" ) return kind == "audit" || kind == "network";
		if ( _request.Category == "failed" || (_request.Grouped && (_request.Command != "" || _request.Outcome != "")) )
			return kind == "audit" || kind == "anticheat" || kind == "network";
		return true;
	}

	/// <summary>Within one included, authorized stream. A matching secondary target becomes the one offered for investigation.</summary>
	public SuperuserMenuLogEntry Match( SuperuserMenuLogEntry row )
	{
		if ( _request.Since != 0 && row.Arrival <= _request.Since ) return null;
		if ( _request.Through != 0 && row.Arrival > _request.Through ) return null;
		var pivot = _request.AroundTicks;
		if ( pivot != 0 && (row.AtTicks < pivot - Radius || row.AtTicks > pivot + Radius) ) return null;
		if ( _request.Category == "punishments" && !Punishment( row.Command ) ) return null;
		if ( _request.Category == "failed" )
		{
			var group = OutcomeGroup( row.Outcome );
			if ( group != "failed" && group != "refused" ) return null;
		}
		if ( row.Kind == "audit" || row.Kind == "anticheat" || row.Kind == "network" )
		{
			if ( _request.Command != "" && row.Command != _request.Command ) return null;
			if ( _request.Outcome != "" && OutcomeGroup( row.Outcome ) != _request.Outcome ) return null;
		}
		if ( _actor != "" && !row.ActorSteamId.Contains( _actor ) && !row.ActorName.ToLowerInvariant().Contains( _actor ) ) return null;
		if ( MatchesTarget( row ) ) return row;
		var multi = row.MultiTarget;
		if ( multi is not null )
		{
			for ( var i = 1; i < multi.TargetCount; i++ )
			{
				var other = SuperuserMenuLogEntry.Audit( multi, i );
				other.Arrival = row.Arrival;
				if ( MatchesTarget( other ) ) return other;
			}
		}
		return null;
	}

	bool MatchesTarget( SuperuserMenuLogEntry row )
	{
		if ( _request.Player != "" && row.ActorSteamId != _request.Player && row.TargetSteamId != _request.Player ) return false;
		if ( _target != "" && !row.TargetSteamId.Contains( _target ) && !TargetName( row ).ToLowerInvariant().Contains( _target ) ) return false;
		return _search == "" || row.ActorSteamId.Contains( _search ) || row.TargetSteamId.Contains( _search ) || Found( row.ActorName )
			|| Found( row.Kind ) || Found( row.Command ) || Found( row.Text ) || Found( row.Message ) || Found( row.Outcome )
			|| Found( row.Id ) || Found( row.Note ) || Found( row.Reviewer ) || Found( row.Review ) || Found( row.ClipId ) || Found( row.Origin ) || Found( TargetName( row ) );
	}

	bool Found( string value ) => value != "" && value.ToLowerInvariant().Contains( _search );

	public string TargetName( SuperuserMenuLogEntry row )
	{
		var id = row.TargetSteamId;
		if ( row.Kind != "audit" && row.Kind != "network" || id == "" ) return row.TargetName;
		if ( !_names.ContainsKey( id ) ) _names[id] = _name( id ) ?? "";
		return _names[id];
	}
}
