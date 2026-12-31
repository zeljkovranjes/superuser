/// <summary>The header and lift action stay fixed. Only the facts and edit history scroll.</summary>
public sealed class SuperuserBansDetail : Sandbox.UI.Panel
{
	SuperuserBansSection _section;
	SuperuserMenuData _data;
	SuperuserMenuQuery _query;
	System.Action _close;
	Sandbox.UI.Label _status;
	Sandbox.UI.Label _name;
	Sandbox.UI.Label _issuer;
	Sandbox.UI.Label _source;
	Sandbox.UI.Label _end;
	Sandbox.UI.Label _reason;
	Sandbox.UI.Panel _evidence;
	Sandbox.UI.Panel _history;
	Sandbox.UI.Panel _editor;
	SuperuserSegmented _field;
	SuperuserTextField _value;
	SuperuserButton _save;
	Sandbox.UI.Label _error;
	SuperuserButton _lift;
	Sandbox.UI.Panel _footer;
	Sandbox.UI.Panel _revoked;
	Sandbox.UI.Label _by;
	Sandbox.UI.Label _why;
	int _stamp = -1;
	int _version = -1;
	int _request;
	bool _focusEdit;
	long _minute = -1;

	public SuperuserMenuRestriction Record { get; private set; }

	public void Build( SuperuserBansSection section, SuperuserMenuRestriction record, System.Action close, bool edit )
	{
		_section = section;
		_data = SuperuserMenuSections.Data( this );
		_query = SuperuserRanksRules.Query( "restrictions", "detail", record.Id, 0 );
		Record = record;
		_close = close;
		_focusEdit = edit;
		AddClass( "player-profile bans-detail" );
		var header = AddChild<Sandbox.UI.Panel>( "player-header" );
		header.AddChild( new SuperuserAvatar() ).Show( record.SteamId );
		var identity = header.AddChild<Sandbox.UI.Panel>( "player-words" );
		_name = SuperuserText.Clip( identity.AddChild( new Sandbox.UI.Label( record.Player, "profile-name" ) ) );
		var id = identity.AddChild( SuperuserPlayerTools.SteamButton() );
		id.Text = record.SteamId;
		_status = header.AddChild( new Sandbox.UI.Label( "", "ban-remaining" ) );
		ShowStatus( section.Now() );
		if ( section.Profiles() )
		{
			System.Action open = () => { section.Profile( record.SteamId ); };
			header.AddChild( new SuperuserButton( SuperuserLocale.Text( "Open profile" ), "ghost profile-link", open ) );
		}
		SuperuserIconButton.Close( header, close );

		var body = AddChild<Sandbox.UI.Panel>( "ban-scroll superuser-scroll" );
		var details = body.AddChild<Sandbox.UI.Panel>( "ban-card ui-card" );
		var head = SuperuserSectionHeader.Add( details, SuperuserLocale.Text( record.Kind == "ban" ? "Ban details" : "Gag details" ) );
		head.AddChild( new Sandbox.UI.Label( "ID " + record.ShortId, "ban-mono" ) );
		_issuer = Fact( details, "Issued by", record.Issuer );
		_source = Fact( details, "Source", record.Source );
		Fact( details, "Started", SuperuserLogsTime.Exact( record.CreatedTicks ) );
		_end = Fact( details, "Expires", "" );
		_reason = details.AddChild( new Sandbox.UI.Label( "", "ban-text" ) );
		_revoked = body.AddChild<Sandbox.UI.Panel>( "ban-card ui-card hidden" );
		SuperuserSectionHeader.Add( _revoked, SuperuserLocale.Text( record.Kind == "ban" ? "Unbanned" : "Ungagged" ) );
		_by = _revoked.AddChild( new Sandbox.UI.Label( "", "ban-mono" ) );
		_why = _revoked.AddChild( new Sandbox.UI.Label( "", "ban-text" ) );
		_evidence = body.AddChild<Sandbox.UI.Panel>( "ban-card ui-card hidden" );
		_editor = body.AddChild<Sandbox.UI.Panel>( "ban-edit hidden" );
		SuperuserSectionHeader.Add( _editor, SuperuserLocale.Text( "Quick edit" ) );
		var bar = _editor.AddChild<Sandbox.UI.Panel>( "ban-edit-row" );
		_field = bar.AddChild( new SuperuserSegmented() );
		_field.Add( "reason", SuperuserLocale.Text( "Reason" ), "", "" );
		_field.Add( "length", SuperuserLocale.Text( "Duration" ), "", "" );
		_field.Set( "reason", false );
		_value = SuperuserSearchInput.Plain( bar, SuperuserLocale.Text( "New reason" ), "", SuperuserModerationRecord.MaximumReasonLength );
		System.Action<string> choose = value =>
		{
			_value.Text = "";
			_value.Placeholder = SuperuserLocale.Text( value == "length" ? "Total from start: 2h, 7d, perm" : "New reason" );
			_error.AddClass( "hidden" );
			_value.Focus();
		};
		_field.Changed = choose;
		System.Action submit = Save;
		_save = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Save" ), "primary", submit ) );
		System.Func<string, bool> keys = key => { if ( key != "enter" ) return false; Save(); return true; };
		_value.Keys = keys;
		_error = _editor.AddChild( new Sandbox.UI.Label( "", "ban-error hidden" ) );
		_history = body.AddChild<Sandbox.UI.Panel>( "ban-history hidden" );
		_footer = AddChild<Sandbox.UI.Panel>( "ban-footer ui-footer hidden" );
		System.Action lift = () => { _section.Confirm( Record ); };
		_lift = _footer.AddChild( new SuperuserButton( SuperuserLocale.Text( record.Kind == "ban" ? "Unban Player" : "Ungag Player" ), "secondary", lift ) );
		SUNetGate.Over( _lift, _data, "unban" );
		Facts();
		Refresh();
	}

	static Sandbox.UI.Label Fact( Sandbox.UI.Panel parent, string title, string value )
	{
		var row = parent.AddChild<Sandbox.UI.Panel>( "ban-fact" );
		row.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( title ), "ban-key" ) );
		return row.AddChild( new Sandbox.UI.Label( value, "ban-mono" ) );
	}

	void Facts()
	{
		_name.Text = Record.Player;
		_issuer.Text = Record.Issuer;
		_source.Text = Record.Ip ? Record.Source + " / " + Record.TypeName : Record.Source;
		_end.Text = Record.ExpiresTicks == 0 ? SuperuserLocale.Text( "Permanent" ) : SuperuserLogsTime.Exact( Record.ExpiresTicks );
		_reason.Text = Record.Reason;
		_revoked.SetClass( "hidden", Record.RevokedTicks == 0 );
		if ( Record.RevokedTicks > 0 )
		{
			_by.Text = Record.RevokedBy + "  /  " + SuperuserLogsTime.Exact( Record.RevokedTicks );
			_why.Text = Record.RevokeReason;
		}
	}

	void Evidence()
	{
		_evidence.DeleteChildren( true );
		var audit = _data.Has( SuperuserPermissions.AuditRead );
		var block = audit && Record.BlockedId != "" && _data.Has( SuperuserPermissions.EvasionReview );
		var clip = audit && Record.ClipId != "" && _data.Has( "canticheat.view" );
		_evidence.SetClass( "hidden", !block && !clip );
		if ( !block && !clip ) return;
		var head = SuperuserSectionHeader.Add( _evidence, SuperuserLocale.Text( "Evidence" ) );
		if ( clip )
		{
			System.Action watch = () => { SuperuserLogReplay.Watch( this, Record.ClipId ); };
			head.AddChild( new SuperuserButton( SuperuserLocale.Text( "Watch Clip" ), "secondary", watch ) );
		}
		if ( block )
		{
			Fact( _evidence, "Blocked account", Record.BlockedId );
			Fact( _evidence, "Last attempt", SuperuserLogsTime.Exact( Record.BlockedTicks ) );
		}
	}

	void Edits()
	{
		_history.DeleteChildren( true );
		_history.SetClass( "hidden", Record.Edits.Count == 0 );
		if ( Record.Edits.Count == 0 ) return;
		SuperuserSectionHeader.Add( _history, SuperuserLocale.Text( "Edit history" ) );
		for ( int i = Record.Edits.Count - 1; i >= 0; i-- )
		{
			var edit = Record.Edits[i];
			var item = _history.AddChild<Sandbox.UI.Panel>( "ban-history-row" );
			item.AddChild( new Sandbox.UI.Label( SuperuserLogsTime.Exact( edit.AtTicks ), "ban-mono" ) );
			item.AddChild( new Sandbox.UI.Label( SuperuserModerationMenu.FormatEdit( edit.Field, edit.From, edit.To, edit.ActorName ), "ban-text" ) );
		}
	}

	public void Refresh()
	{
		var now = _section.Now();
		var changed = _version != _data.Version();
		if ( changed )
		{
			_version = _data.Version();
			var page = _data.Page( _query );
			if ( page.State == "failed" || (page.State == "ok" && page.Items.Count == 0) ) { _close(); return; }
			if ( page.State == "ok" && _stamp != page.Stamp )
			{
				if ( page.Items[0] is not SuperuserMenuRestriction live || live.Id != Record.Id ) { _close(); return; }
				var editsChanged = _stamp < 0 || Record.Edits.Count != live.Edits.Count;
				var evidenceChanged = _stamp < 0 || Record.ClipId != live.ClipId || Record.BlockedTicks != live.BlockedTicks || Record.BlockedId != live.BlockedId;
				Record = live;
				_stamp = page.Stamp;
				Facts();
				if ( editsChanged ) Edits();
				if ( evidenceChanged ) Evidence();
			}
		}
		var minute = Math.Max( 0L, (Record.ExpiresTicks - now + 599999999L) / 600000000L );
		if ( changed || minute != _minute )
		{
			_minute = minute;
			ShowStatus( now );
			_editor.SetClass( "hidden", !_section.CanChange( Record, true ) );
			_footer.SetClass( "hidden", !_section.CanChange( Record, false ) );
			if ( _focusEdit && !_editor.HasClass( "hidden" ) ) _value.Focus();
			_focusEdit = false;
		}
		if ( _request == 0 ) return;
		var result = _data.Result( _request );
		if ( result is not null && result.State == "pending" ) return;
		_request = 0;
		_save.SetEnabled( true, "" );
		_lift.SetEnabled( true, "" );
		if ( result is not null && result.State == "ok" ) _value.Text = "";
		else Error( result is null ? SuperuserLocale.Text( "Check the current record before retrying." ) : result.Text );
	}

	void ShowStatus( long now )
	{
		var text = Record.Status( now );
		_status.Text = Record.State == "active" && Record.ExpiresTicks > now ? SuperuserLocale.Format( "{0} left", text, null, null ) : text;
	}

	void Error( string message )
	{
		_error.Text = message;
		_error.RemoveClass( "hidden" );
	}

	void Save()
	{
		if ( _request != 0 || !_section.CanChange( Record, true ) ) return;
		var value = (_value.Text ?? "").Trim();
		if ( _field.Value == "length" )
		{
			var duration = SuperuserDuration.Parse( value );
			if ( duration is null ) { Error( SuperuserLocale.Text( "Use a duration such as 30m, 2h, 7d or perm." ) ); return; }
			if ( !duration.IsPermanent && duration.Seconds <= (_section.Now() - Record.CreatedTicks) / 10000000L )
			{
				Error( SuperuserLocale.Text( "Choose a duration that ends after now, measured from the original start." ) );
				return;
			}
		}
		else if ( !SuperuserModerationRecord.IsReason( value ) ) { Error( SuperuserLocale.Text( "Enter a new reason." ) ); return; }
		var line = SuperuserBansLines.Amend( Record, _field.Value, value );
		_request = SuperuserMenuSections.Change( this, line, "", "" );
		if ( _request == 0 ) return;
		_error.AddClass( "hidden" );
		_save.SetEnabled( false, "" );
		_lift.SetEnabled( false, "" );
	}
}
