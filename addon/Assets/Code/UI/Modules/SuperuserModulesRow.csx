/// <summary>The settings and toggle controls handle their own clicks. Every other click inspects.</summary>
public sealed class SuperuserModulesRow : Sandbox.UI.Panel
{
	SuperuserModulesSection _section;
	Sandbox.UI.Label _name;
	Sandbox.UI.Label _version;
	SuperuserButton _source;
	Sandbox.UI.Label _external;
	Sandbox.UI.Label _author;
	Sandbox.UI.Label _added;
	SuperuserChip _status;
	SuperuserIconButton _settings;
	SuperuserToggle _toggle;
	SuperuserMenuModule _module;

	public SuperuserModulesRow( SuperuserModulesSection section, int index )
	{
		_section = section;
		AddClass( "table-row modules-row" );
		SetClass( "alt", index % 2 != 0 );
		var name = AddChild<Sandbox.UI.Panel>( "table-cell modules-named" );
		_name = SuperuserText.Clip( name.AddChild( new Sandbox.UI.Label( "", "modules-name no-clip-tip" ) ) );
		_external = SuperuserAddonMark.Icon( name, "" );
		_version = SuperuserText.Clip( name.AddChild( new Sandbox.UI.Label( "", "modules-version no-clip-tip" ) ) );
		var origin = AddChild<Sandbox.UI.Panel>( "table-cell modules-origin" );
		_source = SuperuserTagPill.Add( origin, "", "", null );
		_source.AcceptsFocus = false;
		_author = SuperuserText.Clip( origin.AddChild( new Sandbox.UI.Label( "", "modules-author no-clip-tip" ) ) );
		var footprint = AddChild<Sandbox.UI.Panel>( "table-cell modules-added" );
		_added = SuperuserText.Clip( footprint.AddChild( new Sandbox.UI.Label( "", "modules-footprint no-clip-tip" ) ) );
		_status = SuperuserStatusBadge.Add( footprint, "", "" );
		var actions = AddChild<Sandbox.UI.Panel>( "table-cell modules-settings" );
		System.Action configure = () => _section.Configure( _module.Id );
		_settings = actions.AddChild( new SuperuserIconButton( "settings", SuperuserLocale.Text( "Settings" ), "", configure ) );
		var control = AddChild<Sandbox.UI.Panel>( "table-cell modules-switch" );
		_toggle = control.AddChild( new SuperuserToggle() );
		System.Action<bool> flip = on =>
		{
			_toggle.Set( _module.Enabled, false );
			_section.Switched( _module.Id, on );
		};
		_toggle.Changed = flip;
		SUNetGate.Over( control, SuperuserMenuSections.Data( section.Body ), "module" );
	}

	public void Show( SuperuserMenuModule module )
	{
		_module = module;
		RemoveClass( "hidden" );
		var failed = SuperuserModulesRules.State( module ) == "failed";
		SetClass( "running", module.Running );
		SetClass( "failed", failed );
		_name.Text = _section.DisplayTitle( module.Id );
		_version.Text = SuperuserModulesRules.VersionWords( module );
		_version.SetClass( "hidden", _version.Text == "" );
		// An external addon's own ID is its claim: the Workshop ID stands in the source column instead
		SuperuserAddonMark.Show( _external, module );
		_version.SetClass( "hidden", _version.Text == "" || module.External );
		SuperuserTagPill.Set( _source, module.External ? SuperuserAddonMark.Package( module.Workshop ) : SuperuserModulesRules.SourceWords( module ),
			module.External ? "" : module.Source == "registry" ? "moderation" : "config" );
		_author.Text = module.Author == "" ? SuperuserLocale.Text( "Unknown" ) : module.Author;
		_added.Text = module.Added;
		_added.SetClass( "hidden", !module.Running );
		_status.SetClass( "hidden", module.Running );
		if ( !module.Running ) _status.Set( SuperuserLocale.Text( failed ? "Errored" : "Disabled" ), failed ? "error" : "muted" );
		var settings = _section.CanConfigure( module.Id );
		_settings.AcceptsFocus = settings;
		_settings.SetClass( "hidden", !settings );
		var manage = _section.CanSwitch( module.Id );
		_toggle.Set( module.Enabled, false );
		_toggle.AcceptsFocus = manage;
		_toggle.SetClass( "hidden", !manage );
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		if ( e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		_section.Open( _module.Id );
	}
}
