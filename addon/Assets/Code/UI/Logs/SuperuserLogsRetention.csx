/// <summary>Edits only the local draft until Save Changes. The host supplies the real result and any Undo.</summary>
public sealed class SuperuserLogsRetention : Sandbox.UI.Panel
{
	SuperuserModal _modal;
	SuperuserMenuData _data;
	SuperuserDropdown _days;
	SuperuserButton _save;
	Sandbox.UI.Label _help;
	string _applied;
	int _request;

	public SuperuserLogsRetention( SuperuserModal modal, SuperuserMenuData data )
	{
		_modal = modal;
		_data = data;
		AddClass( "retention-section" );
		var store = data.AuditStore();
		_applied = store.RetentionDays.ToString();
		var section = AddChild( new SuperuserPropertySection( "Server retention", SuperuserUiMemory.GetFlag( "open/Retention", true ) ) );
		var row = section.Add( new SuperuserPropertyRow( SuperuserLocale.Text( "Keep logs for" ), "days" ) );
		_days = row.AddDropdown();
		var choices = new List<int> { 7, 30, 90, 180, 365, 730, 3650 };
		if ( !choices.Contains( store.RetentionDays ) ) choices.Add( store.RetentionDays );
		choices.Sort();
		foreach ( var days in choices )
			if ( days >= store.MinimumDays && days <= store.MaximumDays ) _days.Add( days.ToString(), SuperuserLocale.Text( SuperuserLogsStore.Days( days ) ) );
		_days.Default = SuperuserAuditFormat.KeptDays.ToString();
		_days.Set( _applied, false );
		System.Action<string> pick = Pick;
		_days.Changed = pick;
		_help = section.Content.AddChild( new Sandbox.UI.Label( "", "retention-help" ) );
		section.Content.AddChild( new Sandbox.UI.Label( Facts( store ), "retention-facts" ) );
	}

	public void AddSave()
	{
		System.Action save = Save;
		_save = _modal.AddAction( SuperuserLocale.Text( "Save Changes" ), "primary", save );
		Pick( _applied );
	}

	void Pick( string value )
	{
		var shorter = int.Parse( value ) < _data.AuditStore().RetentionDays;
		_help.SetClass( "warning", shorter );
		_help.Text = SuperuserLocale.Text( shorter ? "The next cleanup permanently deletes older logs, including public chat." : "Older logs, including public chat, are removed automatically." );
		_save.SetEnabled( _request == 0 && value != _applied, SuperuserLocale.Text( "No change" ) );
	}

	void Save()
	{
		if ( !_data.IsOwner() || _modal.Layer.IsClosing || _request != 0 || _days.Value == _applied ) return;
		_request = SuperuserMenuSections.Change( this, "set " + SuperuserLogsStore.RetentionKey + " " + _days.Value, "", "" );
		if ( _request == 0 ) return;
		_days.AddClass( "disabled" );
		SetClass( "saving", true );
		SuperuserLatticeLoader.SetBusy( _save, true );
		_save.SetEnabled( false, "" );
	}

	public void Dismiss() => _days.Close();

	public override void Tick()
	{
		base.Tick();
		if ( _request == 0 || _modal.Layer.IsClosing ) return;
		var result = _data.Result( _request );
		if ( result is not null && result.State == "pending" ) return;
		_request = 0;
		if ( result is not null && result.State == "ok" )
		{
			_modal.Close();
			return;
		}
		_days.RemoveClass( "disabled" );
		RemoveClass( "saving" );
		_applied = _data.AuditStore().RetentionDays.ToString();
		_days.Set( _applied, false );
		SuperuserLatticeLoader.SetBusy( _save, false );
		Pick( _applied );
	}

	static string Facts( SuperuserMenuAuditStore store )
	{
		if ( store.OldestTicks <= 0 ) return SuperuserLocale.Text( "Nothing kept yet." );
		var date = SuperuserLogsTime.Exact( store.OldestTicks ).Substring( 0, 10 );
		return SuperuserLocale.Format( "Oldest entry: {0}   /   {1} kept", date, SuperuserLogsTime.Size( store.Bytes ), null );
	}
}
