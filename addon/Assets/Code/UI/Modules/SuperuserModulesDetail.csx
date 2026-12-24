/// <summary>The live inspector never constructs module-provided panels. Source is loaded only on request.</summary>
public sealed class SuperuserModulesDetail : Sandbox.UI.Panel
{
	SuperuserIconButton _inspect;
	SuperuserIconButton _edit;
	Sandbox.UI.Panel _reader;
	int _request;

	SuperuserModulesSection _section;
	SuperuserMenuQuery _query = new SuperuserMenuQuery();
	Sandbox.UI.Label _title;
	Sandbox.UI.Label _version;
	SuperuserButton _source;
	Sandbox.UI.Label _external;
	SuperuserIconButton _configure;
	SuperuserToggle _toggle;
	Sandbox.UI.Panel _overview;
	Sandbox.UI.Panel _info;
	Dictionary<string, SuperuserCommandDescriptor> _commands = new Dictionary<string, SuperuserCommandDescriptor>();
	SuperuserMenuModule _summary;
	int _stamp = -1;
	int _access = -1;
	bool _enabled;
	bool _running;
	bool _ready;

	public SuperuserModulesDetail( SuperuserModulesSection section, SuperuserMenuModule module )
	{
		_section = section;
		_query.List = "module";
		_query.Key = module.Id;
		AddClass( "player-profile modules-detail" );
		var head = AddChild<Sandbox.UI.Panel>( "player-header module-header" );
		var identity = head.AddChild<Sandbox.UI.Panel>( "module-identity" );
		var name = identity.AddChild<Sandbox.UI.Panel>( "player-line module-name" );
		_title = SuperuserText.Clip( name.AddChild( new Sandbox.UI.Label( "", "profile-name no-clip-tip" ) ) );
		_external = SuperuserAddonMark.Icon( name, "" );
		_version = SuperuserText.Clip( name.AddChild( new Sandbox.UI.Label( "", "module-version no-clip-tip" ) ) );
		_source = SuperuserTagPill.Add( identity, "", "", null );
		_source.AcceptsFocus = false;
		_source.AddClass( "module-origin" );
		System.Action configure = () => { if ( _section.CanConfigure( _query.Key ) ) _section.Configure( _query.Key ); };
		_configure = head.AddChild( new SuperuserIconButton( "settings", SuperuserLocale.Text( "Configure Settings" ), "", configure ) );
		_configure.AddClass( "hidden" );
		System.Action inspect = Inspect;
		_inspect = head.AddChild( new SuperuserIconButton( "code", "", "", inspect ) );
		System.Action edit = () => _section.Mode( "studio", _query.Key );
		_edit = head.AddChild( new SuperuserIconButton( "edit", "", "", edit ) );
		_edit.AddClass( "hidden" );
		_inspect.AddClass( "hidden" );
		_toggle = head.AddChild( new SuperuserToggle() );
		_toggle.AddClass( "hidden" );
		System.Action<bool> flipped = on =>
		{
			// A dependency confirmation, cancellation or refusal must never leave an optimistic switch behind.
			_toggle.Set( _enabled, false );
			if ( _section.CanSwitch( _query.Key ) ) _section.Switched( _query.Key, on );
		};
		_toggle.Changed = flipped;
		SUNetGate.Over( _toggle, SuperuserMenuSections.Data( section.Body ), "module" );
		System.Action close = () => { _section.Open( "" ); };
		head.AddChild( new SuperuserIconButton( "close", "", "", close ) ).AddClass( "inline-remove" );
		Header( module );

		var scroll = AddChild<Sandbox.UI.Panel>( "superuser-scroll module-scroll" );
		scroll.CanDragScroll = false;
		_overview = scroll.AddChild<Sandbox.UI.Panel>( "module-overview" );
		_reader = scroll.AddChild<Sandbox.UI.Panel>( "module-files hidden" );
		_info = scroll.AddChild<Sandbox.UI.Panel>( "modules-reference hidden" );
	}

	void Header( SuperuserMenuModule module )
	{
		_title.Text = _section.DisplayTitle( module.Id );
		_version.Text = SuperuserModulesRules.VersionWords( module );
		_version.SetClass( "hidden", _version.Text == "" );
		SuperuserAddonMark.Show( _external, module );
		SuperuserTagPill.Set( _source, module.External ? SuperuserAddonMark.Package( module.Workshop ) : SuperuserModulesRules.SourceWords( module ),
			module.External ? "" : module.Source == "registry" ? "moderation" : "config" );
		_enabled = module.Enabled;
		_toggle.Set( _enabled, false );
	}

	/// <summary>Called on data changes, not on frames. The live summary wins over a stale detail page.</summary>
	public void Pulse( SuperuserMenuData data )
	{
		var summary = SuperuserModulesRules.Find( data, _query.Key );
		if ( summary is null || !data.Has( SuperuserPermissions.ModulesManage ) && !data.Has( SuperuserPermissions.ModulesView ) )
		{
			Suspend();
			_section.Open( "" );
			return;
		}
		var page = data.Page( _query );
		var full = page.State == "ok" && page.Items.Count > 0 ? page.Items[0] as SuperuserMenuModule : null;
		if ( full is not null && (full.Running != summary.Running || full.Enabled != summary.Enabled || full.Problem != summary.Problem) ) full = null;
		var accessChanged = _access != data.LogAccessVersion;
		if ( accessChanged || _summary is not null && (_summary.Source != summary.Source || _summary.Version != summary.Version) ) Suspend();
		_edit.SetClass( "hidden", !data.IsOwner() || data.Remote is not null || summary.Source != "local" );
		_inspect.SetClass( "hidden", summary.External || data.Remote is not null || !data.IsOwner() && summary.Source != "registry" );
		var canSwitch = _section.CanSwitch( _query.Key );
		_toggle.AcceptsFocus = canSwitch;
		_toggle.SetClass( "hidden", !canSwitch );
		var canConfigure = _section.CanConfigure( _query.Key );
		_configure.AcceptsFocus = canConfigure;
		_configure.SetClass( "hidden", !canConfigure );

		var ready = full is not null && summary.Running;
		var changed = accessChanged || _summary != summary || _stamp != page.Stamp || _running != summary.Running
			|| _enabled != summary.Enabled || _ready != ready;
		if ( changed )
		{
			_summary = summary;
			_stamp = page.Stamp;
			_access = data.LogAccessVersion;
			_running = summary.Running;
			_ready = ready;
			Header( summary );
			_overview.DeleteChildren( true );
			SuperuserModulesParts.Overview( _overview, full ?? summary, page );
		}
		if ( !changed && (!_ready || full.Commands.Count == 0 || !CatalogChanged( data )) ) return;
		_info.DeleteChildren( true );
		_commands.Clear();
		if ( _ready ) SuperuserModulesParts.Added( _info, data, full, _commands );
		SuperuserModulesParts.Needs( _info, data, summary );
		SuperuserModulesParts.Docs( _info, full ?? summary );
		_info.SetClass( "hidden", Reading || _info.ChildrenCount == 0 );
	}

	// Command descriptors can arrive separately from the module page. Ignore unrelated registry updates.
	bool CatalogChanged( SuperuserMenuData data )
	{
		var count = 0;
		foreach ( var command in data.Commands() )
		{
			if ( data.CommandInfo( command.Name ).Module != _query.Key || !SuperuserMenuCommandPages.Allowed( data, command ) ) continue;
			if ( !_commands.ContainsKey( command.Name ) || _commands[command.Name] != command ) return true;
			count++;
		}
		return count != _commands.Count;
	}

	public bool Reading => !_reader.HasClass( "hidden" );

	public void Suspend()
	{
		_request++;
		_reader.AddClass( "hidden" );
		_reader.DeleteChildren( true );
		_overview.RemoveClass( "hidden" );
		_info.SetClass( "hidden", _info.ChildrenCount == 0 );
	}

	void Inspect()
	{
		if ( Reading ) { Suspend(); return; }
		var input = new JsonObject();
		input["id"] = JsonValue.Create( _query.Key );
		_reader.RemoveClass( "hidden" );
		_overview.AddClass( "hidden" );
		_info.AddClass( "hidden" );
		var waiting = SuperuserEmptyState.Add( _reader, "" );
		waiting.Loading( true );
		var epoch = ++_request;
		System.Action<string> received = json =>
		{
			if ( epoch != _request || IsDeleting || Parent is null ) return;
			try
			{
				var result = SuperuserJson.Parse( json );
				var project = SuperuserJson.Item( SuperuserJson.Array( result, "projects", 1, "inspect" ), 0, "inspect" );
				var files = Json.Deserialize<Dictionary<string, string>>( project["files"].ToJsonString() );
				if ( project["id"].GetValue<string>() != _query.Key || SBRegistryHost.Hash( SBCompiler.Join( files ) ) != project["hash"].GetValue<string>() ) throw new Exception( "Source changed." );
				waiting.Delete( true );
				SBRegistryDetail.Files( _reader, files );
			}
			catch ( Exception )
			{
				waiting.Loading( false );
				waiting.Text = "Source unavailable. Close and reopen this view.";
			}
		};
		SBClient.Send( "inspect", input.ToJsonString(), received );
	}

	public static SuperuserMenuSetting Setting( List<SuperuserMenuSetting> settings, string key )
	{
		for ( int i = 0; i < settings.Count; i++ )
			if ( settings[i].Key == key ) return settings[i];
		return null;
	}
}
