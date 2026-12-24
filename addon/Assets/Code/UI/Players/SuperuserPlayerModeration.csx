/// <summary>
/// A profile's Moderation tab content: active bans and gags (each with time left and Lift when permitted), active
/// warning points, paginated moderation history table (20 a page), and paginated staff notes with one-click delete
/// (<c>/unnote</c>) and an inline field to add a note. Also exposes the loaded history items for the Overview graphs.
/// </summary>
public sealed class SuperuserPlayerModeration : Sandbox.UI.Panel
{
	const int MostRestrictions = 4;
	const int HistoryColumns = 6;

	Sandbox.UI.Panel _restrictions;
	Sandbox.UI.Label _points;
	Sandbox.UI.Panel _historyBlock;
	SuperuserPlayerList _history;
	SUNetHistory _network;
	SuperuserTable _table;
	List<SuperuserTableRow> _rows = new List<SuperuserTableRow>();
	List<SuperuserMenuRecord> _recentHistory = new List<SuperuserMenuRecord>();
	Sandbox.UI.Panel _notesBlock;
	SuperuserPlayerList _notes;
	Sandbox.UI.Panel _noteRow;
	SuperuserTextField _note;
	Sandbox.UI.Panel _preview;
	SuperuserButton _previewOpen;
	Sandbox.UI.Panel _previewRows;
	SuperuserStatusMark _previewEmpty;
	SuperuserMenuQuery _previewQuery = new SuperuserMenuQuery();
	int _previewStamp = -1;
	string _steamId = "";
	string _name = "";
	bool _canReadHistory;
	bool _canReadNotes;
	bool _canNote;

	/// <summary>The records from the most recently loaded history page (used by the Overview timeline graph).</summary>
	public List<SuperuserMenuRecord> RecentHistory => _recentHistory;

	/// <summary>Called when history finishes loading so the Overview graph can redraw.</summary>
	public System.Action HistoryLoaded { get; set; }

	public SuperuserPlayerModeration()
	{
		AddClass( "player-moderation" );
		var active = AddChild<Sandbox.UI.Panel>( "player-mod-block" );
		var heading = SuperuserSectionHeader.Add( active, SuperuserLocale.Text( "In force" ) );
		_points = heading.AddChild( new Sandbox.UI.Label( "" ) );
		_points.AddClass( "player-points warn hidden" );
		_restrictions = active.AddChild<Sandbox.UI.Panel>( "player-restrictions" );

		_historyBlock = AddChild<Sandbox.UI.Panel>( "player-mod-block hidden" );
		SuperuserSectionHeader.Add( _historyBlock, SuperuserLocale.Text( "History" ) );
		_history = _historyBlock.AddChild( new SuperuserPlayerList( "history", SuperuserLocale.Text( "Nothing on record." ) ) );
		_history.KeepsRows = true;
		_table = _history.Rows.AddChild( new SuperuserTable() );
		_table.AddClass( "player-history dense" );
		_table.AddColumn( SuperuserLocale.Text( "ID" ), 82f, false, false );
		var kind = _table.AddColumn( SuperuserLocale.Text( "Kind" ), 92f, false, false );
		_table.HeaderCell( kind ).AddClass( "outcome" );
		_table.AddColumn( SuperuserLocale.Text( "When" ), 104f, false, true );
		_table.AddColumn( SuperuserLocale.Text( "Length" ), 112f, false, false );
		_table.AddColumn( SuperuserLocale.Text( "Reason" ), 0f, false, false );
		_table.AddPlayerColumn( SuperuserLocale.Text( "By" ), 120f, false );
		System.Action<SuperuserMenuPage> history = History;
		_history.Filled = history;

		_network = AddChild( new SUNetHistory() );

		_notesBlock = AddChild<Sandbox.UI.Panel>( "player-mod-block hidden" );
		SuperuserSectionHeader.Add( _notesBlock, SuperuserLocale.Text( "Staff notes" ) );
		_notes = _notesBlock.AddChild( new SuperuserPlayerList( "notes", SuperuserLocale.Text( "No notes." ) ) );
		System.Action<SuperuserMenuPage> notes = Notes;
		_notes.Filled = notes;
		BuildNote( _notesBlock );
	}

	/// <summary>Attach the read-only, first-page preview to Overview. The modal handles editing.</summary>
	public void BuildPreview( Sandbox.UI.Panel into )
	{
		_previewQuery.List = "notes";
		_preview = into.AddChild<Sandbox.UI.Panel>( "player-notes-preview hidden" );
		var heading = SuperuserSectionHeader.Add( _preview, SuperuserLocale.Text( "Staff notes" ) );
		System.Action open = () =>
		{
			if ( _canReadNotes ) SuperuserPlayerNotesModal.Open( _preview, _steamId, _name, _canNote );
		};
		_previewOpen = heading.AddChild( new SuperuserButton( "", "ghost", open ) );
		SuperuserIcons.Add( _previewOpen, "chevron-right" );
		_previewRows = _preview.AddChild<Sandbox.UI.Panel>( "player-list-rows" );
		_previewEmpty = SuperuserEmptyState.Add( _preview, "" );
	}

	void BuildNote( Sandbox.UI.Panel into )
	{
		_noteRow = into.AddChild<Sandbox.UI.Panel>( "player-note-row" );
		_note = _noteRow.AddChild( new SuperuserTextField() );
		_note.AddClass( "superuser-field" );
		_note.AddClass( "player-note" );
		_note.Placeholder = SuperuserLocale.Text( "A note for staff: the player isn't told" );
		_note.MaxLength = 256;
		System.Func<string, bool> keys = NoteKey;
		_note.Keys = keys;
		System.Action add = AddNote;
		var button = _noteRow.AddChild( new SuperuserButton( SuperuserLocale.Text( "Add note" ), "secondary", add ) );
		button.Tooltip = SuperuserPlayersText.ActionHint( "note" ) + "\n/note <steamid> <text>";
	}

	/// <summary>Empties it for another player (the note typed goes).</summary>
	public void Show( string steamId )
	{
		_steamId = steamId ?? "";
		_name = "";
		_canReadHistory = false;
		_canReadNotes = false;
		_canNote = false;
		_note.Text = "";
		_restrictions.DeleteChildren( true );
		_points.AddClass( "hidden" );
		_historyBlock.AddClass( "hidden" );
		_notesBlock.AddClass( "hidden" );
		ClearHistory();
		_network.Show( _steamId );
		_notes.Show( _steamId );
		ClearPreview();
	}

	void ClearPreview()
	{
		if ( _preview is null ) return;
		_previewStamp = -1;
		_previewQuery.Key = _steamId;
		_preview.AddClass( "hidden" );
		_previewRows.DeleteChildren( true );
		_previewEmpty.Loading( false );
		_previewEmpty.Text = "";
	}

	void ClearHistory()
	{
		_history.Show( _steamId );
		_recentHistory.Clear();
		_rows.Clear();
		_table.SetRows( _rows );
		_table.SetClass( "hidden", true );
	}

	/// <summary>Shows the head's part: the restrictions in force, the warning points, and whether notes may be edited.</summary>
	public void Fill( SuperuserMenuProfile head )
	{
		_name = head.Name != "" ? head.Name : head.SteamId;
		var history = head.HistoryCount >= 0;
		var notes = history && head.NotesCount >= 0;
		var edit = head.Actions.Contains( "note" ) && SuperuserMenuSections.WhyNot( this, "note" ) == "";
		if ( _canReadHistory && !history ) ClearHistory();
		if ( _canReadNotes && !notes ) ClearPreview();
		// Rebind existing delete controls even if the cached page stamp didn't change.
		if ( _canReadNotes && (!notes || edit != _canNote) ) _notes.Show( _steamId );
		if ( !edit ) _note.Text = "";
		_canReadHistory = history;
		_canReadNotes = notes;
		_canNote = edit;
		_historyBlock.SetClass( "hidden", !history );
		_notesBlock.SetClass( "hidden", !notes && !edit );
		_notes.SetClass( "hidden", !notes );
		_noteRow.SetClass( "hidden", !edit );
		if ( _preview is not null )
		{
			if ( head.NotesCount == 0 ) ClearPreview();
			_preview.SetClass( "hidden", !notes || (head.NotesCount == 0 && !edit) );
			_previewEmpty.SetClass( "hidden", head.NotesCount == 0 );
			_previewOpen.Text = SuperuserLocale.Text( !edit ? "Open" : head.NotesCount == 0 ? "Add note" : "Edit" );
		}
		FillRestrictions( _restrictions, head, _steamId, _name );
		_points.Text = history && head.WarningPoints > 0
			? SuperuserLocale.Format( "Warning points counting now: {0}", head.WarningPoints.ToString(), null, null ) : "";
		_points.SetClass( "hidden", _points.Text == "" );
	}

	/// <summary>Asks the host for history and/or notes when requested.</summary>
	public void Refresh( SuperuserMenuData data, bool fetchHistory, bool fetchNotes )
	{
		_history.Refresh( data, fetchHistory && _canReadHistory );
		if ( !fetchNotes || !_canReadNotes ) return;
		// Only one notes query per refresh. Overview shares page zero with the list without turning its pager.
		if ( _preview is not null && HasClass( "hidden" ) ) RefreshPreview( data );
		else _notes.Refresh( data, true );
	}

	void RefreshPreview( SuperuserMenuData data )
	{
		var page = data.Page( _previewQuery );
		if ( page is null || page.Stamp == _previewStamp ) return;
		_previewStamp = page.Stamp;
		_previewRows.DeleteChildren( true );
		if ( page.State == "ok" )
		{
			for ( int i = 0; i < page.Items.Count && i < 2; i++ )
			{
				var note = page.Items[i] as SuperuserMenuRecord;
				if ( note is null ) continue;
				var row = _previewRows.AddChild<Sandbox.UI.Panel>( "player-note-preview" );
				SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( note.Reason ) ) ).AddClass( "player-note-brief" );
				ActorTag( row, note.ActorSteamId, note.ActorName );
				var age = row.AddChild( new Sandbox.UI.Label( SuperuserMenuTime.Ago( note.CreatedTicks ) ) );
				age.AddClass( "player-note-age" );
				age.Tooltip = SuperuserPlayersText.Utc( note.CreatedTicks );
			}
		}
		_previewEmpty.SetClass( "hidden", _previewRows.ChildrenCount > 0 );
		_previewEmpty.Loading( page.State == "pending" );
		if ( page.State == "failed" ) _previewEmpty.Text = page.Problem != "" ? page.Problem : SuperuserLocale.Text( "No answer from the server yet." );
		else _previewEmpty.Text = SuperuserLocale.Text( page.State == "pending" ? "Loading…" : "No notes." );
	}

	/// <summary>Builds active restriction rows (used on both Overview and Moderation tabs).</summary>
	public static void FillRestrictions( Sandbox.UI.Panel into, SuperuserMenuProfile head, string steamId, string name )
	{
		into.DeleteChildren( true );
		if ( head.Restrictions.Count == 0 )
		{
			SuperuserEmptyState.Add( into, SuperuserLocale.Text( "No ban or gag in force." ) );
			return;
		}
		var now = System.DateTime.UtcNow.Ticks;
		for ( int i = 0; i < head.Restrictions.Count && i < MostRestrictions; i++ )
			RestrictionRow( into, head, head.Restrictions[i], steamId, name, now );
	}

	static void RestrictionRow( Sandbox.UI.Panel into, SuperuserMenuProfile head, SuperuserMenuRecord record, string steamId, string name, long now )
	{
		var ban = record.Kind == "ban";
		var row = into.AddChild<Sandbox.UI.Panel>( "player-restriction" );
		var kind = SuperuserStatusBadge.Add( row, KindName( record ), KindTone( record ) );
		kind.Tooltip = KindTip( record );
		if ( record.ShortId != "" )
		{
			var id = row.AddChild( new Sandbox.UI.Label( "#" + record.ShortId ) );
			id.AddClass( "player-restriction-id" );
			id.Tooltip = "Punishment ID: " + record.Id;
		}
		var left = row.AddChild( new Sandbox.UI.Label( SuperuserPlayersText.Left( record.ExpiresTicks, now ) ) );
		left.AddClass( "player-left" );
		left.Tooltip = record.ExpiresTicks > 0 ? "Ends " + SuperuserPlayersText.Utc( record.ExpiresTicks ) : "Permanent";
		var reason = SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( record.Reason ) ) );
		reason.AddClass( "player-restriction-reason" );
		reason.Tooltip = ReasonTip( record );
		var by = ActorTag( row, record.ActorSteamId, record.ActorName );
		by.Tooltip = SuperuserPlayersText.Utc( record.CreatedTicks );
		var lift = ban ? "unban" : "ungag";
		if ( !head.Actions.Contains( lift ) ) return;
		var targetId = steamId;
		var targetName = name;
		System.Action run = () =>
		{
			var done = (ban ? "Unbanned " : "Ungagged ") + targetName;
			SuperuserMenuSections.Change( row, lift + " " + targetId, done, "" );
		};
		var button = row.AddChild( new SuperuserButton( SuperuserLocale.Text( "Lift" ), "ghost", run ) );
		SUNetGate.Over( button, SuperuserMenuSections.Data( row ), lift );
		button.Tooltip = SuperuserPlayersText.ActionHint( lift ) + "\n/" + lift + " " + targetId;
	}

	void History( SuperuserMenuPage page )
	{
		var now = System.DateTime.UtcNow.Ticks;
		var count = 0;
		if ( page.Query.Page == 0 ) _recentHistory.Clear();
		for ( int i = 0; i < page.Items.Count && i < SuperuserMenuPage.PageSize; i++ )
		{
			var record = page.Items[i] as SuperuserMenuRecord;
			if ( record is null ) continue;
			if ( page.Query.Page == 0 ) _recentHistory.Add( record );
			if ( count >= _rows.Count ) _rows.Add( NewRow() );
			Row( _rows[count], record, now );
			count++;
		}
		while ( _rows.Count > count ) _rows.RemoveAt( _rows.Count - 1 );
		_table.SetRows( _rows );
		_table.SetClass( "hidden", count == 0 );
		var loaded = HistoryLoaded;
		if ( loaded is not null ) loaded.Invoke();
	}

	static SuperuserTableRow NewRow()
	{
		var row = new SuperuserTableRow();
		for ( int c = 0; c < HistoryColumns; c++ )
		{
			row.Cells.Add( "" );
			row.SortKeys.Add( null );
			row.SteamIds.Add( "" );
			row.Tones.Add( "" );
			row.Tips.Add( "" );
		}
		return row;
	}

	static void Row( SuperuserTableRow row, SuperuserMenuRecord record, long now )
	{
		row.Key = record.Id;
		row.Cells[0] = record.ShortId != "" ? "#" + record.ShortId : "";
		row.Tips[0] = record.Id != "" ? "Punishment ID: " + record.Id : "";
		row.Cells[1] = KindName( record );
		row.Tones[1] = KindTone( record );
		row.Tips[1] = KindTip( record );
		row.Cells[2] = SuperuserMenuTime.Ago( record.CreatedTicks );
		row.Tips[2] = SuperuserPlayersText.Utc( record.CreatedTicks );
		row.Cells[3] = Length( record, now );
		row.Tones[3] = record.State == "active" || record.Kind == "kick" ? "warn" : "muted";
		row.Tips[3] = LengthTip( record );
		var edited = record.Edits is not null && record.Edits.Count > 0;
		row.Cells[4] = edited ? record.Reason + " (edited)" : record.Reason;
		row.Tips[4] = ReasonTip( record );
		row.Cells[5] = record.ActorName;
		row.SteamIds[5] = record.ActorSteamId;
	}

	static string KindName( SuperuserMenuRecord record )
		=> record.Ip ? SuperuserLocale.Text( "IP ban" ) : SuperuserPlayersText.KindName( record.Kind );

	static string KindTone( SuperuserMenuRecord record )
	{
		var tone = SuperuserPlayersText.KindTone( record.Kind );
		return tone == "red" ? "error" : tone == "amber" ? "warn" : "muted";
	}

	static string Length( SuperuserMenuRecord record, long now )
	{
		if ( record.Kind == "kick" ) return SuperuserLocale.Text( "Intent only" );
		var revoked = record.State == "revoked" || record.State == "lifted";
		if ( record.Kind == "warn" ) return revoked ? SuperuserLocale.Text( "Revoked" ) : record.Points > 1 ? record.Points + " points" : "";
		if ( record.Kind != "ban" && record.Kind != "gag" ) return "";
		if ( revoked ) return SuperuserLocale.Text( "Revoked" );
		if ( record.State == "expired" ) return SuperuserLocale.Text( "Expired" );
		return SuperuserPlayersText.Left( record.ExpiresTicks, now );
	}

	static string KindTip( SuperuserMenuRecord record )
	{
		if ( record.Ip && record.Policy ) return "IP ban made by the warning policy.";
		if ( record.Ip ) return "IP ban: also keeps out players joining from their network address.";
		if ( record.Policy ) return "Made by the warning policy.";
		return "";
	}

	static string LengthTip( SuperuserMenuRecord record )
	{
		if ( record.Kind == "kick" ) return "Kick intent; its outcome is in the logs.";
		if ( record.ExpiresTicks <= 0 ) return "";
		return (record.State == "expired" ? "Ended " : "Ends ") + SuperuserPlayersText.Utc( record.ExpiresTicks );
	}

	static string ReasonTip( SuperuserMenuRecord record )
	{
		var edits = record.Edits;
		if ( edits is null || edits.Count == 0 ) return record.Reason;
		var lines = new List<string> { record.Reason };
		for ( int i = 0; i < edits.Count && i < SuperuserModerationRecord.MaximumEdits; i++ )
			lines.Add( SuperuserModerationMenu.FormatEdit( edits[i].Field, edits[i].From, edits[i].To, edits[i].ActorName ) );
		return string.Join( "\n", lines );
	}

	void Notes( SuperuserMenuPage page )
	{
		var into = _notes.Rows;
		into.DeleteChildren( true );
		for ( int i = 0; i < page.Items.Count && i < SuperuserMenuPage.PageSize; i++ )
		{
			var note = page.Items[i] as SuperuserMenuRecord;
			if ( note is not null ) NoteRow( into, note );
		}
	}

	void NoteRow( Sandbox.UI.Panel into, SuperuserMenuRecord note )
	{
		var row = into.AddChild<Sandbox.UI.Panel>( "player-note-card" );
		var main = row.AddChild<Sandbox.UI.Panel>( "player-note-main" );
		main.AddChild( new Sandbox.UI.Label( note.Reason ) ).AddClass( "player-note-text" );
		var by = ActorTag( main, note.ActorSteamId, note.ActorName + ", " + SuperuserMenuTime.Ago( note.CreatedTicks ) );
		by.Tooltip = SuperuserPlayersText.Utc( note.CreatedTicks );
		if ( !_canNote || string.IsNullOrEmpty( note.Id ) ) return;
		var noteId = note.Id;
		System.Action remove = () => { DeleteNote( noteId ); };
		var del = row.AddChild( new SuperuserIconButton( "delete", SuperuserLocale.Text( "Delete note" ) + "\n/unnote <steamid> <id>", "", remove ) );
		del.AddClass( "player-note-delete" );
	}

	static Sandbox.UI.Panel ActorTag( Sandbox.UI.Panel row, string steamId, string words )
	{
		var by = row.AddChild<Sandbox.UI.Panel>( "player-by" );
		by.AddChild( new SuperuserAvatar() ).Show( steamId );
		SuperuserText.Clip( by.AddChild( new Sandbox.UI.Label( words ) ) ).AddClass( "player-by-words" );
		return by;
	}

	bool NoteKey( string button )
	{
		if ( button != "enter" && button != "pad_enter" ) return false;
		AddNote();
		return true;
	}

	void AddNote()
	{
		var text = (_note.Text ?? "").Trim();
		if ( !_canNote || text == "" || _steamId == "" ) return;
		var request = SuperuserMenuSections.Change( this, "note " + _steamId + " " + SuperuserMenuLines.Clean( text ), "", "" );
		if ( request != 0 ) _note.Text = "";
	}

	void DeleteNote( string noteId )
	{
		if ( !_canNote || !_canReadNotes || string.IsNullOrEmpty( noteId ) || _steamId == "" ) return;
		SuperuserMenuSections.Change( this, "unnote " + _steamId + " " + SuperuserMenuLines.Clean( noteId ), "", "" );
	}
}
