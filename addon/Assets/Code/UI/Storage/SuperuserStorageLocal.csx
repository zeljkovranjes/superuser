/// <summary>The mirror covers eligible records as one store. The host doesn't report per-domain timestamps.</summary>
public sealed class SuperuserStorageLocal
{
	SuperuserStorageSection _section;
	List<Sandbox.UI.Label> _domains = new List<Sandbox.UI.Label>();
	Sandbox.UI.Label _scope;
	Sandbox.UI.Label _skipped;
	Sandbox.UI.Label _path;
	Sandbox.UI.Label _volume;
	Sandbox.UI.Label _foot;
	SuperuserStatusMark _message;
	SuperuserButton _convert;
	SuperuserButton _flush;
	SuperuserButton _backup;
	long _flushed;

	public void Build( Sandbox.UI.Panel parent, SuperuserStorageSection section )
	{
		_section = section;
		var scope = parent.AddChild<Sandbox.UI.Panel>( "storage-group ui-row-group" );
		var header = SuperuserSectionHeader.Add( scope, SuperuserLocale.Text( "What syncs" ) );
		_scope = SuperuserStorageParts.Text( header, "", "storage-meta" );
		Domain( scope, "Ranks & Permissions", "Rank definitions, assignments and grants" );
		Domain( scope, "Bans & Evasion", "Moderation records and evasion identities" );
		Domain( scope, "Player Records", "Player profiles, playtime and last visits" );
		Domain( scope, "Settings & Config", "Module settings, presets and rank overrides" );
		SuperuserStorageParts.Text( scope, "Eligible records sync together. Logs, screenshots, backups and private files stay on the server.", "storage-hint storage-note" );
		_skipped = SuperuserStorageParts.Text( scope, "", "storage-message storage-note hidden" );

		var local = parent.AddChild<Sandbox.UI.Panel>( "storage-group ui-row-group" );
		SuperuserSectionHeader.Add( local, SuperuserLocale.Text( "Local data" ) );
		var row = local.AddChild<Sandbox.UI.Panel>( "superuser-row storage-maintenance" );
		var words = row.AddChild<Sandbox.UI.Panel>( "row-label" );
		_path = SuperuserStorageParts.Text( words, "", "storage-path" );
		_volume = SuperuserStorageParts.Text( words, "", "storage-meta" );
		System.Action convert = Convert;
		_convert = SuperuserStorageParts.Button( row, "Convert to Database", "secondary", convert );
		System.Action flush = () => { _section.LocalAction( "flush" ); };
		_flush = SuperuserStorageParts.Button( row, "Flush to Disk", "secondary", flush );
		System.Action backup = () => { _section.LocalAction( "backup" ); };
		_backup = SuperuserStorageParts.Button( row, "Export Backup", "secondary", backup );
		_foot = SuperuserStorageParts.Text( local, "", "storage-hint storage-note" );
		_message = local.AddChild( new SuperuserStatusMark( "" ) );
		_message.AddClass( "storage-message storage-note storage-result hidden" );
	}

	void Domain( Sandbox.UI.Panel parent, string title, string about )
	{
		var row = SuperuserStorageParts.Row( parent, title, about );
		_domains.Add( SuperuserStorageParts.Text( row, "", "storage-domain" ) );
	}

	void Convert()
	{
		System.Action yes = () => { _section.LocalAction( "convert" ); };
		_section.Confirm( false, "Convert legacy files?", "Back up the entire superuser folder first. Converted JSON files may be removed. There is no automatic rollback.",
			"The server switches to store.db without restarting. A crash can lose up to 45 seconds of buffered changes.", "Convert", yes );
	}

	public void Result( string message, string tone )
	{
		SuperuserStorageParts.Result( _message, message, tone );
	}

	public void Flushed()
	{
		_flushed = DateTime.UtcNow.Ticks;
	}

	public string Detail( string mode, SuperuserStorageRemoteStatus status )
	{
		if ( mode == "legacy" ) return SuperuserLocale.Text( "Writes on each change" );
		if ( mode == "converting" ) return SuperuserLocale.Text( "Copying records into store.db…" );
		if ( mode == "session" ) return SuperuserLocale.Text( "No disk writes on this host" );
		if ( mode == "custom" ) return SuperuserLocale.Text( "Storage managed by a provider" );
		if ( mode != "sharded" ) return "";
		var saves = _flushed == 0 ? SuperuserLocale.Text( "Auto-flush every 45s" ) : SuperuserLocale.Text( "Manual flush" ) + " " + SuperuserMenuTime.Ago( _flushed );
		if ( status is null ) return saves;
		if ( status.State == "uploading" || status.State == "restoring" ) return status.Done.ToString( "N0" ) + " / " + status.Total.ToString( "N0" ) + " " + SuperuserLocale.Text( "records" );
		if ( status.Mode != "remote" ) return saves + " · " + SuperuserStorageRemoteWords.Volume( status.LocalRecords, status.LocalBytes );
		if ( status.LastOk <= 0 ) return saves + " · " + SuperuserLocale.Text( "No remote reply yet" );
		var answer = SuperuserLocale.Text( "Last reply" ) + " " + SuperuserStorageRemoteWords.Ago( status.LastOk );
		var queue = status.Pending > 0 ? SuperuserStorageRemoteWords.Count( status.Pending, "change", "changes" ) + " " + SuperuserLocale.Text( "queued" ) : SuperuserStorageRemoteWords.Volume( status.RemoteRecords, status.RemoteBytes );
		return answer + " · " + queue;
	}

	public void Show( string mode, SuperuserStorageRemoteStatus status, string state, bool busy )
	{
		var sharded = mode == "sharded";
		var legacy = mode == "legacy";
		var remote = status is not null && status.Mode == "remote";
		var route = legacy || (sharded && status is not null && !remote) ? "Local only" : state;
		var label = SuperuserLocale.Text( route );
		for ( int i = 0; i < _domains.Count; i++ ) _domains[i].Text = label;
		_scope.Text = remote && status.LastOk > 0 ? SuperuserLocale.Text( "Store reply" ) + " · " + SuperuserStorageRemoteWords.Ago( status.LastOk ) : SuperuserLocale.Text( "Whole store" );
		var skipped = status is not null && status.Skipped > 0 ? SuperuserStorageRemoteWords.Count( status.Skipped, "record", "records" ) + " · " + SuperuserLocale.Text( "Local only: too large or unsupported." ) : "";
		SuperuserStorageParts.Message( _skipped, skipped, "pending" );
		_path.Text = sharded ? SuperuserRecordFile.Path : legacy ? "superuser/" : SuperuserLocale.Text( SuperuserStorageRemoteWords.Where( mode, null ) );
		_volume.SetClass( "hidden", !sharded || status is null );
		if ( sharded && status is not null ) _volume.Text = SuperuserStorageRemoteWords.Volume( status.LocalRecords, status.LocalBytes ) + " " + SuperuserLocale.Text( "eligible" );
		_foot.Text = SuperuserLocale.Text( Foot( mode ) );
		_convert.SetClass( "hidden", !legacy );
		_convert.SetEnabled( !busy && legacy, "" );
		_flush.SetEnabled( !busy && sharded, "" );
		_backup.SetEnabled( !busy && sharded, "" );
		_flush.SetClass( "hidden", legacy );
		_backup.SetClass( "hidden", legacy );
	}

	static string Foot( string mode )
	{
		switch ( mode )
		{
			case "sharded": return "Auto-flush every 45 seconds. A crash can lose that interval. Backups are saved on the host.";
			case "legacy": return "Legacy files save immediately. Back up the folder before converting to enable remote storage and database backups.";
			case "session": return "This host took over a session. There is no local database to flush or export.";
			case "custom": return "Use the provider's own save and backup tools.";
			case "converting": return "Copying legacy files. Large histories may take some time.";
		}
		return "Local database status unavailable.";
	}
}
