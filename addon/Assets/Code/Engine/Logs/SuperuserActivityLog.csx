/// <summary>Recent public events, kept only for the lifetime of this host. Never journaled or handed off.</summary>
public sealed class SuperuserActivityLog
{
	const int Most = 200;
	Dictionary<string, List<SuperuserMenuLogEntry>> _lines = new Dictionary<string, List<SuperuserMenuLogEntry>>();
	long _sequence;
	public SuperuserCombat Combat { get; private set; } = new SuperuserCombat();

	public void Write( SuperuserHostState state, string kind, Connection actor, string text, Connection target, string item )
	{
		var id = SuperuserHostState.PlayerId( actor );
		var other = SuperuserHostState.PlayerId( target );
		if ( id is null || state.Vanish.IsVanished( id ) || state.Vanish.IsVanished( other ) ) return;
		Add( state, kind, id, actor.DisplayName, text, other, target is null ? item : target.DisplayName );
	}

	// A departure detected by polling has lost its Steam ID on the connection itself.
	public void ConnectionChanged( SuperuserHostState state, string id, string name, string what )
	{
		if ( id is not null && !state.Vanish.IsVanished( id ) ) Add( state, "connections", id, name, what, "", "" );
	}

	void Add( SuperuserHostState state, string kind, string id, string name, string text, string target, string item )
	{
		if ( !_lines.ContainsKey( kind ) ) _lines[kind] = new List<SuperuserMenuLogEntry>();
		var list = _lines[kind];
		if ( list.Count >= Most ) list.RemoveAt( 0 );
		_sequence++;
		var entry = new SuperuserMenuLogEntry();
		entry.Id = _sequence.ToString();
		entry.AtTicks = DateTime.UtcNow.Ticks;
		entry.ActorSteamId = id;
		entry.ActorName = SuperuserAuditEntry.Brief( name, SuperuserAuditEntry.MaximumNameLength );
		entry.Text = SuperuserAuditEntry.Brief( text, SuperuserAuditEntry.MaximumArgumentsLength );
		entry.TargetSteamId = target ?? "";
		entry.TargetName = SuperuserAuditEntry.Brief( item, SuperuserAuditEntry.MaximumNameLength );
		list.Add( entry );
		// All log tabs use the audit list version to invalidate cached pages.
		state.Menu.Bump( "audit" );
	}

	public JsonObject Answer( SuperuserHostState state, string viewer, SuperuserMenuRequest request )
	{
		var kind = request.List;
		if ( kind != "chat" && kind != "connections" && kind != "spawns" && kind != "kills" && kind != "tools" )
			return SuperuserMenuJson.Failed( "Unknown log." );
		if ( !state.Has( viewer, kind == "chat" ? SuperuserPermissions.ChatRead : SuperuserPermissions.AuditRead ) )
			return SuperuserMenuJson.Failed( "You can't read this log." );

		var items = new JsonArray();
		if ( !_lines.ContainsKey( kind ) ) return SuperuserMenuJson.Page( items, 0 );
		var lines = _lines[kind];
		var matches = new List<SuperuserMenuLogEntry>();
		for ( var i = lines.Count - 1; i >= 0; i-- )
		{
			var line = lines[i];
			if ( !SuperuserMenuJson.Matches( request.Actor, line.ActorName, line.ActorSteamId ) ) continue;
			if ( !SuperuserMenuJson.Matches( request.Target, line.TargetName, line.TargetSteamId ) ) continue;
			matches.Add( line );
		}

		var first = SuperuserMenuJson.First( matches.Count, request.Page );
		for ( var i = first; i < matches.Count && i < first + SuperuserMenuHost.PageSize; i++ )
		{
			var line = matches[i];
			var json = new JsonObject();
			json["id"] = JsonValue.Create( line.Id );
			json["at"] = JsonValue.Create( line.AtTicks );
			json["actorSteamId"] = JsonValue.Create( line.ActorSteamId );
			json["actorName"] = JsonValue.Create( line.ActorName );
			json["targetSteamId"] = JsonValue.Create( line.TargetSteamId );
			json["targetName"] = JsonValue.Create( line.TargetName );
			json["text"] = JsonValue.Create( line.Text );
			items.Add( json );
		}
		return SuperuserMenuJson.Page( items, matches.Count );
	}
}
