/// <summary>
/// The network on the host: the talk with the backend (<see cref="SUNetSync"/>), the link it goes over, and what the network's
/// bans, gags, warnings and ranks do here. Works in any game: nothing here knows the gamemode. A server that isn't linked
/// pays one comparison a frame.
/// </summary>
public sealed class SUNetHost
{
	const long TicksAt1970 = 621355968000000000L;
	const string BootFile = "superuser/private/network.boot";
	const double SaveEverySeconds = 0.05;
	const double HistorySeconds = 60.0;

	SUNetSync _sync = new SUNetSync( new SuperuserRemoteNativeText() );
	SuperuserRemoteDisk _disk = new SuperuserRemoteDisk();
	SuperuserRemoteLink _link;
	int _linkVersion;
	int _loadStep = -1;
	SUNetConfig _config;
	SUNetBook _book;
	bool _owes;
	double _saveAt;
	int _shown = -1;
	string _profile = "";
	string _grants;
	long _started;
	double _frameMs;
	double _dropAt;
	bool _outboxFull;
	SUNetWarnings _warnings = new SUNetWarnings();

	Dictionary<int, SUNetJob> _jobs = new Dictionary<int, SUNetJob>();
	int _nextJob = 1;
	Dictionary<string, JsonArray> _histories = new Dictionary<string, JsonArray>();
	Dictionary<string, double> _historyAt = new Dictionary<string, double>();

	public SUNetSync Sync => _sync;
	public SUNetBook Book => _sync.Book;
	public string Here => _sync.Here;

	/// <summary>Whether punishments made here go to a network. False once the owner removed this server.</summary>
	public bool IsLinked => _sync.IsLinked && _sync.State != SUNetSync.Revoked;

	/// <summary>The link itself, for measuring.</summary>
	public SuperuserRemoteLink Link => _link;

	public static long NowMs() => (DateTime.UtcNow.Ticks - TicksAt1970) / 10000;

	// ---- Starting

	/// <summary>One step a frame at start, before anyone is let in: what the network knew when this server last ran. True when done.</summary>
	public bool Load( SuperuserHostState state )
	{
		if ( _loadStep < 0 )
		{
			SUNetSettings.DeclareAll( state );
			foreach ( var text in SuperuserRemoteCopies.Read( _disk, SUNetConfig.Path ) )
			{
				_config = SUNetConfig.Read( text );
				if ( _config is not null ) break;
			}
			if ( _config is null ) return true;
			_book = new SUNetBook();
			_loadStep = 0;
			try
			{
				_sync.Outbox = SUNetOutbox.Read( state.ReadModuleData( SuperuserWarningDelivery.FileModule, SUNetOutbox.FileName ) );
			}
			catch ( Exception e )
			{
				Log.Warning( "Superuser: changes waiting for the network couldn't be read: " + e.Message );
			}
			return false;
		}
		if ( !_book.LoadStep( _disk, _loadStep++ ) ) return false;
		_sync.Resume( _config, _book );
		_owes = true;
		return true;
	}

	// The same for the whole life of the process, also across map changes, which make this object again
	long Started()
	{
		if ( _started > 0 ) return _started;
		var now = NowMs() - (long)(RealTime.NowDouble * 1000.0);
		var kept = SUNetJson.Long( SuperuserRemoteReply.Parse( _disk.Read( BootFile ) ) ?? new JsonObject(), "started" );
		_started = Math.Abs( kept - now ) < 5000 ? kept : now;
		if ( _started != kept ) _disk.Write( BootFile, "{\"started\":" + _started + "}" );
		return _started;
	}

	// ---- Each frame

	public void Update( SuperuserHostState state, SuperuserHost host )
	{
		if ( _sync.State == SUNetSync.Unlinked && _linkVersion == _sync.LinkVersion && _jobs.Count == 0 ) return;
		var now = RealTime.NowDouble;
		_frameMs = _frameMs <= 0.0 ? RealTime.Delta * 1000.0 : _frameMs * 0.98 + RealTime.Delta * 1000.0 * 0.02;
		if ( _linkVersion != _sync.LinkVersion )
		{
			_linkVersion = _sync.LinkVersion;
			if ( _link is not null ) _link.Clear();
			_link = _sync.Key == "" ? null : new SuperuserRemoteLink( _sync.Config.Url, Encoding.UTF8.GetBytes( _sync.Key ), state.Requests );
		}
		_sync.Tick( now );
		if ( _link is not null ) Talk( state, host, now );
		if ( _sync.IsLinked ) Book.Sweep( SuperuserHostState.Now(), now );
		Effects( state, host );
		Replies( state, host );
		foreach ( var view in _sync.Gone ) state.Remote.Gone( view );
		_sync.Gone.Clear();
		if ( IsLinked ) state.Remote.Update( state, host );
		Save( state, now );
		if ( _dropAt > 0.0 && now >= _dropAt ) Forget( state, host );
		if ( _shown == _sync.Version ) return;
		_shown = _sync.Version;
		state.Menu.NetworkChanged();
	}

	void Talk( SuperuserHostState state, SuperuserHost host, double now )
	{
		if ( _sync.Wants( now, _owes || _sync.Carry.Any ) )
		{
			var profile = Profile( state, host );
			if ( profile != _profile )
			{
				_profile = profile;
				_sync.Carry.Profile( profile );
			}
			var batch = SUNetBatch.Build( _sync.Outbox, Book, state.Data.Ledger, Here, Grants( state ) );
			if ( batch.Changes.Count == 0 && batch.Ids.Count == 0 ) _owes = false;
			_sync.Sync( now, NowMs(), Beat( state, host ), batch, state.Remote.Looking( state ) );
		}
		for ( var i = 0; i < 64; i++ )
		{
			var outgoing = _sync.TakeOutgoing();
			if ( outgoing is null ) break;
			_link.Send( outgoing );
		}
		_link.Tick( now );
		for ( var i = 0; i < 64; i++ )
		{
			var heard = _link.Next();
			if ( heard is null ) break;
			_sync.Heard( heard, now );
			// Its answer may have replaced the link
			if ( _linkVersion != _sync.LinkVersion ) break;
		}
	}

	SUNetBeat Beat( SuperuserHostState state, SuperuserHost host )
	{
		var beat = new SUNetBeat();
		beat.Players = Visible( state ).Count;
		beat.MostPlayers = Networking.MaxPlayers;
		beat.StartedMs = Started();
		beat.Remote = SUNetSettings.On( state, SUNetSettings.Remote );
		beat.Tickrate = host.Scene.FixedUpdateFrequency;
		beat.FrameMs = _frameMs;
		beat.Map = Networking.MapName ?? "";
		return beat;
	}

	/// <summary>The online players another server may hear of: never one who vanished.</summary>
	public static List<Connection> Visible( SuperuserHostState state )
	{
		var players = new List<Connection>();
		foreach ( var player in state.Players() )
			if ( !state.Vanish.IsVanished( SuperuserHostState.PlayerId( player ) ) ) players.Add( player );
		return players;
	}

	static string Profile( SuperuserHostState state, SuperuserHost host )
	{
		var json = new JsonObject();
		json["name"] = JsonValue.Create( SuperuserAuditEntry.Brief( string.IsNullOrWhiteSpace( Networking.ServerName ) ? "Unnamed server" : Networking.ServerName, 100 ) );
		json["address"] = JsonValue.Create( "" );
		json["gamemode"] = JsonValue.Create( SuperuserAuditEntry.Brief( Game.Ident ?? "", 100 ) );
		json["version"] = JsonValue.Create( SuperuserMenuParts.SuperuserVersion );
		json["format"] = JsonValue.Create( SuperuserMenuParts.PanelFormat );
		json["abilities"] = SUNetActions.Abilities( state, host );
		return json.ToJsonString();
	}

	// The network permissions of every rank here. Only the main server's count, and only a change is sent
	Dictionary<string, List<string>> Grants( SuperuserHostState state )
	{
		if ( Book.Rules.Main != Here ) return null;
		var grants = new Dictionary<string, List<string>>();
		foreach ( var group in state.Data.Ranks.Groups() )
			foreach ( var permission in SuperuserPermissions.Network() )
			{
				if ( !state.Resolver.RankHolds( group.Id, permission ) ) continue;
				if ( !grants.ContainsKey( group.Id ) ) grants[group.Id] = new List<string>();
				grants[group.Id].Add( permission );
			}
		return grants;
	}

	// ---- What changes elsewhere do here

	void Effects( SuperuserHostState state, SuperuserHost host )
	{
		if ( _sync.JustLinked )
		{
			_sync.JustLinked = false;
			var failed = SuperuserRemoteCopies.Write( _disk, SUNetConfig.Path, _sync.Config.Text() );
			if ( failed is not null ) state.NotifyStaff( host, "This server is linked, but the link couldn't be saved and is lost at the next restart: " + failed );
			_profile = "";
			_owes = true;
			state.InformStaff( host, "This server is linked to the network." );
			Finish( "link", true, "This server is linked." );
		}
		else if ( _sync.State == SUNetSync.Unlinked && _sync.Error != "" ) Finish( "link", false, _sync.Error );
		else if ( _sync.State == SUNetSync.Pairing && _sync.SignInUrl != "" ) ShowSignIn();

		if ( _sync.Touched.Count > 0 )
		{
			foreach ( var row in _sync.Touched )
			{
				if ( !row.Revoked || row.Origin != Here ) continue;
				// The network owner undid one of ours: it ends here too
				var record = state.Data.Ledger.ById( row.Id );
				if ( record is null || record.IsRevoked || !record.IsRevocable ) continue;
				var by = SuperuserSteamId.IsValid( row.RevokedBy ) ? row.RevokedBy : SuperuserRankResolver.Console;
				var reason = SuperuserModerationRecord.IsReason( row.RevokeReason ) ? row.RevokeReason : "Undone by the network owner.";
				state.Commit( SuperuserJournalChange.Moderation( SuperuserModerationChanges.Revoke( row.Id, by, reason, SuperuserHostState.Now() ) ) );
			}
			_sync.Touched.Clear();
			SuperuserPunishmentEditActions.KickBanned( state, host );
			state.GagsChanged( host );
			state.Menu.NetworkRowsChanged();
			if ( _sync.Outbox.Tidy( Book ) ) _sync.OutboxChanged = true;
			_owes = true;
		}
		if ( _warnings.Book != Book || _warnings.Here != Here )
		{
			// Linked, loaded again or left: the ledger adds the warnings of this book
			_warnings.Book = Book;
			_warnings.Outbox = _sync.Outbox;
			_warnings.Here = Here;
			state.Data.Ledger.Elsewhere = _sync.IsLinked ? _warnings : null;
		}
		if ( _sync.RanksChanged )
		{
			_sync.RanksChanged = false;
			_owes = true;
			state.Rebuild( host );
		}
		foreach ( var row in _sync.Refused ) Settle( state, host, SUNetJson.TextOf( row[0] ), SUNetJson.TextOf( row[1] ), SUNetJson.TextOf( row[2] ) );
		_sync.Refused.Clear();
		if ( _sync.Outbox.Made.Count > 0 || _sync.Outbox.Staff.Count > 0 ) _owes = true;
	}

	// A change the backend didn't take
	void Settle( SuperuserHostState state, SuperuserHost host, string id, string code, string why )
	{
		_sync.OutboxChanged = true;
		var made = _sync.Outbox.Find( id );
		if ( made is not null && made.Everywhere && code == "denied" )
		{
			made.Everywhere = false;
			_owes = true;
			state.NotifyStaff( host, $"Punishment {Short( id )} counts on this server only: {why}" );
			return;
		}
		var staff = false;
		foreach ( var change in _sync.Outbox.Staff )
			if ( change.Id == id ) staff = true;
		_sync.Outbox.Remove( id );
		if ( made is null && !staff ) _sync.Outbox.Refused.Add( id );
		// A lift of something the network doesn't have any more
		if ( made is null && !staff && code == "missing" )
		{
			if ( id.EndsWith( "-d" ) && Book.ById( id.Substring( 0, id.Length - 2 ) ) is SUNetPunishment gone ) Book.Drop( gone );
			return;
		}
		state.NotifyStaff( host, $"The network didn't take {(staff ? "a network rank" : "change " + Short( id ))}: {why}" );
		// What was shown before the answer isn't true: read it again
		if ( staff ) _sync.Reload();
	}

	static string Short( string id ) => id.Length > SuperuserModerationRecord.ShortIdLength ? id.Substring( 0, SuperuserModerationRecord.ShortIdLength ) : id;

	/// <summary>Something in the ledger changed: there may be something to send.</summary>
	public void LedgerChanged() => _owes = true;

	/// <summary>A player joined: ask at once whether something about them is new.</summary>
	public void PlayerJoined()
	{
		if ( IsLinked ) _sync.SyncNow();
	}

	void Save( SuperuserHostState state, double now )
	{
		if ( _sync.OutboxChanged )
		{
			_sync.OutboxChanged = false;
			var failed = state.WriteModuleData( SuperuserWarningDelivery.FileModule, SUNetOutbox.FileName, _sync.Outbox.Text( null ) );
			if ( failed is not null ) Log.Warning( "Superuser: the list of changes for the network wasn't saved: " + failed );
		}
		if ( !_sync.IsLinked || !Book.IsDirty || now < _saveAt ) return;
		var problem = Book.SaveNext( _disk );
		_saveAt = now + (problem is null ? SaveEverySeconds : 10.0);
		if ( problem is not null ) Log.Warning( "Superuser: the local copy of the network wasn't saved: " + problem );
	}

	// ---- Bans, gags, warnings

	// The ones that count here now and aren't this server's own (the ledger decides about those)
	bool Applies( SuperuserHostState state, SUNetPunishment row, long now ) =>
		row.InForce( now ) && row.Counts( Here ) && !_sync.Outbox.Lifted( row.Id ) && !state.Data.Ledger.Contains( row.Id );

	bool Exempt( SuperuserHostState state, string steamId ) =>
		steamId == Book.Rules.Owner || state.Data.Owners.Contains( steamId ) || state.Resolver is not null && state.Resolver.RankGroup( steamId ) == SuperuserGroup.OwnerId;

	/// <summary>The network's ban or gag on a player that counts here, as a record; null for none, or for an owner.</summary>
	public SuperuserModerationRecord Restriction( SuperuserHostState state, string steamId, SuperuserModerationKind kind )
	{
		var row = Row( state, steamId, SuperuserModerationFormat.KindName( kind ) );
		return row is null || Exempt( state, steamId ) ? null : AsRecord( row, kind );
	}

	SUNetPunishment Row( SuperuserHostState state, string steamId, string type )
	{
		if ( !_sync.IsLinked ) return null;
		var rows = Book.Of( steamId );
		if ( rows is null ) return null;
		var now = SuperuserHostState.Now();
		SUNetPunishment found = null;
		foreach ( var row in rows )
			if ( row.Type == type && Applies( state, row, now ) && (found is null || row.Expires == 0 || found.Expires != 0 && row.Expires > found.Expires) ) found = row;
		return found;
	}

	public static SuperuserModerationRecord AsRecord( SUNetPunishment row, SuperuserModerationKind kind ) =>
		new SuperuserModerationRecord( row.Id, kind, row.SteamId, row.Actor, row.Reason, row.Created, row.Expires );

	/// <summary>
	/// Why this staff member can't punish on the whole network, "" when they can. The rank needs network.ban_global here and
	/// on the main server, which is what the backend goes by.
	/// </summary>
	public string WhyNotEverywhere( SuperuserHostState state, string actor )
	{
		if ( !IsLinked ) return "This server isn't linked to a network.";
		if ( actor == SuperuserRankResolver.Console ) return "";
		var rank = state.Resolver.RankGroup( actor );
		if ( rank == SuperuserGroup.OwnerId ) return "";
		if ( !state.Has( actor, SuperuserPermissions.NetworkBan ) ) return $"Your rank can't punish on the whole network ({SuperuserPermissions.NetworkBan}).";
		var staff = Book.Staff( actor );
		var held = staff is not null && staff.Counts( Here ) && Book.Rules.Holds( staff.Rank, SuperuserPermissions.NetworkBan ) || Book.Rules.Holds( rank, SuperuserPermissions.NetworkBan )
			|| Book.Rules.Main == Here;
		return held ? "" : "The main server doesn't let your rank punish on the whole network.";
	}

	/// <summary>
	/// Records a punishment made here, and with the same journal entry that the network has to hear of it. Null when recorded,
	/// else the refusal.
	/// </summary>
	public SuperuserCommandResult Record( SuperuserHostState state, SuperuserHost host, SuperuserModerationRecord record, bool here )
	{
		var change = SuperuserJournalChange.Record( record );
		if ( !IsLinked ) return state.Commit( change );
		if ( _sync.Outbox.IsFull )
		{
			if ( !_outboxFull ) state.NotifyStaff( host, $"{SUNetOutbox.MostMade} punishments wait for the network. New ones count on this server only until it can be reached." );
			_outboxFull = true;
			return state.Commit( change );
		}
		_outboxFull = false;
		var made = new SUNetMade { Id = record.Id };
		made.Everywhere = !here && record.Target != Book.Rules.Owner && WhyNotEverywhere( state, record.Actor ) == "";
		made.Name = NameOf( state, record.Target );
		made.ActorName = record.Actor == SuperuserRankResolver.Console ? "Console" : NameOf( state, record.Actor );
		made.Rank = state.Resolver.RankGroup( record.Actor );
		var refused = state.CommitWith( change, SUNetOutbox.FileName, _sync.Outbox.Text( made ) );
		if ( refused is null ) _sync.Outbox.Made.Add( made );
		return refused;
	}

	/// <summary>A player's name as the network last heard it, "" for none.</summary>
	public string Name( string steamId )
	{
		if ( !_sync.IsLinked || steamId is null ) return "";
		var rows = Book.Of( steamId );
		return rows is not null ? rows[rows.Count - 1].Name : Book.Staff( steamId )?.Name ?? "";
	}

	/// <summary>The bans and gags of other servers in force here.</summary>
	public List<SUNetPunishment> Restrictions( SuperuserHostState state )
	{
		var found = new List<SUNetPunishment>();
		if ( !_sync.IsLinked ) return found;
		var now = SuperuserHostState.Now();
		foreach ( var row in Book.All() )
			if ( row.Type != "warn" && Applies( state, row, now ) ) found.Add( row );
		return found;
	}

	static string NameOf( SuperuserHostState state, string steamId )
	{
		var name = state.FindPlayer( steamId )?.DisplayName ?? state.Menu.Seen.Name( steamId ) ?? "";
		return SuperuserAuditEntry.Brief( name, 100 );
	}

	/// <summary>" on the whole network" or " on this server" for a punishment just recorded; "" on a server that isn't linked.</summary>
	public string Where( string id )
	{
		var made = _sync.Outbox.Find( id );
		return made is null ? "" : made.Everywhere ? " on the whole network" : " on this server";
	}

	/// <summary>Lets a player back in here although another server's ban or gag counts here. Null when there is none.</summary>
	public SuperuserCommandResult LiftHere( SuperuserHostState state, SuperuserHost host, string actor, string target, SuperuserModerationKind kind )
	{
		var row = Row( state, target, SuperuserModerationFormat.KindName( kind ) );
		if ( row is null ) return null;
		if ( kind == SuperuserModerationKind.Ban && !state.Has( actor, SuperuserPermissions.Unban ) )
			return SuperuserCommandResult.Refused( "denied", $"This ban was made on another server of the network ({SuperuserPermissions.Unban} lifts it here)." );
		// Every one of that kind, or the next longest would keep them out
		for ( var i = 0; i < 1000 && row is not null; i++ )
		{
			_sync.Outbox.Lift( row.Id );
			row = Row( state, target, SuperuserModerationFormat.KindName( kind ) );
		}
		_sync.OutboxChanged = true;
		_sync.RanksChanged = false;
		state.Menu.NetworkRowsChanged();
		if ( kind == SuperuserModerationKind.VoiceGag ) state.GagsChanged( host );
		var noun = SuperuserPunishmentStep.Noun( kind );
		return SuperuserCommandResult.Success( $"The network's {noun} on {state.Who( target )} doesn't count on this server any more. It stays in force on the others: only the server that made it or the network owner can undo it there." );
	}

	/// <summary>Whether a punishment of the network was lifted for this server.</summary>
	public bool LiftedHere( string id ) => _sync.Outbox.Lifted( id );

	// ---- Ranks

	/// <summary>The network ranks that count here, by Steam ID, for the resolver.</summary>
	public Dictionary<string, string> Ranks( SuperuserHostState state )
	{
		if ( !IsLinked ) return null;
		Dictionary<string, string> ranks = null;
		foreach ( var staff in Book.AllStaff() )
		{
			if ( !staff.Counts( Here ) || RankState( state, staff.Rank ) != "ok" ) continue;
			ranks ??= new Dictionary<string, string>();
			ranks[staff.SteamId] = staff.Rank;
		}
		return ranks;
	}

	/// <summary>
	/// What a network rank does here: "ok", "missing" (no rank of that id here), "ask" (there is one, but this server's owner
	/// hasn't said that they are the same) or "refused".
	/// </summary>
	public string RankState( SuperuserHostState state, string rank )
	{
		if ( state.Data.Ranks.Group( rank ) is null ) return "missing";
		if ( Book.Rules.Main == Here ) return "ok";
		var choice = _sync.Outbox.RankChoice( rank );
		return choice == 1 ? "ok" : choice == 0 ? "refused" : "ask";
	}

	/// <summary>The network ranks in use whose rank here waits for this server's owner to decide.</summary>
	public List<string> RanksToAsk( SuperuserHostState state )
	{
		var ask = new List<string>();
		if ( !IsLinked ) return ask;
		foreach ( var staff in Book.AllStaff() )
			if ( staff.Counts( Here ) && !ask.Contains( staff.Rank ) && RankState( state, staff.Rank ) == "ask" ) ask.Add( staff.Rank );
		return ask;
	}

	// ---- Asking the backend

	/// <summary>Starts something that ends with an answer; the actor's menu follows it.</summary>
	public SUNetJob Begin( string actor, string kind, string text, Action<SUNetReply> done )
	{
		foreach ( var number in _jobs.Keys.ToList() )
			if ( _jobs[number].Actor == actor && _jobs[number].State != "pending" ) _jobs.Remove( number );
		var job = new SUNetJob { Number = _nextJob++, Actor = actor, Kind = kind, Text = text, Done = done };
		_jobs[job.Number] = job;
		_shown = -1;
		return job;
	}

	/// <summary>The newest thing this staff member asked for; null for none.</summary>
	public SUNetJob Job( string actor )
	{
		SUNetJob newest = null;
		foreach ( var job in _jobs.Values )
			if ( job.Actor == actor && (newest is null || job.Number > newest.Number) ) newest = job;
		return newest;
	}

	void Finish( string kind, bool ok, string text )
	{
		foreach ( var job in _jobs.Values )
		{
			if ( job.Kind != kind || job.State != "pending" ) continue;
			job.State = ok ? "ok" : "failed";
			job.Text = text;
			job.Url = "";
			job.Code = "";
			_shown = -1;
		}
	}

	void ShowSignIn()
	{
		foreach ( var job in _jobs.Values )
		{
			if ( job.Kind != "link" || job.State != "pending" || job.Url == _sync.SignInUrl ) continue;
			job.Url = _sync.SignInUrl;
			job.Code = _sync.Code;
			_shown = -1;
		}
	}

	void Replies( SuperuserHostState state, SuperuserHost host )
	{
		for ( var i = 0; i < 16; i++ )
		{
			var reply = _sync.TakeReply();
			if ( reply is null ) return;
			if ( reply.Tag == "leave" )
			{
				Finish( "unlink", true, reply.Ok ? "This server left the network." : "This server left the network. The backend couldn't be told: remove it under Servers on another server." );
				Forget( state, host );
				return;
			}
			if ( reply.Tag.StartsWith( "remote:" ) )
			{
				state.Remote.Reply( state, reply );
				continue;
			}
			if ( reply.Tag.StartsWith( "history:" ) )
			{
				Heard( state, reply );
				continue;
			}
			var number = SuperuserArgumentParser.IsInteger( reply.Tag ) ? (int)SuperuserArgumentParser.ReadInteger( reply.Tag ) : 0;
			if ( !_jobs.ContainsKey( number ) ) continue;
			var job = _jobs[number];
			job.State = reply.Ok ? "ok" : "failed";
			job.Text = reply.Error;
			job.Done?.Invoke( reply );
			var caller = state.FindPlayer( job.Actor );
			if ( job.Text != "" ) state.Notify( host, caller, job.Text );
			_shown = -1;
		}
	}

	/// <summary>A player's punishments on every server, newest first; null while they are on their way (the list "network.history" then changes).</summary>
	public JsonArray History( string steamId )
	{
		var now = RealTime.NowDouble;
		if ( _histories.ContainsKey( steamId ) && now - _historyAt[steamId] < HistorySeconds ) return _histories[steamId];
		if ( !IsLinked || !_sync.Online ) return KnownHistory( steamId );
		if ( !_historyAt.ContainsKey( steamId ) || now - _historyAt[steamId] >= HistorySeconds )
		{
			if ( _histories.Count > 64 )
			{
				_histories.Clear();
				_historyAt.Clear();
			}
			_histories.Remove( steamId );
			_historyAt[steamId] = now;
			_sync.Ask( "history", "&q=" + steamId, "history:" + steamId );
		}
		return null;
	}

	// Without the backend: what is in force
	JsonArray KnownHistory( string steamId )
	{
		var rows = new JsonArray();
		var known = Book.Of( steamId );
		if ( known is null ) return rows;
		for ( var i = known.Count - 1; i >= 0; i-- ) rows.Add( JsonNode.Parse( known[i].Text ) );
		return rows;
	}

	void Heard( SuperuserHostState state, SUNetReply reply )
	{
		var steamId = reply.Tag.Substring( 8 );
		if ( reply.Ok ) _histories[steamId] = SUNetJson.List( reply.Json, "punishments" ) ?? new JsonArray();
		else _historyAt.Remove( steamId );
		state.Menu.Bump( "network.history" );
	}

	/// <summary>Forgets a player's fetched history: something about them changed.</summary>
	public void ForgetHistory( string steamId )
	{
		_histories.Remove( steamId );
		_historyAt.Remove( steamId );
	}

	// ---- Leaving

	/// <summary>Leaves the network: the backend is told, and within a few seconds this server forgets everything of it.</summary>
	public void Leave( SuperuserHostState state, SuperuserHost host )
	{
		if ( _sync.State == SUNetSync.Pairing || _sync.State == SUNetSync.Revoked || !_sync.Online )
		{
			var known = _sync.State != SUNetSync.Pairing && _sync.State != SUNetSync.Revoked;
			Finish( "unlink", true, known ? "This server left the network. The backend couldn't be told: remove it under Servers on another server." : "This server left the network." );
			Forget( state, host );
			return;
		}
		_sync.Leave();
		_dropAt = RealTime.NowDouble + 10.0;
	}

	void Forget( SuperuserHostState state, SuperuserHost host )
	{
		_dropAt = 0.0;
		Finish( "unlink", true, "This server left the network." );
		state.Remote.Unlinked( state, host );
		if ( _link is not null ) _link.Clear();
		_link = null;
		_sync.Drop();
		_linkVersion = _sync.LinkVersion;
		_sync = new SUNetSync( new SuperuserRemoteNativeText() );
		_linkVersion = _sync.LinkVersion;
		_profile = "";
		_histories.Clear();
		_historyAt.Clear();
		SuperuserRemoteCopies.Remove( _disk, SUNetConfig.Path );
		SUNetBook.Delete( _disk );
		state.Data.Ledger.Elsewhere = null;
		state.WriteModuleData( SuperuserWarningDelivery.FileModule, SUNetOutbox.FileName, null );
		state.Rebuild( host );
		state.GagsChanged( host );
		_shown = -1;
	}

	/// <summary>How many changes wait to be sent.</summary>
	public int Waiting => _sync.Outbox.Made.Count + _sync.Outbox.Staff.Count;
}
