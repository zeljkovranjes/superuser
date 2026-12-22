/// <summary>A VM-local inbox and journal. Staff commands and authorized tables can read entries; only commands request media.</summary>
public sealed class SBEvidence
{
	SBInstance _script;
	SuperuserHostState _state;
	SBEvidenceJournal _journal;
	SBEvidenceJournal Book => _journal ??= new SBEvidenceJournal( _script );
	public JsonObject Find( string id ) => Book.Find( id );
	SBEvidenceRecorder _recorder;
	SBValue _latest;
	List<string> _problems = new List<string>();
	List<Connection> _senders = new List<Connection>();
	List<string> _topics = new List<string>();
	List<int> _values = new List<int>();
	SuperuserRateLimiter _inbox;
	int _dropped;

	public SBEvidence( SBInstance script )
	{
		_script = script;
		_state = script.State;
	}

	SuperuserHost Host()
	{
		if ( !SuperuserHost.IsHostMachine() || !_state.IsReady || _script.Failed ) return null;
		var host = SuperuserHost.Find( Game.ActiveScene );
		return host is not null && host.State == _state && !host.Scene.IsLoading ? host : null;
	}

	public static Connection Visible( SuperuserHostState state, string id )
	{
		if ( id is null || state.Vanish.IsVanished( id ) ) return null;
		var player = state.FindPlayer( id );
		if ( player is null || player.IsDedicatedServer || !player.IsActive && !player.IsHost || state.Departures.Connected( player.Id.ToString() ) != id ) return null;
		return player;
	}

	// Only a declared journal can join an existing protected log stream. No new access through the All filter.
	public static bool Stream( SuperuserHostState state, string actor, string category, List<SuperuserMenuLogEntry> output )
	{
		if ( !state.Has( actor, SuperuserPermissions.AuditRead ) ) return false;
		var allowed = false;
		foreach ( var module in state.Modules.Scripts.Active )
		{
			if ( module.Failed || module.Evidence is null || !module.ListensAfterRun( "ui.query" ) ) continue;
			foreach ( var declaration in module.Program.Ui )
			{
				if ( declaration.Kind != "ui.records" ) continue;
				var view = new SBViewWire { Spec = declaration };
				if ( view.Arg( "journal", -1, "" ) != category || !state.Has( actor, view.Arg( "perm", -1, "" ) ) ) continue;
				if ( output is null ) return true;
				allowed = true;
				module.Evidence.Collect( category, output, actor );
				break;
			}
		}
		return allowed;
	}

	void Collect( string category, List<SuperuserMenuLogEntry> output, string actor )
	{
		var book = Book;
		var links = SBArchiveLinks.For( _state, _state.FindPlayer( actor ), _script.Program.Id );
		for ( int i = book.Entries.Count - 1; i >= 0; i-- )
		{
			var item = book.Entries[i] as JsonObject;
			if ( Get( item, "category" ) != category ) continue;
			var finding = new SuperuserMenuLogEntry();
			finding.Id = Get( item, "id" );
			finding.Kind = category;
			finding.AtTicks = SuperuserMenuJson.Ticks( item["at"].GetValue<long>() );
			finding.Arrival = book.Arrival( finding.Id );
			finding.ActorSteamId = Get( item, "actor" );
			finding.ActorName = finding.ActorSteamId == "" ? _script.Program.Title : SuperuserMenuJson.Name( _state, finding.ActorSteamId );
			finding.TargetSteamId = Get( item, "target" );
			finding.TargetName = Get( item, "name" );
			var summary = Get( item, "summary" );
			finding.Command = summary.Split( '|' )[0].Trim();
			finding.Text = Get( item, "details" );
			finding.Message = summary;
			finding.Outcome = finding.ActorSteamId == "" ? "flagged" : "success";
			if ( links is not null && links.ContainsKey( finding.Id ) )
			{
				var link = links[finding.Id];
				if ( link.Target == finding.TargetSteamId ) { finding.ArchiveId = link.Id; finding.ArchiveCommand = link.Command; }
			}
			output.Add( finding );
		}
	}

	bool Hidden( string actor, string target, string author ) => SuperuserMenuPlayerLists.Hidden( _state, actor, target )
		|| author != "" && SuperuserMenuPlayerLists.Hidden( _state, actor, author );

	// Only the declared journal and selected subject enter this read-only projection. Never expose the raw rows to the VM.
	public List<JsonObject> Feed( string actor, string subject, string category )
	{
		var rows = new List<JsonObject>();
		var entries = Book.Entries;
		for ( int i = entries.Count - 1; i >= 0; i-- )
		{
			var item = (JsonObject)entries[i];
			if ( Get( item, "target" ) != subject || Get( item, "category" ) != category || Hidden( actor, subject, Get( item, "actor" ) ) ) continue;
			rows.Add( item );
		}
		return rows;
	}

	public JsonArray Rows( string actor, string subject, string category )
	{
		var rows = new JsonArray();
		var findings = new List<SuperuserMenuLogEntry>();
		Collect( category, findings, actor );
		foreach ( var item in findings )
		{
			if ( subject != "" && item.TargetSteamId != subject ) continue;
			if ( Hidden( actor, item.TargetSteamId, item.ActorSteamId ) ) continue;
			var row = new JsonObject();
			row["id"] = JsonValue.Create( item.Id );
			row["avatar"] = JsonValue.Create( item.TargetSteamId );
			row["label"] = JsonValue.Create( item.TargetName );
			row["subtitle"] = JsonValue.Create( item.Message );
			row["badge"] = JsonValue.Create( item.Command );
			row["group"] = JsonValue.Create( item.Outcome );
			row["detail"] = JsonValue.Create( item.Text );
			row["at"] = JsonValue.Create( item.AtTicks );
			if ( item.ArchiveId != "" )
			{
				row["archiveId"] = JsonValue.Create( item.ArchiveId );
				row["archiveCommand"] = JsonValue.Create( item.ArchiveCommand );
			}
			rows.Add( row );
			if ( rows.Count >= (subject == "" ? 32 : 12) ) break;
		}
		return rows;
	}

	public bool Post( Connection sender, string topic, long value )
	{
		if ( !_script.ListensAfterRun( "evidence.message" ) || sender is null || Visible( _state, SuperuserHostState.PlayerId( sender ) ) != sender
			|| !SBParser.IsId( topic ) || value < -32768 || value > 32767 ) return false;
		_inbox ??= new SuperuserRateLimiter( 4, 2 );
		var pending = 0;
		foreach ( var owner in _senders ) if ( owner == sender ) pending++;
		if ( pending >= 2 || _senders.Count >= 64 || !_inbox.Allow( sender.Id.ToString(), RealTime.NowDouble, 1 ) )
		{
			if ( _dropped < 2147483647 ) _dropped++;
			return false;
		}
		_senders.Add( sender );
		_topics.Add( topic );
		_values.Add( (int)value );
		return true;
	}

	public void Tick( float now )
	{
		if ( _journal is null && _recorder is null && _senders.Count == 0 ) return;
		var host = Host();
		if ( host is null ) { Stop(); return; }
		_journal?.Sweep();
		_recorder?.Tick( host );
		if ( _senders.Count == 0 ) return;
		var sender = _senders[0];
		var topic = _topics[0];
		var value = _values[0];
		_senders.RemoveAt( 0 );
		_topics.RemoveAt( 0 );
		_values.RemoveAt( 0 );
		var id = SuperuserHostState.PlayerId( sender );
		if ( Visible( _state, id ) != sender ) return;
		_script.Event( "evidence.message", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( topic ), SBDataValue.Int( value ) } );
	}

	public void Stop()
	{
		foreach ( var key in _problems ) _state.Menu.ClearProblem( key );
		_problems.Clear();
		_senders.Clear();
		_topics.Clear();
		_values.Clear();
		_inbox = null;
		_recorder = null;
		_journal = null;
		_latest = null;
	}

	bool Notice( SuperuserHost host, string name, List<SBValue> args )
	{
		var prefix = _script.Program.Id + ".";
		if ( name == "evidence.clear" )
		{
			var key = prefix + args[0].Text;
			if ( !_problems.Remove( key ) ) return false;
			if ( !_script.Starting ) _state.Menu.ClearProblem( key );
			return true;
		}
		var permission = args[0].Text;
		if ( !SBDataValue.LocalPermission( _script.Program, permission ) || !_script.SpendSignal() ) return false;
		var tag = "[" + _script.Program.Id + "] ";
		if ( name == "evidence.alert" ) return Alert( host, args, tag, permission );
		if ( !SBParser.IsId( args[1].Text ) ) return false;
		var problem = new SuperuserMenuModuleProblem();
		problem.Owner = _script.Program.Id;
		problem.Id = prefix + args[1].Text;
		problem.Permission = permission;
		problem.Severity = args[2].Text;
		problem.Title = tag + SBChatText.Clean( args[3].Text, 160 );
		problem.Detail = SBChatText.Clean( args[4].Text, 256 );
		problem.Section = _script.Program.Id;
		problem.Key = args[1].Text;
		if ( _script.Starting )
		{
			var kept = _problems.Count - (_problems.Contains( problem.Id ) ? 1 : 0);
			if ( SuperuserMenuHost.CheckProblem( problem, kept ) is not null ) return false;
			System.Action publish = () => { if ( _problems.Contains( problem.Id ) ) _state.Menu.Problem( problem ); };
			_script.AfterStart( publish );
		}
		else if ( _state.Menu.Problem( problem ) is not null ) return false;
		if ( !_problems.Contains( problem.Id ) ) _problems.Add( problem.Id );
		return true;
	}

	bool Alert( SuperuserHost host, List<SBValue> args, string tag, string permission )
	{
		if ( !_state.ChatAlertsOn() ) return false;
		var text = tag + SBChatText.Clean( args[1].Text, 320 );
		var scanned = 0;
		var sent = false;
		List<Connection> waiting = null;
		foreach ( var connection in Connection.All )
		{
			if ( ++scanned > SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			var id = SuperuserHostState.PlayerId( connection );
			if ( id is null || _state.FindPlayer( id ) != connection || !_state.IsStaff( id ) || !_state.Has( id, permission ) ) continue;
			if ( _script.Starting ) (waiting ??= new List<Connection>()).Add( connection );
			else _state.Notify( host, connection, text );
			sent = true;
		}
		if ( waiting is not null )
		{
			System.Action deliver = () =>
			{
				foreach ( var player in waiting ) _state.Notify( host, player, text );
			};
			_script.AfterStart( deliver );
		}
		// Only the returned value itself, never a supplied ID or a later read, can annotate a fresh append.
		if ( sent && args.Count > 3 && args[2] == _latest )
		{
			_latest = null;
			Book.Subtitle( args[2].Text, args[3].Text );
		}
		return sent;
	}

	string Staff( Connection caller, string permission )
	{
		var id = SuperuserHostState.PlayerId( caller );
		return id is not null && _state.FindPlayer( id ) == caller && _state.IsStaff( id ) && _state.Has( id, permission )
			&& _state.Has( id, SuperuserPermissions.AuditRead ) ? id : null;
	}

	bool MayAct( string actor, string permission, string target ) => actor != target && _state.Resolver.Immunity( actor ) > _state.Resolver.Immunity( target )
		&& _state.Resolver.MayAct( actor, permission, target ).IsAllowed;

	static string Get( JsonObject row, string key ) => SBEvidenceJournal.Get( row, key );

	string Field( JsonObject row, string key, string actor )
	{
		switch ( key )
		{
			case "target": case "name": case "category": case "summary": case "details": case "status": case "note": return Get( row, key );
			case "actor": case "reviewer":
				var id = Get( row, key );
				return id != "" && _state.Vanish.IsVanished( id ) ? "" : id;
			case "at": return SuperuserArgumentParser.Whole( row["at"].GetValue<long>() );
			case "clip": return SBEvidenceJournal.Current( row ) ? "true" : "false";
			case "screenshot": return MayAct( actor, SuperuserPermissions.Screenshot, Get( row, "target" ) ) ? _state.Screenshots.Status( Get( row, "shot" ) ) : "";
			case "banned": return _state.Has( actor, SuperuserPermissions.Ban ) ? (Get( row, "ban" ) == "" ? "false" : "true") : "";
		}
		return "";
	}

	public void Screenshot( Connection caller, string permission, List<SBValue> args )
	{
		var host = Host();
		var actor = Staff( caller, permission );
		var target = SBDataValue.Handle( args[0] );
		var player = Visible( _state, target );
		if ( host is null || actor is null || player is null || player.IsHost || !MayAct( actor, permission, target ) || !MayAct( actor, SuperuserPermissions.Screenshot, target ) )
		{
			Superuser.Refuse( "denied", "Screenshot or target unavailable." );
			return;
		}
		var row = Book.Find( args[1].Text );
		if ( row is null || Get( row, "target" ) != target || _state.Screenshots.Status( Get( row, "shot" ) ) != "" || !Book.Writable() )
		{
			Superuser.Refuse( "nochange", "Choose a matching observation without an existing screenshot." );
			return;
		}
		var request = _state.Screenshots.Request( _state, host, caller, "", player, SBChatText.Clean( args[2].Text, SuperuserScreenshotLimits.MaximumReason ) );
		if ( request is null ) { Superuser.Refuse( "denied", _state.Screenshots.Refusal ); return; }
		var next = (JsonObject)row.DeepClone();
		next["shot"] = JsonValue.Create( request.Id );
		if ( !Book.Replace( row, next ) ) Superuser.Refuse( "storage", "Screenshot requested, but the link could not be saved." );
		else Superuser.Reply( "Screenshot requested." );
	}

	bool Shot( SuperuserHost host, string actor, JsonObject row, bool remove )
	{
		var target = Get( row, "target" );
		var shot = Get( row, "shot" );
		if ( shot == "" || !MayAct( actor, SuperuserPermissions.Screenshot, target ) ) return false;
		var record = _state.Screenshots.Record( shot );
		if ( record is null || record.Target != target ) return false;
		if ( remove )
		{
			if ( record.Taker != actor && _state.Resolver.RankGroup( actor ) != SuperuserGroup.OwnerId ) return false;
			if ( !Book.Writable() || !_state.Screenshots.Discard( _state, shot ) ) return false;
			var next = (JsonObject)row.DeepClone();
			next.Remove( "shot" );
			return Book.Replace( row, next );
		}
		if ( !_script.SpendSignal() ) return false;
		var item = new JsonObject();
		item["shot"] = JsonValue.Create( shot );
		item["target"] = JsonValue.Create( target );
		return SBEvidenceTransfer.Send( host, _script.Caller, _script.Permission, item );
	}

	bool Change( SuperuserHost host, string actor, string name, JsonObject row, List<SBValue> args )
	{
		if ( row is null ) return false;
		var target = Get( row, "target" );
		if ( name == "replay.open" ) return Book.Open( row, host );
		if ( name == "evidence.openShot" ) return Shot( host, actor, row, false );
		if ( !MayAct( actor, _script.Permission, target ) ) return false;
		if ( name == "evidence.discard" ) return Shot( host, actor, row, true );
		if ( name == "replay.save" ) return _recorder is not null && _script.Named( args[0] ) && SBDataValue.Handle( args[0] ) == target
			&& _recorder.Save( Book, host, row, args, 2 );
		if ( !Book.Writable() ) return false;
		if ( name == "evidence.remove" ) return Book.Replace( row, null );
		if ( name == "replay.delete" ) return Book.DeleteClip( row );
		var next = (JsonObject)row.DeepClone();
		if ( name == "evidence.review" )
		{
			if ( !SBParser.IsId( args[1].Text ) || args[2].Text.Length > 160 ) return false;
			next["status"] = JsonValue.Create( args[1].Text );
			next["note"] = JsonValue.Create( SBChatText.Clean( args[2].Text, 160 ) );
			next["reviewer"] = JsonValue.Create( actor );
		}
		else if ( name == "evidence.linkBan" )
		{
			if ( !MayAct( actor, SuperuserPermissions.Ban, target ) ) return false;
			var ban = _state.Data.Ledger.Active( target, SuperuserModerationKind.Ban, SuperuserHostState.Now() );
			if ( ban is null ) return false;
			next["ban"] = JsonValue.Create( ban.Id );
		}
		else return false;
		return Book.Replace( row, next );
	}

	public SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		var host = Host();
		if ( host is null ) throw new Exception( "Observation services require the active host." );
		if ( name == "evidence.dropped" ) return SBDataValue.Int( _dropped );
		if ( name == "evidence.post" ) return SBDataValue.Bool( _script.IsCommand && Post( _script.Caller, args[0].Text, SuperuserArgumentParser.ReadInteger( args[1].Text ) ) );
		if ( name == "evidence.alert" || name == "evidence.problem" || name == "evidence.clear" ) return SBDataValue.Bool( Notice( host, name, args ) );
		if ( name.StartsWith( "replay." ) && name != "replay.open" && name != "replay.delete" && name != "replay.save" )
		{
			_recorder ??= new SBEvidenceRecorder( _script );
			return _recorder.Call( host, name, args );
		}
		if ( name == "evidence.append" )
		{
			var target = Visible( _state, SBDataValue.Handle( args[0] ) );
			if ( target is null ) return SBDataValue.Text( "" );
			var id = Book.Append( target, args[1].Text, args[2].Text, args.Count > 3 ? args[3].Text : "" );
			if ( id != "" && _recorder is not null && args.Count > 4 && args[4].Text == "true" ) _recorder.Save( Book, host, Book.Find( id ), args, 5 );
			var result = SBDataValue.Text( id );
			_latest = id == "" ? null : result;
			return result;
		}
		if ( !_script.IsCommand || _script.Caller is null ) throw new Exception( "Staff command required." );
		var actor = Staff( _script.Caller, _script.Permission );
		if ( name == "evidence.present" ) return SBDataValue.Bool( actor is not null && SBEvidencePanel.Present( _script, args ) );
		if ( name == "presets.current" ) return SBDataValue.Text( actor is null || !_state.Has( actor, SuperuserPermissions.SettingsPresets ) ? ""
			: _state.Settings.Registry.PresetOf( _script.Program.Id, args.Count == 0 ? "" : args[0].Text, _state.Data.Settings ) ?? "" );
		if ( name == "evidence.count" || name == "evidence.find" )
		{
			if ( actor is null ) return name == "evidence.count" ? SBDataValue.Int( 0 ) : SBDataValue.Text( "" );
			return Book.Query( name == "evidence.count", args );
		}
		var row = actor is null ? null : Book.Find( args[name == "replay.save" ? 1 : 0].Text );
		if ( name == "evidence.field" ) return SBDataValue.Text( row is null ? "" : Field( row, args[1].Text, actor ) );
		return SBDataValue.Bool( actor is not null && Change( host, actor, name, row, args ) );
	}
}
