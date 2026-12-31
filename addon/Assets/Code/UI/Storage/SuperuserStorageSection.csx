/// <summary>Backend selection is a preview. Only owner commands, never selecting or polling, can change storage.</summary>
public sealed class SuperuserStorageSection : SuperuserMenuSection
{
	const float ReplySeconds = 15f;
	const float WriteSeconds = 120f;
	Sandbox.UI.Panel _body;
	Sandbox.UI.Panel _column;
	SuperuserStatusMark _denied;
	SuperuserMenuData _data;
	SuperuserModal _dialog;
	Sandbox.UI.Label _where;
	Sandbox.UI.Label _detail;
	Sandbox.UI.Label _test;
	Sandbox.UI.Label _problem;
	SuperuserChip _badge;
	SuperuserButton _refresh;
	SuperuserButton _disk;
	SuperuserButton _database;
	SuperuserStorageLocal _local = new SuperuserStorageLocal();
	SuperuserStorageRemote _remote = new SuperuserStorageRemote();
	SuperuserMenuResult _pending;
	string _kind = "";
	string _mode = "";
	string _error = "";
	bool _shown;
	bool _selected;
	bool _preview;
	bool _checking;
	bool _canRemote;
	float _nextPoll;
	float _refreshedUntil;
	float _testReadyAt;
	string _testProblem = "";

	public SuperuserStorageRemoteStatus Status { get; private set; }
	public override string Id() => "storage";
	public override string Title() => SuperuserLocale.Text( "Storage" );
	public override string Icon() => "save";
	public override int Order() => 55;
	public override string Permission() => SuperuserPermissions.StorageManage;
	public override float PopWidth() => 780f;
	public override float PopHeight() => 560f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.StyleSheet.Load( "/Code/UI/Storage/SuperuserStorage.scss" );
		body.AddClass( "superuser-scroll" );
		body.CanDragScroll = false;
		_denied = SuperuserEmptyState.Add( body, SuperuserLocale.Text( "Only owners manage storage." ) );
		_column = body.AddChild<Sandbox.UI.Panel>( "storage-column hidden" );
		var banner = _column.AddChild<Sandbox.UI.Panel>( "storage-banner ui-card" );
		var words = banner.AddChild<Sandbox.UI.Panel>( "storage-summary" );
		var title = words.AddChild<Sandbox.UI.Panel>( "storage-title" );
		_where = SuperuserStorageParts.Text( title, "", "storage-name" );
		_badge = SuperuserStatusBadge.Add( title, SuperuserLocale.Text( "Checking" ), "pending" );
		_detail = SuperuserStorageParts.Text( words, "", "storage-meta" );
		_test = SuperuserStorageParts.Text( words, "", "storage-meta hidden" );
		System.Action refresh = Check;
		_refresh = SuperuserStorageParts.Button( banner, "Refresh", "secondary", refresh );
		_problem = SuperuserStorageParts.Text( _column, "", "storage-message hidden" );
		var connection = _column.AddChild<Sandbox.UI.Panel>( "storage-connection" );
		SuperuserSectionHeader.Add( connection, SuperuserLocale.Text( "Connection & Sync Control" ) );
		var cards = connection.AddChild<Sandbox.UI.Panel>( "storage-choices" );
		System.Action disk = () => { Select( false ); };
		_disk = SuperuserStorageParts.Choice( cards, "save", "Local Disk", "Keep records on this host without a remote copy.", disk );
		System.Action database = () => { Select( true ); };
		_database = SuperuserStorageParts.Choice( cards, "globe", "Remote Database", "Mirror local records to your service. One server writes at a time.", database );
		_remote.Build( connection, this );
		_local.Build( _column, this );
	}

	public override void Shown()
	{
		_data = SuperuserMenuSections.Data( _body );
		_shown = true;
		_canRemote = Allowed( true );
		if ( !Allowed( false ) ) Render();
		else if ( _pending is null ) Refresh();
		else Render();
	}

	public override void Hidden()
	{
		_shown = false;
		if ( _dialog is not null ) _dialog.Close();
		_remote.Clear();
		_testProblem = "";
		Status = null;
		_preview = false;
		_selected = false;
		if ( _kind == "status" || _kind == "remote" )
		{
			_pending = null;
			_checking = false;
		}
		// An unsent secret must not outlive its screen or be dispatched after an access change.
		if ( _pending is not null && _kind == "connect" )
		{
			_pending.Command = "storage connect";
			if ( !_pending.Sent )
			{
				_pending.Sent = true;
				_data.Answer( _pending.Request, false, SuperuserLocale.Text( "Connection cancelled." ) );
			}
		}
	}

	bool Allowed( bool remote )
	{
		return _shown && _body.IsValid() && _data.IsOwner() && _data.Has( SuperuserPermissions.StorageManage ) && (!remote || _data.Has( SuperuserPermissions.StorageRemote ));
	}

	// An idle poll may be superseded by a click. Never queue another command containing an access key.
	bool Busy() => _checking || (_pending is not null && _kind != "remote") || (Status is not null && Status.Test == "testing");

	public bool CanRemote()
	{
		return Allowed( true ) && !Busy() && _mode == "sharded" && Status is not null && Status.CanUse;
	}

	void Select( bool remote )
	{
		if ( !Allowed( remote ) || _dialog is not null ) return;
		_preview = true;
		_selected = remote;
		Render();
	}

	bool TestAvailable() => Status is not null && Status.CanUse && Status.HasKey;

	void Check()
	{
		if ( !TestAvailable() )
		{
			Refresh();
			return;
		}
		if ( !CanRemote() || RealTime.Now < _testReadyAt ) return;
		_testProblem = "";
		_testReadyAt = RealTime.Now + 5f;
		Request( "test", "storage test" );
		Render();
	}

	void Refresh()
	{
		if ( !Allowed( false ) || Busy() ) return;
		_checking = true;
		_error = "";
		_refreshedUntil = 0f;
		Request( "status", "storage status" );
		Render();
	}

	public void LocalAction( string action )
	{
		if ( !Allowed( false ) || Busy() ) return;
		if ( action == "convert" )
		{
			if ( _mode != "legacy" ) return;
		}
		else if ( _mode != "sharded" || (action != "backup" && action != "flush") ) return;
		_local.Result( "", "pending" );
		Request( action, "storage " + action );
		Render();
	}

	public void Send( string action, string line )
	{
		if ( !CanRemote() || !SuperuserRemoteAccess.IsRemote( action ) || action == "remote" ) return;
		_remote.Result( "", "pending" );
		Request( action, line );
		Render();
	}

	void Request( string kind, string line )
	{
		if ( !Allowed( SuperuserRemoteAccess.IsRemote( kind ) ) ) return;
		_kind = kind;
		_pending = _data.Result( _data.Run( line ) );
		if ( _pending is null ) Answer( false, SuperuserLocale.Text( "Couldn't send request." ) );
	}

	public override void Update()
	{
		if ( !_shown ) return;
		if ( !Allowed( false ) || _canRemote != Allowed( true ) )
		{
			Hidden();
			_pending = null;
			_checking = false;
			_column.AddClass( "hidden" );
			_denied.RemoveClass( "hidden" );
			if ( _data.IsOwner() && _data.Has( SuperuserPermissions.StorageManage ) ) Shown();
			return;
		}
		if ( _testReadyAt > 0f && RealTime.Now >= _testReadyAt )
		{
			_testReadyAt = 0f;
			if ( TestAvailable() ) _refresh.SetEnabled( !Busy(), "" );
		}
		if ( _refreshedUntil > 0f && RealTime.Now >= _refreshedUntil )
		{
			_refreshedUntil = 0f;
			if ( !TestAvailable() && !_checking ) _refresh.Text = SuperuserLocale.Text( "Refresh" );
		}
		if ( _pending is null )
		{
			if ( RealTime.Now < _nextPoll ) return;
			if ( _mode == "converting" ) Request( "status", "storage status" );
			else if ( _canRemote && _mode == "sharded" ) Request( "remote", "storage remote" );
			return;
		}
		var result = _pending;
		if ( _kind == "connect" && result.Sent ) result.Command = "storage connect";
		if ( result.State == "pending" )
		{
			var timeout = _kind == "flush" || _kind == "convert" || _kind == "backup" ? WriteSeconds : ReplySeconds;
			if ( RealTime.Now - result.AskedAt < timeout ) return;
			if ( !result.Sent ) result.Sent = true;
			if ( _kind == "connect" ) result.Command = "storage connect";
			_data.Answer( result.Request, false, SuperuserLocale.Text( "No reply from the server. Refresh to check the current state." ) );
		}
		_pending = null;
		Answer( result.State == "ok", result.Text );
	}

	void Answer( bool ok, string text )
	{
		if ( !ok && text == "" ) text = SuperuserLocale.Text( "The server refused it." );
		if ( _kind == "status" || _kind == "convert" )
		{
			var converting = _mode == "converting" || _kind == "convert";
			if ( !ok )
			{
				_mode = _kind == "convert" || text.StartsWith( "Conversion failed: " ) ? "legacy" : "";
				_error = text;
				_local.Result( "", "" );
			}
			else if ( text == "legacy" || text == "sharded" || text == "custom" || text == "session" || text == "converting" )
			{
				_mode = text;
				_error = "";
				if ( converting && text == "sharded" ) _local.Result( SuperuserLocale.Text( "Conversion complete." ), "ok" );
			}
			else
			{
				_mode = "";
				_error = SuperuserLocale.Text( "Unknown storage mode." );
			}
			if ( _mode != "sharded" || !_canRemote ) Status = null;
			else
			{
				_checking = true;
				Request( "remote", "storage remote" );
				Render();
				return;
			}
		}
		else if ( _kind == "remote" )
		{
			Status = ok ? SuperuserStorageRemoteStatus.Parse( text ) : null;
			_error = !ok ? text : Status is null ? SuperuserLocale.Text( "Couldn't read the remote storage status." ) : "";
			if ( !_preview && Status is not null ) _selected = SuperuserStorageRemoteWords.Connected( Status );
		}
		else if ( _kind == "test" )
		{
			_testProblem = ok ? "" : text;
			if ( ok )
			{
				_checking = true;
				Request( "remote", "storage remote" );
			}
			Render();
			return;
		}
		else if ( _kind == "flush" || _kind == "backup" )
		{
			if ( ok ) _local.Flushed();
			_local.Result( text, ok ? "ok" : "error" );
			_nextPoll = 0f;
			Render();
			return;
		}
		else
		{
			_remote.Result( ok ? "" : text, "error" );
			if ( ok && _kind != "connect" ) SuperuserToasts.Show( _body, text, "ok", "", null );
			if ( ok && (_kind == "connect" || _kind == "disconnect") )
			{
				_testProblem = "";
				_testReadyAt = 0f;
			}
			if ( ok && _kind == "disconnect" )
			{
				_selected = false;
				_remote.Clear();
			}
			_checking = true;
			Request( "remote", "storage remote" );
			Render();
			return;
		}
		if ( _checking && _error == "" && !TestAvailable() ) _refreshedUntil = RealTime.Now + 1.5f;
		_checking = false;
		var follow = _mode == "converting" || SuperuserStorageRemoteWords.Moving( Status ) || (Status is not null && Status.Test == "testing");
		_nextPoll = RealTime.Now + (follow ? 1f : 5f);
		Render();
	}

	void Render()
	{
		var allowed = Allowed( false );
		_column.SetClass( "hidden", !allowed );
		_denied.SetClass( "hidden", allowed );
		if ( !allowed ) return;
		var busy = Busy();
		var missing = _mode == "sharded" && !_canRemote;
		var state = _error != "" ? "Error" : missing ? "Restricted" : SuperuserStorageRemoteWords.Pill( _mode, Status );
		var tone = _error != "" ? "error" : missing ? "muted" : SuperuserStorageRemoteWords.PillTone( _mode, Status );
		_where.Text = SuperuserLocale.Text( SuperuserStorageRemoteWords.Where( _mode, Status ) );
		_badge.Set( SuperuserLocale.Text( state ), tone );
		_detail.Text = _local.Detail( _mode, Status );
		_detail.SetClass( "hidden", _detail.Text == "" );
		var test = TestAvailable();
		var testing = test && (Status.Test == "testing" || (_kind == "test" && _pending is not null));
		_refresh.SetEnabled( !busy && _mode != "converting" && (!test || RealTime.Now >= _testReadyAt), "" );
		_refresh.Text = SuperuserLocale.Text( test ? "Test Connection" : _refreshedUntil > 0f ? "Refreshed" : "Refresh" );
		SuperuserLatticeLoader.SetBusy( _refresh, testing || _checking );
		var result = "";
		if ( test && !testing && !_checking )
		{
			if ( _testProblem != "" ) result = _testProblem;
			else if ( Status.Test == "failed" ) result = SuperuserLocale.Text( "Connection test failed. Check the service URL and access key." );
			else if ( Status.Test == "ok" )
			{
				result = SuperuserLocale.Text( "Connection test passed" );
				if ( Status.LatencyMs >= 0f ) result += " · " + Status.LatencyMs.ToString( "N0" ) + " ms";
			}
		}
		_test.Text = result;
		_test.SetClass( "hidden", result == "" );
		SuperuserStorageParts.Message( _problem, _error, "error" );
		_disk.SetClass( "selected", !_selected );
		_database.SetClass( "selected", _selected );
		_database.SetEnabled( _canRemote, "" );
		_remote.Show( _selected, _mode, Status, busy );
		_local.Show( _mode, Status, state, busy );
	}

	// A modal can outlive a poll. Never apply an earlier decision to a different store or a newly staged restore.
	public void Confirm( bool remote, string title, string first, string second, string label, System.Action confirmed )
	{
		if ( _dialog is not null || !Allowed( remote ) || Busy() || (remote && !CanRemote()) ) return;
		var expected = Status;
		var mode = _mode;
		var modal = SuperuserModal.Open( _body, "sm", SuperuserLocale.Text( title ), "" );
		_dialog = modal;
		System.Action closed = () => { _dialog = null; };
		modal.Layer.Closed = closed;
		SuperuserStorageParts.Text( modal.Body, first, "modal-text" );
		SuperuserStorageParts.Text( modal.Body, second, "modal-text" );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		System.Action yes = () =>
		{
			if ( _dialog != modal || !modal.IsValid() ) return;
			modal.Close();
			if ( !Allowed( remote ) ) return;
			if ( _mode != mode || Busy() || (remote && (!CanRemote() || !SameStore( expected, Status ))) )
			{
				SuperuserToasts.Show( _body, SuperuserLocale.Text( "Storage changed. Review the latest status and try again." ), "error", "", null );
				return;
			}
			confirmed();
		};
		modal.AddAction( SuperuserLocale.Text( label ), "destructive", yes );
	}

	static bool SameStore( SuperuserStorageRemoteStatus before, SuperuserStorageRemoteStatus now )
	{
		return before.Url == now.Url && before.Mode == now.Mode && before.HasKey == now.HasKey && before.State == now.State
			&& before.Writer == now.Writer && before.Complete == now.Complete && before.RemoteRecords == now.RemoteRecords;
	}
}
