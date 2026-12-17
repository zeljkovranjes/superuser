/// <summary>
/// The Storage page's "Remote database" card. Not connected, it invites: what remote storage gives, then the three
/// setup steps (<see cref="SuperuserStorageSetup"/>). Connected: the service and its address, a one-line state,
/// progress while uploading or restoring, its facts, and the actions the state allows; Restore, Replace and
/// Disconnect each behind a confirmation. It only shows and asks: the section sends the requests
/// (<see cref="SuperuserStorageSection.Ask"/>) and hands back the status and the answers.
/// </summary>
public sealed class SuperuserStorageRemote
{
	SuperuserStorageSection _section;
	SuperuserStorageRemoteStatus _status;
	SuperuserStorageSetup _setup = new SuperuserStorageSetup();
	Sandbox.UI.Panel _card;
	Sandbox.UI.Label _about;
	Sandbox.UI.Panel _where;
	Sandbox.UI.Label _service;
	Sandbox.UI.Label _url;
	Sandbox.UI.Panel _line;
	Sandbox.UI.Panel _progress;
	Sandbox.UI.Panel _fill;
	Sandbox.UI.Label _progressText;
	Sandbox.UI.Panel _facts;
	Sandbox.UI.Panel _records;
	Sandbox.UI.Panel _size;
	Sandbox.UI.Panel _answered;
	Sandbox.UI.Panel _waiting;
	Sandbox.UI.Label _explain;
	Sandbox.UI.Panel _choices;
	Sandbox.UI.Panel _buttons;
	SuperuserButton _restore;
	SuperuserButton _replace;
	SuperuserButton _retry;
	SuperuserButton _disconnect;
	Sandbox.UI.Panel _problem;
	SuperuserModal _dialog;
	bool _busy;
	int _percent = -1;

	/// <summary>The last status shown; null before the first.</summary>
	public SuperuserStorageRemoteStatus Status => _status;

	/// <summary>Whether remote storage is in use (the last status said mode remote).</summary>
	public bool InUse => _status is not null && _status.Mode == "remote";

	/// <summary>Whether the host is working through a step that the page should follow every second.</summary>
	public bool Moving => _status is not null && (_status.State == "connecting" || _status.State == "uploading" || _status.State == "restoring");

	public void Build( Sandbox.UI.Panel parent, SuperuserStorageSection section )
	{
		_section = section;
		_card = SuperuserStorageParts.Card( parent, "globe", "Remote database" );
		_about = SuperuserStorageParts.Text( _card, "", "storage-card-about" );
		_where = _card.AddChild<Sandbox.UI.Panel>( "storage-where" );
		_service = SuperuserStorageParts.Text( _where, "", "storage-service" );
		_url = SuperuserStorageParts.Text( _where, "", "storage-url" );
		_line = SuperuserStorageParts.Line( _card, "storage-card-state" );
		_progress = _card.AddChild<Sandbox.UI.Panel>( "storage-progress" );
		_fill = _progress.AddChild<Sandbox.UI.Panel>( "storage-progress-bar" ).AddChild<Sandbox.UI.Panel>( "storage-progress-fill" );
		_progressText = SuperuserStorageParts.Text( _progress, "", "storage-progress-text" );
		_facts = _card.AddChild<Sandbox.UI.Panel>( "storage-facts" );
		_records = SuperuserStorageParts.Fact( _facts, "Records" );
		_size = SuperuserStorageParts.Fact( _facts, "Size" );
		_answered = SuperuserStorageParts.Fact( _facts, "Last answer" );
		_waiting = SuperuserStorageParts.Fact( _facts, "Waiting to send" );
		_setup.Build( _card, this );
		BuildButtons();
		_problem = SuperuserStorageParts.Line( _card, "storage-card-problem" );
		Checking();
	}

	void BuildButtons()
	{
		_explain = SuperuserStorageParts.Text( _card, "", "storage-card-about" );
		_choices = _card.AddChild<Sandbox.UI.Panel>( "storage-choices" );
		System.Action restore = AskRestore;
		_restore = _choices.AddChild( new SuperuserButton( SuperuserLocale.Text( "Restore onto this server" ), "secondary", restore ) );
		System.Action replace = AskReplace;
		_replace = _choices.AddChild( new SuperuserButton( SuperuserLocale.Text( "Replace with this server's records" ), "secondary", replace ) );
		_buttons = _card.AddChild<Sandbox.UI.Panel>( "storage-buttons" );
		System.Action retry = Retry;
		_retry = _buttons.AddChild( new SuperuserButton( SuperuserLocale.Text( "Try again" ), "secondary", retry ) );
		System.Action disconnect = AskDisconnect;
		_disconnect = _buttons.AddChild( new SuperuserButton( SuperuserLocale.Text( "Disconnect" ), "destructive", disconnect ) );
	}

	// Before the first status: only a line saying it is being checked
	void Checking()
	{
		_about.Text = SuperuserLocale.Text( "Checking..." );
		Hide( true );
		SuperuserStorageParts.State( _problem, "", "" );
	}

	void Hide( bool all )
	{
		_where.SetClass( "hidden", all );
		SuperuserStorageParts.State( _line, "", "" );
		_progress.SetClass( "hidden", all );
		_facts.SetClass( "hidden", all );
		_setup.Root.SetClass( "hidden", all );
		_explain.SetClass( "hidden", all );
		_choices.SetClass( "hidden", all );
		_buttons.SetClass( "hidden", all );
	}

	/// <summary>Shows the host's latest <c>storage remote</c> answer.</summary>
	public void Apply( SuperuserStorageRemoteStatus status )
	{
		_status = status;
		SuperuserStorageParts.InUse( _card, status.Mode == "remote" );
		if ( !status.CanUse )
		{
			_about.Text = SuperuserLocale.Text( "Not available on this server." );
			_about.SetClass( "hidden", false );
			Hide( true );
			SuperuserStorageParts.State( _line, status.Why != "" ? status.Why : SuperuserLocale.Text( "This server can't use remote storage." ), "" );
			return;
		}
		var state = status.State;
		var setup = state == "off" || state == "failed";
		_about.Text = SuperuserLocale.Text( state == "off" ? "Keep a live copy in a database you run. Your ranks and bans survive a lost disk or a move to a new machine." : "" );
		_about.SetClass( "hidden", _about.Text == "" );
		_explain.Text = SuperuserLocale.Text( Explain( state ) );
		_explain.SetClass( "hidden", _explain.Text == "" );
		_where.SetClass( "hidden", status.Url == "" || state == "off" );
		_service.Text = status.Service;
		_service.SetClass( "hidden", status.Service == "" );
		_url.Text = status.Url;
		SuperuserStorageParts.State( _line, SuperuserLocale.Text( SuperuserStorageRemoteWords.Doing( status ) ), SuperuserStorageRemoteWords.Tone( status ) );
		_setup.Root.SetClass( "hidden", !setup );
		Progress( status );
		Facts( status );
		Buttons( status );
	}

	// What the choices under it do
	static string Explain( string state )
	{
		switch ( state )
		{
			case "choose": return "Restore loads its records onto this server. Replace sends this server's records in their place.";
			case "paused": return "Restore loads the remote records here. Replace makes this server the one that writes again.";
		}
		return "";
	}

	/// <summary>The status couldn't be read: says why, keeps what it showed.</summary>
	public void Unreadable( string why )
	{
		SuperuserStorageParts.State( _line, why != "" ? why : SuperuserLocale.Text( "Couldn't read the remote storage status." ), "error" );
	}

	void Progress( SuperuserStorageRemoteStatus status )
	{
		var moving = status.State == "uploading" || status.State == "restoring";
		_progress.SetClass( "hidden", !moving );
		if ( !moving ) return;
		_progressText.Text = status.Done.ToString( "N0" ) + " of " + SuperuserStorageRemoteWords.Count( status.Total, "record", "records" );
		var percent = status.Total > 0 ? (int)Math.Clamp( status.Done * 100L / status.Total, 0L, 100L ) : 0;
		if ( percent == _percent ) return;
		_percent = percent;
		_fill.Style.Width = Sandbox.UI.Length.Percent( percent );
	}

	void Facts( SuperuserStorageRemoteStatus status )
	{
		var state = status.State;
		var shown = state != "off" && state != "failed" && state != "connecting" && state != "uploading";
		_facts.SetClass( "hidden", !shown );
		if ( !shown ) return;
		SuperuserStorageParts.Value( _records, status.RemoteRecords.ToString( "N0" ) );
		SuperuserStorageParts.Value( _size, SuperuserLogsTime.Size( status.RemoteBytes ) );
		SuperuserStorageParts.Value( _answered, SuperuserStorageRemoteWords.Ago( status.LastOk ) );
		var waiting = status.Pending > 0 && (state == "synced" || state == "pending" || state == "paused") ? SuperuserStorageRemoteWords.Count( status.Pending, "change", "changes" ) : "";
		SuperuserStorageParts.Value( _waiting, waiting );
	}

	void Buttons( SuperuserStorageRemoteStatus status )
	{
		var state = status.State;
		var choosing = state == "choose" || state == "paused";
		var unanswered = SuperuserStorageRemoteWords.Unanswered( status );
		var differs = SuperuserStorageRemoteWords.Differs( status );
		_buttons.SetClass( "hidden", state == "off" );
		_choices.SetClass( "hidden", !choosing && !differs );
		_restore.SetClass( "hidden", !choosing );
		_retry.SetClass( "hidden", state != "failed" && !unanswered );
		_retry.Text = SuperuserLocale.Text( unanswered ? "Try now" : "Try again" );
		Enable();
	}

	// While a request of this card waits for the host, its buttons wait too
	void Enable()
	{
		var why = SuperuserLocale.Text( "Waiting for the server..." );
		_setup.Enable( !_busy, why );
		_restore.SetEnabled( !_busy, why );
		_replace.SetEnabled( !_busy, why );
		_retry.SetEnabled( !_busy, why );
		_disconnect.SetEnabled( !_busy, why );
		if ( _busy ) return;
		_restore.Tooltip = "/storage restore";
		_replace.Tooltip = "/storage upload";
		_retry.Tooltip = "/storage retry";
		_disconnect.Tooltip = "/storage disconnect";
	}

	/// <summary>Shows why something was refused ("" clears it).</summary>
	public void Say( string problem )
	{
		SuperuserStorageParts.State( _problem, problem ?? "", "error" );
	}

	/// <summary>Sends <paramref name="line"/> for <paramref name="action"/>; the card's buttons wait for the answer.</summary>
	public void Send( string action, string line )
	{
		if ( _busy ) return;
		Say( "" );
		_busy = true;
		Enable();
		_section.Ask( action, line );
	}

	/// <summary>The host answered this card's <paramref name="action"/> (connect, upload, restore, disconnect, retry).</summary>
	public void Answered( string action, bool ok, string text )
	{
		_busy = false;
		Enable();
		if ( !ok )
		{
			Say( text != "" ? text : SuperuserLocale.Text( "The server refused it." ) );
			return;
		}
		if ( action == "connect" )
		{
			_setup.Forget();
			return;
		}
		SuperuserToasts.Show( _card, text, "ok", "", null );
	}

	void Retry()
	{
		Send( "retry", "storage retry" );
	}

	void AskRestore()
	{
		var records = _status is null ? "records" : SuperuserStorageRemoteWords.Count( _status.RemoteRecords, "record", "records" );
		Confirm( "Restore onto this server?", "The remote " + records + " are fetched now and replace this server's records when it restarts.",
			"The current records are kept in a backup file.", "Restore", "restore" );
	}

	void AskReplace()
	{
		var records = _status is null ? "records" : SuperuserStorageRemoteWords.Count( _status.LocalRecords, "record", "records" );
		Confirm( "Replace the remote records?", "Everything in the remote database is deleted and this server's " + records + " are sent instead.",
			"Nothing changes on this server.", "Replace", "upload" );
	}

	void AskDisconnect()
	{
		var staged = _status is not null && _status.State == "restart" ? " The restore waiting for a restart is dropped." : "";
		Confirm( "Disconnect remote storage?", "This server forgets the address and key and stops sending changes.",
			"The remote database and this server's records are both kept." + staged, "Disconnect", "disconnect" );
	}

	void Confirm( string title, string first, string second, string confirm, string action )
	{
		if ( _busy || _dialog is not null ) return;
		var modal = SuperuserModal.Open( _card, "m", SuperuserLocale.Text( title ), "" );
		_dialog = modal;
		System.Action closed = Closed;
		modal.Layer.Closed = closed;
		modal.Body.AddChild( new Sandbox.UI.Label( first ) ).AddClass( "modal-text" );
		modal.Body.AddChild( new Sandbox.UI.Label( second ) ).AddClass( "modal-text" );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		System.Action yes = () =>
		{
			modal.Close();
			Send( action, "storage " + action );
		};
		modal.AddAction( SuperuserLocale.Text( confirm ), "destructive danger", yes ).Tooltip = "/storage " + action;
	}

	void Closed()
	{
		_dialog = null;
	}

	/// <summary>The page left the screen: an open confirmation goes with it.</summary>
	public void Close()
	{
		if ( _dialog is not null ) _dialog.Close();
	}
}
