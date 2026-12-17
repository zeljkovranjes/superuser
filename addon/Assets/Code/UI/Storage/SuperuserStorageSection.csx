/// <summary>
/// Where the server's data is, for owners: a one-line answer with a status pill, then two cards, "This server"
/// (<see cref="SuperuserStorageLocal"/>: status, convert, flush) and "Remote database" (<see cref="SuperuserStorageRemote"/>),
/// the one in use marked. One request at a time: a conversion in progress asks for the status every second; while the
/// page shows, <c>storage remote</c> is asked every second while the host connects, uploads or restores, else every
/// five seconds, never while another request waits.
/// </summary>
public sealed class SuperuserStorageSection : SuperuserMenuSection
{
	const string StatusCommand = "storage status";
	const string ConvertCommand = "storage convert";
	const string FlushCommand = "storage flush";
	const string RemoteCommand = "storage remote";
	const string CrashRisk = "A crash can lose up to 45 seconds of changes. A clean shutdown saves all pending changes.";
	const float PollSeconds = 1f;
	const float ReplySeconds = 15f;
	const float WriteSeconds = 120f;
	const float RemoteBusySeconds = 1f;
	const float RemoteIdleSeconds = 5f;

	Sandbox.UI.Panel _body;
	Sandbox.UI.Label _where;
	Sandbox.UI.Panel _pill;
	SuperuserButton _refresh;
	SuperuserModal _dialog;
	SuperuserStorageLocal _local = new SuperuserStorageLocal();
	SuperuserStorageRemote _remote = new SuperuserStorageRemote();
	SuperuserMenuResult _pending;
	// What the pending request is: status, convert, flush, remote, or a remote action (connect, upload, ...)
	string _kind = "";
	// One remote action asked while another request waited: sent when that one is answered
	string _queuedKind = "";
	string _queuedLine = "";
	string _mode = "";
	float _nextPoll;
	float _nextRemote;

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
		var header = body.AddChild<Sandbox.UI.Panel>( "storage-header" );
		_where = SuperuserStorageParts.Text( header, "", "storage-where-line" );
		_pill = SuperuserStorageParts.Pill( header );
		System.Action refresh = Refresh;
		_refresh = header.AddChild( new SuperuserButton( SuperuserLocale.Text( "Refresh" ), "ghost", refresh ) );
		var cards = body.AddChild<Sandbox.UI.Panel>( "storage-cards" );
		System.Action act = Act;
		_local.Build( cards, act );
		_remote.Build( cards, this );
		SuperuserStorageParts.Text( body, "Logs, screenshots and backups always stay on this server.", "storage-note" );
		Header();
	}

	public override void Shown()
	{
		_nextRemote = 0f;
		if ( _pending is null ) Refresh();
	}

	public override void Hidden()
	{
		// The confirmation lives on the menu root, outside the section withdrawn on loss of ownership.
		if ( _dialog is not null ) _dialog.Close();
		_remote.Close();
	}

	void Refresh()
	{
		Run( StatusCommand, "Checking server storage..." );
	}

	void Act()
	{
		if ( _mode == "sharded" )
		{
			Run( FlushCommand, "Saving pending changes..." );
			return;
		}
		if ( _mode != "legacy" || _dialog is not null ) return;
		var modal = SuperuserModal.Open( _body, "m", SuperuserLocale.Text( "Convert to buffered database storage?" ), "" );
		_dialog = modal;
		System.Action closed = () => { _dialog = null; };
		modal.Layer.Closed = closed;
		Label( modal.Body, "The server switches to the new files without a restart. Large histories may take some time to copy." );
		Label( modal.Body, "Back up the entire superuser folder first. Converted JSON files may be removed. There is no automatic rollback." );
		Label( modal.Body, CrashRisk );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		System.Action convert = () =>
		{
			modal.Close();
			Run( ConvertCommand, "Converting server data..." );
		};
		modal.AddAction( SuperuserLocale.Text( "Convert" ), "primary", convert ).Tooltip = "/" + ConvertCommand;
	}

	static void Label( Sandbox.UI.Panel parent, string text )
	{
		parent.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( text ) ) ).AddClass( "modal-text" );
	}

	void Run( string command, string progress )
	{
		var data = SuperuserMenuSections.Data( _body );
		if ( _pending is not null || !data.IsOwner() ) return;
		var id = data.Run( command );
		_pending = data.Result( id );
		_kind = command == StatusCommand ? "status" : command == FlushCommand ? "flush" : "convert";
		if ( _pending is null ) Show( "", SuperuserLocale.Text( "Couldn't send request." ), "error" );
		else if ( _mode != "converting" ) Show( _mode, SuperuserLocale.Text( progress ), "pending" );
	}

	/// <summary>
	/// Sends a remote storage request for the page: <paramref name="kind"/> "remote" (the status) or the action of a
	/// <c>storage</c> command line. An action asked while another request waits goes out once that one is answered.
	/// </summary>
	public void Ask( string kind, string line )
	{
		if ( _pending is not null )
		{
			if ( kind == "remote" ) return;
			_queuedKind = kind;
			_queuedLine = line;
			return;
		}
		var data = SuperuserMenuSections.Data( _body );
		if ( !data.IsOwner() )
		{
			if ( kind != "remote" ) _remote.Answered( kind, false, SuperuserLocale.Text( "Only owners manage storage." ) );
			return;
		}
		_pending = data.Result( data.Run( line ) );
		_kind = kind;
		if ( _pending is null && kind != "remote" ) _remote.Answered( kind, false, SuperuserLocale.Text( "Couldn't send request." ) );
	}

	public override void Update()
	{
		if ( _pending is null )
		{
			Next();
			return;
		}
		var result = _pending;
		if ( result.State == "pending" )
		{
			var timeout = _kind == "flush" || _kind == "convert" ? WriteSeconds : ReplySeconds;
			if ( RealTime.Now - result.AskedAt < timeout ) return;
			_pending = null;
			Unanswered( result );
			return;
		}
		_pending = null;
		if ( _kind == "status" || _kind == "flush" || _kind == "convert" ) Answer( result );
		else RemoteAnswer( result );
	}

	// Nothing waits: a queued remote action, the conversion's status, or the remote status when it is due
	void Next()
	{
		if ( _queuedLine != "" )
		{
			var kind = _queuedKind;
			var line = _queuedLine;
			_queuedKind = "";
			_queuedLine = "";
			Ask( kind, line );
			return;
		}
		if ( _mode == "converting" && RealTime.Now >= _nextPoll )
		{
			Refresh();
			return;
		}
		if ( RealTime.Now < _nextRemote ) return;
		_nextRemote = RealTime.Now + RemoteIdleSeconds;
		Ask( "remote", RemoteCommand );
	}

	void Unanswered( SuperuserMenuResult result )
	{
		var kind = _kind;
		if ( kind == "status" || kind == "flush" || kind == "convert" )
		{
			Show( "", SuperuserLocale.Text( "No reply from the server. Refresh to check the current storage mode." ), "error" );
			return;
		}
		Forget( result );
		var said = SuperuserLocale.Text( "No reply from the server." );
		if ( kind == "remote" ) _remote.Unreadable( said );
		else _remote.Answered( kind, false, said );
	}

	// The connect line holds the access key: once the host has it (or never answered), the menu's copy of the line goes
	void Forget( SuperuserMenuResult result )
	{
		if ( _kind == "connect" ) result.Command = "storage connect";
	}

	void RemoteAnswer( SuperuserMenuResult result )
	{
		Forget( result );
		var ok = result.State == "ok";
		if ( _kind != "remote" )
		{
			_remote.Answered( _kind, ok, result.Text );
			_nextRemote = 0f;
			return;
		}
		var status = ok ? SuperuserStorageRemoteStatus.Parse( result.Text ) : null;
		if ( status is null )
		{
			_remote.Unreadable( ok ? SuperuserLocale.Text( "The server sent a remote storage status this menu can't read." ) : result.Text );
			return;
		}
		_remote.Apply( status );
		SuperuserStorageParts.InUse( _local.Card, !_remote.InUse );
		var sending = _remote.InUse && status.State == "synced";
		_local.Counts( status.LocalRecords, status.LocalBytes, sending );
		Header();
		if ( _remote.Moving ) _nextRemote = RealTime.Now + RemoteBusySeconds;
	}

	void Answer( SuperuserMenuResult result )
	{
		var text = result.Text;
		var status = _kind == "status";
		if ( result.State != "ok" )
		{
			var mode = status ? "" : _mode;
			if ( status && text.StartsWith( "Conversion failed: " ) ) mode = "legacy";
			Show( mode, text != "" ? text : SuperuserLocale.Text( "The server refused it." ), "error" );
			return;
		}
		if ( text == "converting" )
		{
			_nextPoll = RealTime.Now + PollSeconds;
			if ( _mode != "converting" ) Show( "converting", SuperuserLocale.Text( "Copying server data. Large histories may take some time." ), "pending" );
			return;
		}
		if ( !status )
		{
			Show( "sharded", text, "ok" );
			return;
		}
		if ( text != "legacy" && text != "sharded" && text != "custom" && text != "session" )
		{
			Show( "", SuperuserLocale.Text( "The server returned an unknown storage mode." ), "error" );
			return;
		}
		var converted = _mode == "converting" && text == "sharded";
		Show( text, converted ? SuperuserLocale.Text( "Conversion complete." ) : "", "ok" );
		// A conversion makes remote storage possible: ask again at once
		if ( converted ) _nextRemote = 0f;
	}

	void Show( string mode, string message, string tone )
	{
		_mode = mode;
		var busy = tone == "pending";
		_refresh.SetEnabled( !busy, message );
		if ( !busy ) _refresh.Tooltip = "/" + StatusCommand;
		_local.Show( mode, message, tone, busy );
		Header();
	}

	void Header()
	{
		var status = _remote.Status;
		_where.Text = SuperuserLocale.Text( SuperuserStorageRemoteWords.Where( _mode, status ) );
		SuperuserStorageParts.State( _pill, SuperuserLocale.Text( SuperuserStorageRemoteWords.Pill( _mode, status ) ), SuperuserStorageRemoteWords.PillTone( _mode, status ) );
	}
}
