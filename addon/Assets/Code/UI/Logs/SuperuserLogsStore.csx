/// <summary>Owner-only retention draft and independent server-side export. The server rechecks both commands.</summary>
public sealed class SuperuserLogsStore : Sandbox.UI.Panel
{
	public const string RetentionKey = "audit.retention_days";

	SuperuserModal _modal;
	SuperuserMenuData _data;
	SuperuserLogsRetention _retention;
	SuperuserSegmented _range;
	SuperuserButton _export;
	Sandbox.UI.Label _status;
	int _request;
	long _lastTicks;
	string _lastFolder;
	bool _busy;

	public static void Open( Sandbox.UI.Panel anyPanel )
	{
		var data = SuperuserMenuSections.Data( anyPanel );
		if ( !data.IsOwner() ) return;
		var modal = SuperuserModal.Open( anyPanel, "md", SuperuserLocale.Text( "Audit log" ), SuperuserLocale.Text( "Retention and export" ) );
		modal.AddClass( "audit-settings" );
		modal.StyleSheet.Load( "/Code/UI/Logs/SuperuserLogs.scss" );
		modal.Body.AddChild( new SuperuserLogsStore( modal, data ) );
	}

	SuperuserLogsStore( SuperuserModal modal, SuperuserMenuData data )
	{
		_modal = modal;
		_data = data;
		AddClass( "logs-store" );
		_retention = AddChild( new SuperuserLogsRetention( modal, data ) );
		var section = AddChild( new SuperuserPropertySection( "Export logs", SuperuserUiMemory.GetFlag( "open/Export", true ) ) );
		section.AddClass( "export-section" );
		var row = section.Add( new SuperuserPropertyRow( SuperuserLocale.Text( "Export range" ), "range" ) );
		row.SetTip( SuperuserLocale.Text( "Writes the entries as JSON to the server's data folder (superuser/exports)." ) );
		_range = new SuperuserSegmented();
		row.AddControl( _range );
		_range.Add( "24h", "24h", "", SuperuserLocale.Text( "Last 24 hours" ) );
		_range.Add( "7d", "7d", "", SuperuserLocale.Text( "Last 7 days" ) );
		_range.Add( "30d", "30d", "", SuperuserLocale.Text( "Last 30 days" ) );
		_range.Add( "all", SuperuserLocale.Text( "All" ), "", SuperuserLocale.Text( "Everything kept" ) );
		_range.Set( "7d", false );
		row.ResetWith = () => { _range.Set( "7d", true ); };
		row.ChangedWhen = () => _range.Value != "7d";

		var info = section.Content.AddChild<Sandbox.UI.Panel>( "export-info" );
		info.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Last export" ), "export-caption" ) );
		_status = SuperuserText.Clip( info.AddChild( new Sandbox.UI.Label( "" ) ) );
		_status.AddClass( "export-status" );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "ghost", cancel );
		System.Action export = Export;
		_export = modal.AddAction( SuperuserLocale.Text( "Export" ), "secondary", export );
		_retention.AddSave();
		RefreshExport();
	}

	void Export()
	{
		if ( !_data.IsOwner() || _modal.Layer.IsClosing || _request != 0 || _data.AuditStore().Exporting ) return;
		_request = SuperuserMenuSections.Change( this, "audit export " + _range.Value, "", "" );
		RefreshExport();
	}

	void RefreshExport()
	{
		var store = _data.AuditStore();
		var busy = _request != 0 || store.Exporting;
		if ( _lastFolder == store.LastExport && _lastTicks == store.LastExportTicks && busy == _busy ) return;
		_lastFolder = store.LastExport;
		_lastTicks = store.LastExportTicks;
		_busy = busy;
		_export.SetEnabled( !busy, "" );
		SuperuserLatticeLoader.SetBusy( _export, busy );
		if ( !busy ) _export.Tooltip = SuperuserLocale.Text( "Export the selected range to the server" );
		var status = _lastFolder == "" ? SuperuserLocale.Text( "No exports yet" ) : _lastFolder;
		if ( _lastTicks > 0 )
		{
			var files = store.LastExportFiles == 1 ? SuperuserLocale.Text( "1 file" ) : SuperuserLocale.Format( "{0} files", store.LastExportFiles.ToString(), null, null );
			status = SuperuserLogsTime.Exact( _lastTicks ) + "  /  " + files;
		}
		_status.Text = status;
		_status.Tooltip = _lastFolder;
	}

	public override void Tick()
	{
		base.Tick();
		if ( _modal.Layer.IsClosing ) return;
		if ( !_data.IsOwner() )
		{
			_retention.Dismiss();
			_modal.Close();
			return;
		}
		if ( _request != 0 )
		{
			var result = _data.Result( _request );
			if ( result is not null && result.State == "pending" ) return;
			_request = 0;
		}
		RefreshExport();
	}

	/// <summary>"30 days", "1 year", "10 years".</summary>
	public static string Days( int days ) => days == 1 ? "1 day" : days % 365 == 0 ? (days / 365) + (days == 365 ? " year" : " years") : days + " days";
}
