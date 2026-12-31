/// <summary>Copy or import into a new profile. Loading a saved profile is an explicit host operation.</summary>
public sealed class SBStatProfiles : Sandbox.UI.Panel
{
	SBStatWorkspace _owner;
	SuperuserModal _modal;
	SuperuserDropdown _profiles;
	SuperuserButton _load;
	SuperuserButton _delete;
	SuperuserButton _create;
	SBWorkbenchTransfer _transfer;
	SuperuserTextField _name;
	SuperuserTextField _json;
	Sandbox.UI.Label _feedback;
	string _last;
	bool _pasted;
	bool _oversize;

	public SBStatProfiles( SBStatWorkspace owner, SuperuserModal modal )
	{
		_owner = owner;
		_modal = modal;
		modal.StyleSheet.Load( SBStatWorkspace.Sheet );
		AddClass( "stat-dialog" );
		var snapshot = owner.Snapshot;
		SuperuserSectionHeader.Add( this, SuperuserLocale.Text( "Saved profiles" ) );
		var row = AddChild<Sandbox.UI.Panel>( "ui-action-row" );
		_profiles = row.AddChild( new SuperuserDropdown() );
		foreach ( var name in snapshot.Profiles ) _profiles.Add( name, name );
		_profiles.Set( snapshot.Active, false );
		System.Action<string> select = SelectProfile;
		_profiles.Changed = select;
		System.Action load = () => owner.Submit( "switch", _profiles.Value, "" );
		_load = row.AddChild( new SuperuserButton( SuperuserLocale.Text( "Load" ), "secondary", load ) );
		System.Action delete = DeleteProfile;
		_delete = row.AddChild( new SuperuserButton( SuperuserLocale.Text( "Delete" ), "destructive", delete ) );
		SelectProfile( snapshot.Active );
		SuperuserSectionHeader.Add( this, SuperuserLocale.Text( "New profile" ) );
		_name = SuperuserSearchInput.Plain( this, SuperuserLocale.Text( "Profile name" ), "", 32 );
		_json = SuperuserSearchInput.Plain( this, SuperuserLocale.Text( "Paste exported JSON to import, or leave blank to copy the active profile." ), "", SBStatWire.MaxImport + 1 );
		_json.AddClass( "studio-multiline stat-json superuser-scroll" );
		_json.Multiline = true;
		_feedback = SBRegistryRow.Plain( this, "stat-feedback", "" );
		var foot = modal.Footer.AddChild( new SBWorkbenchFooter() );
		foot.Style.FlexGrow = 1;
		foot.ShowStatus( "Active", "ok", snapshot.Active );
		System.Action copy = () => SuperuserPlayerMenu.CopyBeside( _transfer.Export, snapshot.Active, SBStatWire.Export( snapshot.Overrides ) );
		System.Action import = () => SaveProfile( true );
		_transfer = new SBWorkbenchTransfer( foot, copy, import );
		System.Action create = () => SaveProfile( false );
		_create = foot.Button( "Save as", true, create );
		ValidateName();
	}

	void SelectProfile( string name )
	{
		var snapshot = _owner.Snapshot;
		_load.SetEnabled( name != snapshot.Active, "" );
		_delete.SetEnabled( name != snapshot.Active && name != snapshot.Profiles[0], "" );
	}

	void DeleteProfile()
	{
		var name = _profiles.Value;
		var owner = _owner;
		_modal.Close();
		System.Action delete = () => owner.Submit( "delete", name, "" );
		owner.Watch( SuperuserModal.Confirm( owner, SuperuserLocale.Text( "Delete profile?" ), name, SuperuserLocale.Text( "Delete" ), delete ) );
	}

	string Problem( string name )
	{
		var profiles = _owner.Snapshot.Profiles;
		if ( profiles.Count >= 16 ) return "Profile limit reached. Delete an inactive profile to continue.";
		if ( !SBStatConfig.Profile( name ) ) return "Use letters, numbers, spaces, - or _.";
		foreach ( var existing in profiles ) if ( existing.ToLowerInvariant() == name.ToLowerInvariant() ) return "Choose an unused profile name.";
		if ( _oversize ) return "This import is too large.";
		return "";
	}

	void ValidateName()
	{
		var name = (_name.Text ?? "").Trim();
		var json = _json.Text ?? "";
		var pasted = json.Length > 0;
		var oversize = json.Length > SBStatWire.MaxImport;
		if ( _last == name && pasted == _pasted && oversize == _oversize ) return;
		_last = name;
		_pasted = pasted;
		_oversize = oversize;
		var problem = Problem( name );
		_create.Style.Display = pasted ? DisplayMode.None : DisplayMode.Flex;
		_transfer.Import.Style.Display = pasted ? DisplayMode.Flex : DisplayMode.None;
		_create.SetEnabled( problem == "" && !pasted, "" );
		_transfer.Import.SetEnabled( problem == "" && pasted, "" );
		_feedback.Text = SuperuserLocale.Text( problem == "" ? "The new profile will become active." : problem );
		_feedback.SetClass( "error", problem != "" && name != "" );
	}

	void SaveProfile( bool useImport )
	{
		ValidateName();
		if ( Problem( _last ) != "" || useImport != _pasted ) return;
		_owner.Submit( useImport ? "import" : "create", _last, useImport ? _json.Text : "" );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _owner.Snapshot is not null ) ValidateName();
	}
}
