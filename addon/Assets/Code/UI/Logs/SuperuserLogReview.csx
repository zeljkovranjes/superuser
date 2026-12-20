/// <summary>Never mark a paused log as reviewed before the host has accepted the change.</summary>
public sealed class SuperuserLogReview : Sandbox.UI.Panel
{
	SuperuserModal _modal;
	SuperuserMenuData _data;
	SuperuserMenuLogEntry _entry;
	SuperuserSegmented _status;
	SuperuserTextField _note;
	SuperuserButton _save;
	SuperuserButton _cancel;
	Sandbox.UI.Label _error;
	int _request;
	string _submittedStatus;
	string _submittedNote;

	public static void Open( Sandbox.UI.Panel origin, SuperuserMenuLogEntry entry )
	{
		var title = SuperuserLocale.Text( "Review flag" );
		if ( entry.GroupCount > 1 ) title += "  " + (entry.GroupIndex + 1) + " / " + entry.GroupCount;
		var modal = SuperuserModal.Open( origin, "m", title, "" );
		modal.Layer.ScrimCloses = false;
		modal.AddClass( "review-flag" );
		modal.StyleSheet.Load( "Code/UI/Logs/SuperuserLogEvidence.scss" );
		modal.Tools.AddChild( new Sandbox.UI.Label( SuperuserCommandLine.Title( entry.Command ) ) ).AddClass( "review-check" );
		modal.Body.AddChild( new SuperuserLogReview( modal, SuperuserMenuSections.Data( origin ), entry ) );
	}

	SuperuserLogReview( SuperuserModal modal, SuperuserMenuData data, SuperuserMenuLogEntry entry )
	{
		_modal = modal;
		_data = data;
		_entry = entry;
		AddClass( "log-review" );
		var person = AddChild<Sandbox.UI.Panel>( "review-person" );
		person.AddChild( new SuperuserAvatar() ).Show( entry.TargetSteamId );
		var identity = person.AddChild<Sandbox.UI.Panel>( "review-identity" );
		var name = entry.TargetName != "" ? entry.TargetName : SuperuserLocale.Text( "Unknown player" );
		SuperuserText.Clip( identity.AddChild( new Sandbox.UI.Label( name ) ) ).AddClass( "review-name" );
		SuperuserText.Clip( identity.AddChild( new Sandbox.UI.Label( entry.TargetSteamId ) ) ).AddClass( "review-id" );
		SuperuserText.Clip( person.AddChild( new Sandbox.UI.Label( SuperuserLogsTime.Exact( entry.AtTicks ) ) ) ).AddClass( "review-time" );
		AddChild( new Sandbox.UI.Label( entry.Text ) ).AddClass( "log-review-reason" );
		if ( entry.Reviewer != "" ) SuperuserText.Clip( AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Last reviewed by" ) + " " + entry.Reviewer ) ) ).AddClass( "log-review-by" );
		_status = AddChild( new SuperuserSegmented() );
		_status.Add( "unreviewed", SuperuserLocale.Text( "Unreviewed" ), "", "" );
		_status.Add( "reviewed", SuperuserLocale.Text( "Reviewed" ), "", "" );
		_status.Add( "falsepositive", SuperuserLocale.Text( "False positive" ), "", "" );
		_status.Set( entry.Review == "" ? "unreviewed" : entry.Review, false );
		_note = AddChild( new SuperuserTextField() );
		_note.AddClass( "superuser-field" );
		_note.MaxLength = 160;
		_note.Placeholder = SuperuserLocale.Text( "Staff note (optional, up to 160 characters)" );
		_note.Text = entry.Note;
		_error = AddChild( new Sandbox.UI.Label( "" ) );
		_error.AddClass( "log-review-error hidden" );
		System.Action cancel = modal.Close;
		_cancel = modal.AddAction( SuperuserLocale.Text( "Cancel" ), "ghost", cancel );
		System.Func<bool> busy = () => _request != 0;
		modal.Layer.KeepOpenOnEscape = busy;
		System.Action save = Save;
		_save = modal.AddAction( SuperuserLocale.Text( "Save review" ), "primary", save );
	}

	void Save()
	{
		if ( _request != 0 || !SuperuserLogActions.CanManage( this ) ) return;
		_submittedStatus = _status.Value;
		_submittedNote = SuperuserMenuLines.Clean( _note.Text ).Trim();
		var line = "acreview " + SuperuserMenuLines.Quote( _entry.Id ) + " " + _submittedStatus;
		if ( _submittedNote != _entry.Note ) line += " " + SuperuserMenuLines.Quote( _submittedNote );
		_request = SuperuserMenuSections.Run( this, line );
		if ( _request == 0 )
		{
			Problem( SuperuserLocale.Text( "Could not send the review." ) );
			return;
		}
		_error.AddClass( "hidden" );
		_status.AddClass( "locked" );
		_note.Disabled = true;
		_save.SetEnabled( false, "" );
		_cancel.SetEnabled( false, "" );
		_modal.CloseButton.SetEnabled( false, "" );
		SuperuserLatticeLoader.SetBusy( _save, true );
	}

	void Problem( string text )
	{
		_request = 0;
		_error.Text = text;
		_error.RemoveClass( "hidden" );
		_status.RemoveClass( "locked" );
		_note.Disabled = false;
		_save.SetEnabled( true, "" );
		_cancel.SetEnabled( true, "" );
		_modal.CloseButton.SetEnabled( true, "" );
		SuperuserLatticeLoader.SetBusy( _save, false );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _modal.Layer.IsClosing ) return;
		if ( !_data.Has( SuperuserPermissions.AuditRead ) || !_data.Has( "canticheat.view" ) || !_data.Has( "canticheat.manage" ) )
		{
			_modal.Close();
			return;
		}
		if ( _request == 0 ) return;
		var result = _data.Result( _request );
		if ( result is not null && result.State == "pending" ) return;
		if ( result is null || result.State != "ok" )
		{
			Problem( result is null ? SuperuserLocale.Text( "The review timed out. Refresh Logs before retrying." ) : result.Text );
			return;
		}
		_entry.Review = _submittedStatus;
		_entry.Note = _submittedNote;
		_entry.Reviewer = Connection.Local.DisplayName + " (" + _data.SteamId() + ")";
		_data.Changed();
		_modal.Close();
	}
}
