/// <summary>Live remote state and explicit transitions. The local preview can disconnect, never silently stop a mirror.</summary>
public sealed class SuperuserStorageRemote
{
	SuperuserStorageSection _section;
	SuperuserStorageSetup _setup;
	Sandbox.UI.Panel _card;
	Sandbox.UI.Label _summary;
	Sandbox.UI.Label _line;
	Sandbox.UI.Panel _progress;
	Sandbox.UI.Panel _fill;
	Sandbox.UI.Label _progressText;
	Sandbox.UI.Label _explain;
	Sandbox.UI.Panel _buttons;
	SuperuserButton _restore;
	SuperuserButton _replace;
	SuperuserButton _retry;
	SuperuserButton _disconnect;
	SuperuserStatusMark _result;
	int _percent = -1;

	public void Build( Sandbox.UI.Panel parent, SuperuserStorageSection section )
	{
		_section = section;
		_card = parent.AddChild<Sandbox.UI.Panel>( "storage-remote ui-card hidden" );
		_summary = SuperuserStorageParts.Text( _card, "", "storage-meta" );
		_line = SuperuserStorageParts.Text( _card, "", "storage-message" );
		_progress = _card.AddChild<Sandbox.UI.Panel>( "storage-progress" );
		_fill = _progress.AddChild<Sandbox.UI.Panel>( "storage-progress-bar" ).AddChild<Sandbox.UI.Panel>( "storage-progress-fill" );
		_progressText = SuperuserStorageParts.Text( _progress, "", "storage-meta" );
		_explain = SuperuserStorageParts.Text( _card, "", "storage-hint" );
		_buttons = _card.AddChild<Sandbox.UI.Panel>( "storage-actions ui-footer" );
		System.Action restore = AskRestore;
		_restore = SuperuserStorageParts.Button( _buttons, "Restore onto This Server", "secondary", restore );
		System.Action replace = AskReplace;
		_replace = SuperuserStorageParts.Button( _buttons, "Replace Remote Records", "secondary", replace );
		System.Action retry = Retry;
		_retry = SuperuserStorageParts.Button( _buttons, "Retry", "secondary", retry );
		System.Action disconnect = AskDisconnect;
		_disconnect = SuperuserStorageParts.Button( _buttons, "Disconnect", "destructive", disconnect );
		_setup = _card.AddChild( new SuperuserStorageSetup() );
		_setup.Build( section, this );
		_result = _card.AddChild( new SuperuserStatusMark( "" ) );
		_result.AddClass( "storage-message hidden" );
	}

	public void Show( bool selected, string mode, SuperuserStorageRemoteStatus status, bool busy )
	{
		var available = mode == "sharded" && status is not null && status.CanUse;
		var configured = available && SuperuserStorageRemoteWords.Connected( status );
		var show = selected || configured;
		_card.SetClass( "hidden", !show );
		_setup.SetClass( "hidden", !selected || !available );
		if ( !selected || !available ) _setup.Mask();
		if ( !show ) return;
		var details = selected && configured;
		_summary.SetClass( "hidden", !details );
		_explain.SetClass( "hidden", true );
		_progress.SetClass( "hidden", true );
		_buttons.SetClass( "hidden", !configured );
		if ( !available )
		{
			var why = status is not null && status.Why != "" ? status.Why : SuperuserLocale.Text( Unavailable( mode ) );
			SuperuserStorageParts.Message( _line, why, "" );
			return;
		}
		if ( selected ) _setup.Apply( status, busy );
		if ( !configured )
		{
			SuperuserStorageParts.Message( _line, "", "" );
			return;
		}
		if ( details )
		{
			Summary( status );
			SuperuserStorageParts.Message( _line, SuperuserLocale.Text( SuperuserStorageRemoteWords.Doing( status ) ), SuperuserStorageRemoteWords.Tone( status ) );
			Progress( status );
		}
		else
		{
			SuperuserStorageParts.Message( _line, SuperuserLocale.Text( "Preview only. Disconnect to remove the remote setup and keep saving locally." ), "" );
		}
		Buttons( status, selected, busy );
	}

	static string Unavailable( string mode )
	{
		if ( mode == "legacy" ) return "Convert the legacy files under Local data before connecting.";
		if ( mode == "converting" ) return "Wait for the local conversion to finish before connecting.";
		if ( mode == "session" || mode == "custom" ) return "Remote storage requires a local database on the original host.";
		return "Remote status unavailable. Refresh to check the host.";
	}

	void Summary( SuperuserStorageRemoteStatus status )
	{
		var summary = status.Service;
		if ( status.LastOk > 0 && status.State != "connecting" && status.State != "failed" )
		{
			if ( summary != "" ) summary += " · ";
			summary += SuperuserStorageRemoteWords.Volume( status.RemoteRecords, status.RemoteBytes );
			summary += " · " + SuperuserLocale.Text( "Last reply" ) + " " + SuperuserStorageRemoteWords.Ago( status.LastOk );
		}
		if ( status.LatencyMs >= 0f )
		{
			if ( summary != "" ) summary += " · ";
			summary += SuperuserLocale.Text( "Latency" ) + " " + status.LatencyMs.ToString( "N0" ) + " ms";
		}
		_summary.Text = summary;
		_summary.SetClass( "hidden", summary == "" );
	}

	void Progress( SuperuserStorageRemoteStatus status )
	{
		if ( status.State != "uploading" && status.State != "restoring" ) return;
		_progress.RemoveClass( "hidden" );
		_progressText.Text = status.Done.ToString( "N0" ) + " / " + SuperuserStorageRemoteWords.Count( status.Total, "record", "records" );
		var percent = status.Total > 0 ? (int)Math.Clamp( status.Done * 100L / status.Total, 0L, 100L ) : 0;
		if ( percent == _percent ) return;
		_percent = percent;
		_fill.Style.Width = Sandbox.UI.Length.Percent( percent );
	}

	void Buttons( SuperuserStorageRemoteStatus status, bool selected, bool busy )
	{
		var failed = status.State == "failed";
		var choosing = selected && status.HasKey && (status.State == "choose" || status.State == "paused" || SuperuserStorageRemoteWords.Differs( status ) || (failed && status.LastOk > 0 && status.RemoteRecords > 0));
		if ( choosing )
		{
			_explain.RemoveClass( "hidden" );
			_explain.Text = SuperuserLocale.Text( status.Complete ? "Restore replaces local records on restart. Replace sends this server's records instead." : "The remote copy is incomplete and cannot be restored. Replace it only from a server with the correct data." );
		}
		_restore.SetClass( "hidden", !choosing || !status.Complete );
		_restore.SetEnabled( !busy && choosing && status.Complete, "" );
		_replace.SetClass( "hidden", !choosing );
		_replace.SetEnabled( !busy && choosing, "" );
		var retry = selected && status.HasKey && (failed || status.State == "paused" || SuperuserStorageRemoteWords.Unanswered( status ));
		_retry.SetClass( "hidden", !retry );
		_retry.SetEnabled( !busy && retry, "" );
		_disconnect.Text = SuperuserLocale.Text( selected ? "Disconnect" : "Switch to Local Disk" );
		_disconnect.SetEnabled( !busy, "" );
	}

	public void Result( string message, string tone )
	{
		SuperuserStorageParts.Result( _result, message, tone );
	}

	void Retry()
	{
		_section.Send( "retry", "storage retry" );
	}

	void AskRestore()
	{
		if ( !_section.CanRemote() || !_section.Status.Complete ) return;
		System.Action restore = () => { _section.Send( "restore", "storage restore" ); };
		_section.Confirm( true, "Restore onto this server?", "This server takes over as writer. The remote copy replaces local mirrored records on restart, including changes made before the restart.",
			"The previous database is kept in superuser/store.db.before-restore.", "Restore", restore );
	}

	void AskReplace()
	{
		System.Action upload = () => { _section.Send( "upload", "storage upload" ); };
		_section.Confirm( true, "Replace the remote records?", "The remote records will be deleted and replaced with this server's eligible records. This server becomes the only writer.",
			"The local database stays intact. This cannot be undone remotely.", "Replace", upload );
	}

	void AskDisconnect()
	{
		if ( !_section.CanRemote() ) return;
		var staged = _section.Status.State == "restart" ? "The restore waiting for restart will be dropped. Local and remote records are kept." : "Local and remote records are kept. An interrupted upload may leave the remote copy incomplete.";
		System.Action disconnect = () => { _section.Send( "disconnect", "storage disconnect" ); };
		_section.Confirm( true, "Disconnect remote storage?", "This server forgets the address, access key and unsent change list. It stops sending updates.", staged, "Disconnect", disconnect );
	}

	public void Clear()
	{
		_setup.ClearDraft();
		Result( "", "" );
	}
}
