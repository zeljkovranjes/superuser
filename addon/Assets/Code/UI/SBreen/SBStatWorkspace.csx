/// <summary>Edits a local draft. Only the owning view can submit it; a host snapshot, never a click, commits it.</summary>
public sealed class SBStatWorkspace : Sandbox.UI.Panel
{
	public const string Sheet = "/Code/UI/SBreen/SBStatWorkspace.scss";
	public SBStatConfig Config { get; private set; }
	public SBStatSnapshot Snapshot { get; private set; }
	public SBStatItem Selected { get; private set; }
	public System.Func<string, Texture> Thumbnail { get; set; }
	System.Action<string, string, string> _submit;
	Sandbox.UI.Panel _columns;
	Sandbox.UI.Panel _message;
	SuperuserStatusMark _status;
	SuperuserButton _reload;
	SuperuserButton _profiles;
	SuperuserButton _bulk;
	SuperuserButton _give;
	SuperuserButton _reset;
	SBWorkbenchFooter _foot;
	SuperuserButton _save;
	SuperuserButton _discard;
	SuperuserModal _dialog;
	SBStatIdentity _identity;
	SBStatBrowser _browser;
	SBStatEditor _editor;
	bool _busy;
	bool _narrow;

	public void Bind( SBStatConfig config, System.Action<string, string, string> submit )
	{
		Config = config;
		_submit = submit;
		StyleSheet.Load( Sheet );
		AddClass( "sb-stat-workspace stat-busy" );
		_message = AddChild<Sandbox.UI.Panel>( "ui-action-row stat-message" );
		_status = SuperuserStatusMark.Waiting( _message, "stat-status" );
		SBRegistryRow.SetPlain( _status.GetChild( 0, false ) as Sandbox.UI.Label, "" );
		System.Action request = () => Submit( "list", "", "" );
		System.Action reload = () => AfterDiscard( request );
		_reload = _message.AddChild( new SuperuserButton( SuperuserLocale.Text( "Refresh" ), "secondary hidden", reload ) );
		_columns = AddChild<Sandbox.UI.Panel>( "stat-columns hidden" );
		_browser = _columns.AddChild( new SBStatBrowser( this ) );
		var work = _columns.AddChild<Sandbox.UI.Panel>( "ui-card studio-panel stat-work" );
		var header = work.AddChild<Sandbox.UI.Panel>( "ui-action-row stat-header" );
		System.Action browse = () => AddClass( "browsing" );
		header.AddChild( new SuperuserIconButton( "arrow-left", SuperuserLocale.Text( "Browse" ), "", browse ) ).AddClass( "stat-back" );
		_identity = header.AddChild( new SBStatIdentity() );
		System.Action give = () => Submit( "give", Selected.Id, "" );
		_give = header.AddChild( new SuperuserButton( config.Give, "secondary", give ) );
		SBRegistryRow.SetPlain( _give.Caption, config.Give );
		var metrics = work.AddChild( new SuperuserMetricStrip() );
		metrics.SetClass( "hidden", config.Metrics.Count == 0 );
		var tools = work.AddChild<Sandbox.UI.Panel>( "ui-action-row stat-tools" );
		var filter = SuperuserSearchInput.Plain( tools, SuperuserLocale.Text( "Filter stats..." ), "", 128 );
		filter.AddClass( "ui-page-search" );
		System.Action profiles = Profiles;
		_profiles = tools.AddChild( new SuperuserButton( "", "secondary stat-profiles", profiles ) );
		SuperuserText.Clip( _profiles.GetChild( 0, false ) as Sandbox.UI.Label );
		System.Action bulk = Bulk;
		_bulk = tools.AddChild( new SuperuserButton( SuperuserLocale.Text( "Bulk edit" ), "secondary", bulk ) );
		tools.AddChild( new SuperuserIconButton( "reset", SuperuserLocale.Text( "Refresh" ), "", reload ) );
		_editor = work.AddChild( new SBStatEditor( this, metrics, filter ) );
		_foot = AddChild( new SBWorkbenchFooter() );
		_foot.AddClass( "hidden" );
		System.Action discard = () => _editor.Open( Selected );
		_discard = _foot.Button( "Discard edits", false, discard );
		System.Action reset = ResetItem;
		_reset = _foot.Button( SuperuserLocale.Text( "Reset" ) + " " + config.Noun, false, reset );
		SBRegistryRow.SetPlain( _reset.Caption, _reset.Text );
		System.Action save = Save;
		_save = _foot.Button( "Save", true, save );
		if ( submit is null )
		{
			AddClass( "sb-passive" );
			foreach ( var child in Descendants ) if ( child.AcceptsFocus ) child.AcceptsFocus = false;
		}
	}

	public bool Modified( SBStatItem item ) => Snapshot.Overrides.ContainsKey( item.Id ) && Snapshot.Overrides[item.Id].Count > 0;

	public string Saved( SBStatItem item, SBStatField field )
	{
		if ( !Snapshot.Overrides.ContainsKey( item.Id ) ) return field.Default;
		var values = Snapshot.Overrides[item.Id];
		return values.ContainsKey( field.Id ) ? values[field.Id] : field.Default;
	}

	public void Refresh( SBStatSnapshot snapshot )
	{
		if ( _dialog is not null )
		{
			// Remove export and dropdown anchors before a revoked modal's exit animation can run.
			if ( snapshot is null ) _dialog.DeleteChildren( true );
			_dialog.Close();
		}
		_busy = false;
		RemoveClass( "stat-busy" );
		_status.Loading( false );
		_message.AddClass( "hidden" );
		_columns.SetClass( "hidden", snapshot is null );
		Snapshot = snapshot;
		if ( snapshot is null )
		{
			// The view can outlive the permission that opened it. Also release hidden, recycled rows.
			SuperuserMenuSections.ReleaseKeys( this );
			_browser.ClearItems();
			_profiles.Text = "";
			Open( null );
			_status.Text = SuperuserLocale.Text( "Nothing available" );
			_message.RemoveClass( "hidden" );
			_reload.AddClass( "hidden" );
			return;
		}
		var restoring = Selected is null && _submit is not null;
		var wanted = restoring ? SuperuserUiMemory.Get( "stats/" + Config.Catalog, "" ) : Selected?.Id;
		SBStatItem current = null;
		foreach ( var item in snapshot.Items )
		{
			if ( item.Id == wanted ) { current = item; break; }
			if ( current is null || current.Fields.Count == 0 && item.Fields.Count > 0 ) current = item;
		}
		_profiles.Text = SuperuserLocale.Text( "Profiles" ) + " · " + snapshot.Active;
		_browser.Populate();
		Open( current );
		if ( restoring && current is not null && current.Id == wanted ) _browser.RevealSelection();
	}

	public void Error( string text )
	{
		_busy = false;
		RemoveClass( "stat-busy" );
		_status.Loading( false );
		_status.Text = text;
		_message.RemoveClass( "hidden" );
		_reload.RemoveClass( "hidden" );
	}

	void Open( SBStatItem item )
	{
		Selected = item;
		RemoveClass( "browsing" );
		_browser.Highlight();
		_identity.SetClass( "hidden", item is null );
		_identity.Show( this, item );
		_columns.SetClass( "stat-empty", item is null );
		_foot.SetClass( "hidden", item is null );
		_editor.Open( item );
	}

	public void SelectItem( SBStatItem item )
	{
		if ( item == Selected ) { RemoveClass( "browsing" ); return; }
		System.Action open = () =>
		{
			if ( _submit is not null ) SuperuserUiMemory.Set( "stats/" + Config.Catalog, item.Id );
			Open( item );
		};
		AfterDiscard( open );
	}

	void AfterDiscard( System.Action action )
	{
		if ( _busy ) return;
		if ( !_editor.Dirty ) { action(); return; }
		Watch( SuperuserModal.Confirm( this, SuperuserLocale.Text( "Discard edits?" ), Selected.Name, SuperuserLocale.Text( "Discard" ), action ) );
	}

	public void DraftChanged( bool dirty, bool valid )
	{
		_foot.ShowStatus( !valid ? "Check draft" : dirty ? "Unsaved" : "Saved",
			!valid ? "error" : dirty ? "warn" : "ok", Selected?.Name ?? "" );
		_save.SetEnabled( dirty && valid, "" );
		_discard.SetClass( "hidden", !dirty );
		_give.SetEnabled( Selected is not null && !dirty, "" );
		_give.SetClass( "hidden", Config.Give == "" );
		_reset.SetEnabled( Selected is not null && Modified( Selected ), "" );
		_profiles.SetEnabled( _submit is not null && Snapshot is not null && !dirty, "" );
		_bulk.SetEnabled( Selected is not null && !dirty, "" );
		_bulk.SetClass( "hidden", Config.Bulk.Count == 0 );
	}

	void Save()
	{
		_editor.Flush();
		if ( _editor.Dirty && _editor.Valid ) Submit( "save", Selected.Id, SBStatWire.Patch( _editor.Patch ) );
	}

	void ResetItem()
	{
		var item = Selected;
		System.Action reset = () => Submit( "reset", item.Id, "" );
		Watch( SuperuserModal.Confirm( this, _reset.Text + "?", item.Name + "\n" + SuperuserLocale.Text( "Restore all original values in this profile and discard unsaved edits." ), SuperuserLocale.Text( "Reset" ), reset ) );
	}

	void Profiles()
	{
		var modal = SuperuserModal.Open( this, "md", SuperuserLocale.Text( "Profiles" ), "" );
		Watch( modal );
		modal.Body.AddChild( new SBStatProfiles( this, modal ) );
	}

	void Bulk()
	{
		var modal = SuperuserModal.Open( this, "lg", SuperuserLocale.Text( "Bulk edit" ), SuperuserLocale.Text( "Active" ) + ": " + Snapshot.Active );
		Watch( modal );
		modal.Body.AddChild( new SBStatBulk( this, modal ) );
	}

	public void Watch( SuperuserModal modal )
	{
		_dialog = modal;
		System.Action closed = () => { if ( _dialog == modal ) _dialog = null; };
		modal.Layer.Closed = closed;
	}

	public void Submit( string action, string id, string value )
	{
		if ( _busy || _submit is null || IsDeleting || !IsValid ) return;
		if ( _dialog is not null ) _dialog.Close();
		_busy = true;
		SuperuserMenuSections.ReleaseKeys( this );
		AddClass( "stat-busy" );
		_message.RemoveClass( "hidden" );
		_reload.AddClass( "hidden" );
		_status.Text = "";
		_status.Loading( true );
		_submit( action, id, value );
	}

	public override void Tick()
	{
		base.Tick();
		var width = Box.Rect.Width * ScaleFromScreen;
		if ( width <= 0f ) return;
		var narrow = width < 650f;
		if ( _narrow == narrow ) return;
		_narrow = narrow;
		SetClass( "stat-narrow", narrow );
		if ( !narrow ) RemoveClass( "browsing" );
	}

	public override void OnDeleted()
	{
		if ( _dialog is not null ) _dialog.Close();
		base.OnDeleted();
	}
}
