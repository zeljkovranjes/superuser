/// <summary>Recent public events. Only public chat survives restarting this host.</summary>
public sealed class SuperuserActivityLog
{
	public const int Most = 200;
	Dictionary<string, List<SuperuserMenuLogEntry>> _lines = new Dictionary<string, List<SuperuserMenuLogEntry>>();
	long _sequence;
	SuperuserChatLog _chat = new SuperuserChatLog();
	float _saveAt;
	string _saveError;
	public SuperuserCombat Combat { get; private set; } = new SuperuserCombat();

	public void Open( SuperuserHostState state, SuperuserHost host )
	{
		foreach ( var warning in _chat.Open( state.Store, SuperuserHostState.Now() ) ) state.NotifyStaff( host, warning );
		_lines["chat"] = _chat.Lines;
	}

	/// <summary>Apply the server's log retention even when no new activity displaces old rows.</summary>
	public bool Prune( long cutoffTicks )
	{
		var changed = _chat.Prune( cutoffTicks );
		foreach ( var kind in _lines.Keys )
		{
			if ( kind == "chat" ) continue;
			var lines = _lines[kind];
			for ( var i = lines.Count - 1; i >= 0; i-- )
			{
				if ( lines[i].AtTicks >= cutoffTicks ) continue;
				lines.RemoveAt( i );
				changed = true;
			}
		}
		return changed;
	}

	public void SaveChat( SuperuserHostState state, SuperuserHost host, float now )
	{
		if ( !_chat.Dirty || now < _saveAt ) return;
		_saveAt = now + 5f;
		var problem = Flush( state.Store );
		if ( problem is not null && problem != _saveError ) state.NotifyStaff( host, "Public chat could not be saved: " + problem );
		_saveError = problem;
	}

	public string Flush( SuperuserStore store ) => _chat.Flush( store );

	public void Write( SuperuserHostState state, string kind, Connection actor, string text, Connection target, string item, int limit = Most )
	{
		var id = SuperuserHostState.PlayerId( actor );
		var other = SuperuserHostState.PlayerId( target );
		if ( id is null || state.Vanish.IsVanished( id ) || state.Vanish.IsVanished( other ) ) return;
		Add( state, kind, id, actor.DisplayName, text, other, target is null ? item : target.DisplayName, limit );
	}

	public bool HasRows( string kind ) => _lines.ContainsKey( kind ) && _lines[kind].Count > 0;

	public void Performance( SuperuserHostState state, string text )
	{
		Add( state, "performance", "", "Server", text, "", "" );
	}

	// The environment can injure a player without any player being responsible.
	public void Damage( SuperuserHostState state, string actor, string name, string target, string victim, string details, int limit )
	{
		if ( target is null || state.Vanish.IsVanished( actor ) || state.Vanish.IsVanished( target ) ) return;
		Add( state, "damage", actor ?? "", actor is null ? "Unattributed" : name, details, target, victim, limit );
	}

	// A departure detected by polling has lost its Steam ID on the connection itself.
	public void ConnectionChanged( SuperuserHostState state, string id, string name, string what )
	{
		if ( id is not null && !state.Vanish.IsVanished( id ) ) Add( state, "connections", id, name, what, "", "" );
	}

	void Add( SuperuserHostState state, string kind, string id, string name, string text, string target, string item, int limit = Most )
	{
		var entry = new SuperuserMenuLogEntry();
		entry.Kind = kind;
		entry.AtTicks = DateTime.UtcNow.Ticks;
		entry.Arrival = state.Menu.Audit.NextArrival;
		entry.ActorSteamId = id;
		entry.ActorName = SuperuserAuditEntry.Brief( name, SuperuserAuditEntry.MaximumNameLength );
		entry.Text = SuperuserAuditEntry.Brief( text, SuperuserAuditEntry.MaximumArgumentsLength );
		entry.TargetSteamId = target ?? "";
		entry.TargetName = SuperuserAuditEntry.Brief( item, SuperuserAuditEntry.MaximumNameLength );
		if ( kind == "chat" ) _chat.Add( entry );
		else
		{
			if ( !_lines.ContainsKey( kind ) ) _lines[kind] = new List<SuperuserMenuLogEntry>();
			var list = _lines[kind];
			if ( list.Count >= limit ) list.RemoveRange( 0, list.Count - limit + 1 );
			_sequence++;
			entry.Id = _sequence.ToString();
			list.Add( entry );
		}
		// All log tabs use the audit list version to invalidate cached pages.
		state.Menu.Bump( "audit" );
	}

	/// <summary>Contribute only the activity streams this viewer may read, before any global sort or paging.</summary>
	public void Append( List<SuperuserMenuLogEntry> matches, SuperuserLogFilter filter, bool audit, bool chat )
	{
		foreach ( var kind in _lines.Keys )
		{
			if ( !SuperuserLogFilter.CanRead( kind, audit, chat, false ) || !filter.Includes( kind ) ) continue;
			var lines = _lines[kind];
			for ( var i = lines.Count - 1; i >= 0; i-- )
			{
				var line = filter.Match( lines[i] );
				if ( line is not null ) matches.Add( line );
			}
		}
	}
}
