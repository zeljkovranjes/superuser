/// <summary>Closed component vocabulary. No script-provided class names, styles, factories, events or markup.</summary>
public sealed class SBPage : Sandbox.UI.Panel
{
	public const string Sheet = "/Code/UI/SBreen/SBPage.scss";
	bool _preview;
	SBViewWire _source;
	SuperuserModal _modal;
	SuperuserWindow _window;
	int _checked = -1;
	List<SBPageSettings> _groups;
	int _settingsVersion = -1;
	float _deferred;
	SBCatalogBinding _catalog;
	public Dictionary<string, string> PreviewSettings;
	public SBProgram PreviewProgram;
	SuperuserButton _accept;
	float _ready;
	int _seconds;
	Dictionary<string, string> _values = new Dictionary<string, string>();
	List<System.Action<string, string>> _watchers;
	List<SBPanelCondition> _conditions;
	List<SBPanelInput> _inputs;
	SBHub _readings;
	public string OpenWindow { get; private set; } = "";
	public string Target = "";

	public SBPage( bool preview )
	{
		_preview = preview;
		AddClass( "sb-page" );
		if ( !preview ) StyleSheet.Load( Sheet );
	}

	public void Show( SBViewWire source, string reopen )
	{
		CloseWindow();
		DeleteChildren( true );
		_values.Clear();
		_watchers = null;
		_conditions = null;
		_inputs = null;
		_groups = null;
		_settingsVersion = -1;
		_deferred = 0f;
		_catalog = null;
		_checked = -1;
		_source = source;
		var content = AddChild<Sandbox.UI.Panel>( "sb-stack sb-page-content superuser-scroll" );
		content.CanDragScroll = false;
		if ( source.Window ) Render( content, source );
		else if ( SBViewWire.Extension( source.Kind ) ) Fill( content, source );
		else if ( source.Kind == "ui.page" )
		{
			// The main window and its pop-outs already name this page. Only the inline preview has no title bar.
			if ( _preview ) SuperuserSectionHeader.Add( content, source.Title );
			else content.AddClass( "sb-workspace" );
			Fill( content, source );
			if ( !_preview ) SourceLabel( content, source );
			if ( source.Children.Count == 0 ) SuperuserEmptyState.Add( content, SuperuserLocale.Text( "Nothing here yet" ) );
		}
		else Render( content, source );
		SBContent.Refresh( this, _values );
		if ( _preview || reopen == "" ) return;
		if ( source.Window ) Open( source );
		else if ( source.Children is not null )
			foreach ( var child in source.Children )
				if ( child.Window && child.WindowKey == reopen ) Open( child );
	}

	void SourceLabel( Sandbox.UI.Panel content, SBViewWire source )
	{
		var data = SuperuserMenuSections.Data( this );
		var module = SuperuserModulesRules.Title( data, source.Module );
		var addon = SuperuserAddonMark.Of( data, source.Module );
		if ( module == source.Title && addon is null ) return;
		Sandbox.UI.Panel bar = null;
		foreach ( var child in content.Descendants )
		{
			if ( child is SBRecordTable records )
			{
				bar = records.SourceRow();
				break;
			}
			if ( !child.HasClass( "ui-nav" ) && !child.HasClass( "record-toolbar" ) ) continue;
			bar = child;
			break;
		}
		if ( bar is null )
		{
			bar = content.AddChild<Sandbox.UI.Panel>( "ui-heading" );
			content.SetChildIndex( bar, 0 );
		}
		if ( module != source.Title ) SuperuserStatusBadge.Add( bar, module, "muted" ).AddClass( "sb-source" );
		if ( addon is not null ) SuperuserAddonMark.Icon( bar, addon.Workshop );
	}

	void Fill( Sandbox.UI.Panel parent, SBViewWire group )
	{
		for ( int i = 0; i < group.Children.Count; i++ )
		{
			var child = group.Children[i];
			if ( child.Kind != "ui.rule_list" ) { Render( parent, child ); continue; }
			var start = i;
			while ( i + 1 < group.Children.Count && group.Children[i + 1].Kind == "ui.rule_list" && group.Children[i + 1].Module == child.Module ) i++;
			RuleLists( parent, group.Children, start, i );
		}
	}

	public void MountTab( Sandbox.UI.Panel parent, SBViewWire node )
	{
		Render( parent, node );
		SBContent.Refresh( this, _values );
		if ( !_preview ) return;
		foreach ( var child in parent.Descendants )
			if ( child.AcceptsFocus && child is not SuperuserSegmented ) child.AcceptsFocus = false;
	}

	void Render( Sandbox.UI.Panel parent, SBViewWire node )
	{
		if ( node.Window )
		{
			if ( _preview )
			{
				var shell = parent.AddChild( new SuperuserModalShell() );
				shell.BuildShell( "md", node.Title, node.Module, null );
				shell.AddClass( "sb-inline-window" );
				Fill( shell.Body, node );
				if ( node.Kind != "ui.window" ) shell.AddAction( AcceptLabel( Delay( node ) ), "primary", null );
			}
			else
			{
				System.Action open = () => Open( node );
				parent.AddChild( new SuperuserButton( node.Title, "secondary", open ) );
			}
			return;
		}
		var kind = node.Kind;
		if ( kind == SBViewWire.External )
		{
			if ( !_preview ) SuperuserAddonMount.Add( parent, node.Module, node.Arg( "panel", -1, "" ), Target );
		}
		else if ( SBPanelRules.Known( kind ) && kind != "ui.confirm" ) PanelControl( parent, node );
		else if ( kind == "ui.richText" || kind == "ui.richTextEditor" || kind == "ui.html" || kind == "ui.webView" ) SBContent.Add( parent, node, _values, _preview );
		else if ( kind == "ui.domainStatus" ) DomainStatus( parent, node );
		else if ( kind == "ui.tabs" || kind == "ui.pillNav" )
		{
			// A condition around tabs must not grow to the height of a long settings pane.
			if ( parent.HasClass( "sb-workspace" ) ) parent.AddClass( "sb-tab-host" );
			parent.AddChild( new SBPageTabs( this, node, _preview ) );
		}
		else if ( kind == "ui.dock" ) Fill( parent.AddChild( new SuperuserDock() ), node );
		else if ( kind == "ui.latticeLoader" )
		{
			var grid = (int)node.Number( "grid", -1, 3f, 3f, 4f );
			var loader = parent.AddChild( new SuperuserLatticeLoader() );
			loader.Build( node.Label, node.Arg( "status", 1, "working" ), grid, node.Arg( "pattern", -1, grid == 3 ? "orbit" : "sweep" ),
				(int)node.Number( "step", -1, 90f, 50f, 2000f ), node.Arg( "showTimer", -1, "false" ) == "true", (int)node.Number( "elapsedMs", -1, 0f, 0f, 86400000f ) );
		}
		else if ( kind == "ui.grid" || kind == "ui.splitPane" )
		{
			var columns = parent.AddChild( new SBPageColumns( node ) );
			foreach ( var child in node.Children ) Render( columns.AddChild<Sandbox.UI.Panel>( "sb-stack sb-cell" ), child );
		}
		else if ( kind == "ui.stack" || kind == "ui.row" || kind == "ui.scroll" || kind == "ui.card" )
		{
			var row = kind == "ui.row";
			var group = parent.AddChild<Sandbox.UI.Panel>( row ? "sb-row" : "sb-stack" );
			if ( kind == "ui.stack" && parent.HasClass( "sb-workspace" ) ) group.AddClass( "sb-workspace" );
			if ( row || kind == "ui.stack" )
			{
				var gap = (int)node.Number( "gap", 0, group.HasClass( "sb-workspace" ) ? 12f : 8f, 0f, 24f );
				group.Style.Set( "gap", gap + "px" );
				var align = node.Arg( "align", 1, "" );
				if ( row && (align == "start" || align == "end" || align == "center" || align == "stretch") ) group.AddClass( "sb-" + align );
			}
			if ( kind == "ui.scroll" ) group.AddClass( "sb-scroll superuser-scroll" );
			if ( kind == "ui.card" )
			{
				group.AddClass( "sb-card ui-card" );
				var title = node.Arg( "title", 0, "" );
				if ( title != "" ) SuperuserSectionHeader.Add( group, title );
				var accent = node.Arg( "accent", 1, "" );
				if ( accent != "" ) Accent( group, accent );
			}
			Fill( group, node );
		}
		else if ( kind == "ui.callout" )
		{
			var box = parent.AddChild<Sandbox.UI.Panel>( "sb-stack ui-card sb-card sb-callout" );
			var type = node.Arg( "type", 0, "info" );
			Accent( box, type );
			var title = node.Arg( "title", 1, "" );
			if ( title != "" ) box.AddChild( new Sandbox.UI.Label( title, "sb-callout-title" ) );
			box.AddChild( new Sandbox.UI.Label( node.Arg( "text", 2, "" ), "sb-copy" ) );
		}
		else if ( kind == "ui.divider" ) parent.AddChild<Sandbox.UI.Panel>( "sb-divider" );
		else if ( kind == "ui.badge" || kind == "ui.playerBadge" )
		{
			var color = node.Arg( kind == "ui.badge" ? "color" : "tone", 1, "" );
			var chip = SuperuserStatusBadge.Add( parent, node.Arg( "text", 0, "" ), SBPageActions.Tone( color ) );
			if ( color.StartsWith( "#" ) && color.Length == 7 ) chip.Style.FontColor = SBTint.Ink( color );
		}
		else if ( kind == "ui.stat" )
		{
			var metrics = parent.AddChild( new SuperuserMetricStrip() );
			metrics.AddMetric( node.Arg( "label", 0, "" ), new Sandbox.UI.Label( node.Arg( "value", 1, "" ) ) );
		}
		else if ( kind == "ui.table" ) parent.AddChild( new SBPanelTable() ).Build( this, _source, node, _preview );
		else if ( kind == "ui.records" ) parent.AddChild( new SBRecordTable( _source, node, _preview, Target ) );
		else if ( kind == "ui.zoneMap" ) parent.AddChild( new SBZoneMap() ).Build( this, _source, node, _preview );
		else if ( kind == "ui.settings" ) Settings( parent, node );
		else if ( kind == "ui.settingsSave" )
		{
			if ( _preview ) parent.AddChild( new SuperuserButton( node.Label, "secondary", null ) );
			else parent.AddChild( new SBSettingsSubmit( this, node.Label ) ).Bind();
		}
		else if ( kind == "ui.collection" ) parent.AddChild( new SBRecordCollection( _source, node, _preview ) );
		else if ( kind == "ui.markup" ) SBMarkupView.Add( parent, node.Arg( "html", 0, "" ), node.Arg( "css", 1, "" ) );
		else if ( kind == "ui.layoutEditor" ) parent.AddChild( new SBLayoutSession( _source, node, _preview, PreviewProgram ) );
		else if ( kind == "ui.workbench" ) parent.AddChild( new SBWorkbenchSession( _source, node, _preview ) );
		else if ( kind == "ui.readerEditor" ) parent.AddChild( new SBReaderEditor() ).Build( _source, node, _preview, PreviewProgram );
		else if ( kind == "ui.assignments" ) parent.AddChild( new SBAssignmentStudio( _source, node, _preview ) );
		else if ( kind == "ui.statEditor" ) _catalog = new SBCatalogBinding( parent, _source, node, _preview );
		else if ( kind == "ui.assetList" || kind == "ui.asset_picker" ) AssetList( parent, node );
		else if ( kind == "ui.rule_list" )
		{
			var single = new List<SBViewWire>();
			single.Add( node );
			RuleLists( parent, single, 0, 0 );
		}
		else if ( kind == "ui.statusMark" )
		{
			var mark = parent.AddChild( new SuperuserStatusMark( node.Label ) );
			mark.Clip();
			mark.Show( node.Arg( "status", 1, "pending" ), node.Number( "progress", 2, -1f, 0f, 1f ), node.Arg( "strike", -1, "true" ) == "true" );
		}
		else if ( kind == "ui.callChip" )
		{
			var chip = parent.AddChild( new SuperuserCallChip() );
			chip.Show( node.Label, node.Arg( "argument", 1, "" ), node.Arg( "status", 2, "running" ), node.Arg( "icon", -1, "code" ),
				node.Number( "expectedMs", -1, 2500f, 100f, 3600000f ), node.Number( "elapsedMs", -1, 0f, 0f, 86400000f ), node.Arg( "showTimer", -1, "true" ) == "true" );
			if ( !_preview && node.Command != "" && chip.HasClass( "error" ) && (Target == "" || node.Targets is null || node.Targets.Contains( Target )) )
			{
				System.Action retry = () => { if ( CanReview() ) SBPageActions.Open( this, _source, node, Target, _values ); };
				chip.AddChild( new SuperuserIconButton( "reset", SuperuserLocale.Text( "Retry" ), "", retry ) );
			}
		}
		else if ( kind == "ui.keyReveal" )
		{
			var value = node.Arg( "value", 1, "" );
			var enabled = value.Length <= 128 && node.Arg( "disabled", -1, "" ) != "true";
			var row = parent.AddChild<Sandbox.UI.Panel>( "key-reveal" );
			SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( node.Label, "sb-field-label" ) ) );
			var key = row.AddChild( new SuperuserSecretField() );
			key.ReadOnly = true;
			key.Fill( value.Length <= 128 ? value : "" );
			var eye = row.AddChild( new SuperuserRevealButton( key ) );
			System.Func<bool> permitted = () => enabled && row.IsVisible;
			eye.CanReveal = permitted;
			eye.SetClass( "disabled", !enabled );
			if ( !_preview && node.Arg( "copyable", -1, "true" ) == "true" )
			{
				SuperuserIconButton copy = null;
				System.Action press = () => { if ( permitted() ) SuperuserPlayerMenu.CopyBeside( copy, node.Label, key.Secret ); };
				copy = row.AddChild( new SuperuserIconButton( "copy", SuperuserLocale.Text( "Copy" ), "", press ) );
				copy.SetEnabled( enabled && value != "", "" );
			}
		}
		else if ( kind == "ui.input" || kind == "ui.select" || kind == "ui.toggle" || kind == "ui.colorPicker"
			|| SBViewWire.Field( kind ) )
		{
			var field = parent.AddChild( new SBPageField() );
			field.Build( this, node, _values, _preview );
		}
		else if ( kind == "ui.slot" )
		{
			if ( _preview ) SuperuserSectionHeader.Add( parent, node.Slot );
			else parent.AddChild( new SBExtensionTabs( node.Slot, null ) );
		}
		else if ( SBViewWire.Button( kind ) || kind == "ui.playerAction" || kind == "ui.contextAction" )
		{
			if ( !_preview && _source.Kind == "ui.profileTab" && (Target == "" || (node.Targets is not null && !node.Targets.Contains( Target ))) ) return;
			System.Action click = () => { if ( !_preview && CanReview() ) SBPageActions.Open( this, _source, node, Target, _values ); };
			var icon = node.Arg( "icon", -1, "" );
			if ( kind == "ui.confirm" ) SBPanelControls.Confirm( parent, node, click );
			else if ( parent is SuperuserDock dock ) dock.Item( icon, node.Label, click );
			else if ( SBViewWire.Confirm( kind ) )
			{
				var delay = kind == "ui.fuseButton" ? 4000f : kind == "ui.slideCommit" ? 1500f : 2000f;
				var confirm = parent.AddChild( new SuperuserCommitButton() );
				confirm.Build( kind, node.Label, icon, node.Arg( "doneLabel", -1, _preview ? "Preview" : "Review" ), node.Arg( "undoLabel", -1, "Undo" ),
					(int)node.Number( "durationMs", -1, delay, 400f, 15000f ), node.Arg( "disabled", -1, "" ) == "true", click );
			}
			else
			{
				var button = parent.AddChild( new SuperuserButton( node.Label, SBPageActions.Style( node ), click ) );
				if ( SuperuserIcons.Glyph( icon ) != "" ) button.LeadingIcon( icon );
			}
		}
		else if ( kind == "ui.copyChip" )
		{
			var label = node.Arg( "label", 0, "" );
			var value = node.Arg( "value", 1, "" );
			SBRich.Copy( parent, label, value, _preview );
		}
	}

	void DomainStatus( Sandbox.UI.Panel parent, SBViewWire node )
	{
		var site = parent.AddChild<Sandbox.UI.Panel>( "sb-content" );
		var host = SBWebPolicy.Host( node.Arg( "url", -1, "" ) );
		var trusted = host != "" && node.Arg( "trusted", -1, "" ) == "true";
		var bar = site.AddChild<Sandbox.UI.Panel>( "sb-site-actions" );
		SuperuserStatusBadge.Add( bar, _preview ? "Preview only" : trusted ? "Trusted domain" : host == "" ? "Enter a public HTTPS address" : "Domain not trusted", trusted ? "ok" : "warn" );
		if ( host != "" ) SBRegistryRow.Plain( bar, "sb-code", host );
		if ( _preview || node.Arg( "manage", -1, "" ) != "true" ) return;
		System.Action manage = () =>
		{
			var root = SuperuserMenuSections.Root( this );
			if ( root is not null && root.Allowed( "settings" ) ) root.Go( "settings", "moderation.trusted_web_domains" );
		};
		bar.AddChild( new SuperuserButton( "Manage trusted domains", "ghost", manage ) );
	}

	void Settings( Sandbox.UI.Panel parent, SBViewWire node )
	{
		var title = node.Arg( "group", 0, "" );
		if ( _preview ) { SuperuserSectionHeader.Add( parent, title ); return; }
		Track( new SBPageSettings( parent, node, title, title ) );
	}

	void Track( SBPageSettings group )
	{
		_groups ??= new List<SBPageSettings>();
		_groups.Add( group );
		group.Refresh( SuperuserMenuSections.Data( this ).Settings() );
	}

	public void RefreshSettings()
	{
		if ( _groups is null ) return;
		var data = SuperuserMenuSections.Data( this );
		var changed = _settingsVersion != data.SettingsVersion;
		if ( !changed && (_deferred == 0f || RealTime.Now < _deferred) ) return;
		_settingsVersion = data.SettingsVersion;
		_deferred = 0f;
		var rebind = false;
		foreach ( var group in _groups )
		{
			if ( !changed && !group.Deferred ) continue;
			if ( group.Refresh( data.Settings() ) ) rebind = true;
			if ( group.Deferred ) _deferred = RealTime.Now + 0.25f;
		}
		if ( rebind ) foreach ( var child in Descendants ) if ( child is SBSettingsSubmit submit ) submit.Bind();
	}

	string ExampleValue( string setting )
	{
		var key = "settings." + setting;
		return PreviewSettings is not null && PreviewSettings.ContainsKey( key ) ? PreviewSettings[key] : "";
	}

	void RuleLists( Sandbox.UI.Panel parent, List<SBViewWire> nodes, int first, int last )
	{
		var start = nodes[first];
		var scope = start.Arg( "items", 5, "" );
		if ( !_preview )
		{
			var lists = new SBPageSettings( parent, start, "Lists", scope );
			for ( int i = first; i <= last; i++ ) lists.Include( nodes[i].Arg( "items", 5, "" ), "" );
			Track( lists );
			return;
		}
		var group = new SuperuserSettingsGroup( parent, "module/" + start.Module, start.Module, "Lists", "sbreen/" + start.Module + "/" + scope, "" );
		for ( int i = first; i <= last; i++ )
		{
			var node = nodes[i];
			var local = node.Arg( "items", 5, "" );
			var item = new SuperuserMenuSetting();
			item.Module = node.Module;
			item.Key = node.Module + "." + local;
			item.ListUI = "rule_list";
			item.Kind = "list";
			item.Title = node.Arg( "label", 1, local );
			item.Description = node.Arg( "description", 2, "" );
			item.Placeholder = node.Arg( "placeholder", 3, "" );
			item.Value = ExampleValue( local );
			group.Register( item );
		}
		group.Panel.AddClass( "sb-list-group" );
		group.Show( null, false, null );
		group.Editor.SetBusy( true );
	}

	void AssetList( Sandbox.UI.Panel parent, SBViewWire node )
	{
		var picker = node.Kind == "ui.asset_picker";
		var name = picker ? node.Arg( "blockedItems", 2, "" ) : node.Arg( "name", 0, "" );
		var kind = node.Arg( picker ? "assetSource" : "catalog", 1, "" );
		if ( _preview && picker )
		{
			var cell = parent.AddChild( new SuperuserPropertyRow( node.Title, "setting-list" ) );
			var browse = new SuperuserButton( SuperuserMenuSettingRow.AssetLabel( ExampleValue( name ) ), "secondary", null );
			browse.SetEnabled( false, "" );
			cell.AddControl( browse );
			return;
		}
		if ( _preview )
		{
			var example = parent.AddChild( new SuperuserSuggestField( "Search " + kind ) );
			example.AcceptsFocus = false;
			return;
		}
		var previous = _groups is null ? null : _groups[_groups.Count - 1];
		if ( previous is not null && previous.AdjacentAssets( parent ) )
		{
			previous.Include( name, picker ? kind : "" );
			previous.Refresh( SuperuserMenuSections.Data( this ).Settings() );
			return;
		}
		var group = new SBPageSettings( parent, node, "Asset lists", name );
		group.Include( name, picker ? kind : "" );
		Track( group );
	}

	static void Accent( Sandbox.UI.Panel card, string value )
	{
		card.AddClass( value == "rule" || value == "accent" || value == "true" ? "sb-rule" : "sb-" + SBPageActions.Tone( value ) );
		if ( value.StartsWith( "#" ) && value.Length == 7 ) card.Style.BackgroundColor = SBTint.Ink( value ).WithAlpha( 0.07f );
	}

	void PanelControl( Sandbox.UI.Panel parent, SBViewWire node )
	{
		var kind = node.Kind;
		if ( SBPanelRules.Input( kind ) )
		{
			var input = parent.AddChild( new SBPanelInput() );
			_inputs ??= new List<SBPanelInput>();
			_inputs.Add( input );
			input.Build( this, node, _preview );
		}
		else if ( kind == "ui.when" || kind == "ui.validation" || kind == "ui.progress" || kind == "ui.live" )
		{
			var control = parent.AddChild( new SBPanelCondition() );
			_conditions ??= new List<SBPanelCondition>();
			_conditions.Add( control );
			control.Build( this, node );
			if ( kind == "ui.when" )
			{
				if ( parent.HasClass( "sb-workspace" ) ) control.AddClass( "sb-workspace" );
				Fill( control, node );
			}
		}
		else if ( kind == "ui.accordion" )
		{
			var open = node.Arg( "open", -1, "" ) == "true";
			var group = parent.AddChild( new SuperuserPropertySection( node.Title, open ) );
			group.AsCategory( "sbreen/" + node.Id, "", open );
			group.Content.AddClass( "sb-stack" );
			Fill( group.Content, node );
		}
		else if ( kind == "ui.chart" ) parent.AddChild( new SBPanelChart() ).Build( this, node, _preview );
		else if ( kind == "ui.tree" ) SBPanelControls.Tree( this, parent, node );
		else if ( kind == "ui.breadcrumbs" ) SBPanelControls.Breadcrumbs( this, parent, node );
		else if ( kind == "ui.emptyState" ) SuperuserEmptyState.Add( parent, node.Spec.Args["message"] );
		else if ( kind == "ui.toast" ) SBPanelControls.Toast( parent, node, _preview );
	}

	public string PanelValue( string key ) => _values.ContainsKey( key ) ? _values[key] : "";

	Dictionary<string, string> _labels;
	public string PanelLabel( string key ) => _labels is not null && _labels.ContainsKey( key ) ? _labels[key] : "";
	public void SetPanelLabel( string key, string label )
	{
		if ( key == "" ) return;
		_labels ??= new Dictionary<string, string>();
		_labels[key] = label ?? "";
	}

	public void WatchPanelValue( System.Action<string, string> listener )
	{
		if ( listener is null ) return;
		_watchers ??= new List<System.Action<string, string>>();
		_watchers.Add( listener );
	}

	public void SetPanelValue( string key, string value )
	{
		if ( key == "" || _values.ContainsKey( key ) && _values[key] == value ) return;
		_values[key] = value;
		SBContent.Refresh( this, _values );
		if ( _watchers is null ) return;
		for ( int i = 0; i < _watchers.Count; i++ ) _watchers[i]( key, value );
	}

	public string PanelReading( string module, string scope, string name )
	{
		if ( _preview )
		{
			if ( PreviewProgram is null || PreviewProgram.Id != module || !PreviewProgram.Data.Visible( scope, name ) ) return "";
			return PreviewProgram.Data.Field( scope, name ).Initial().Text;
		}
		if ( _readings is null || !_readings.IsValid() || _readings.GameObject.IsDestroyed
			|| Networking.IsActive && _readings.GameObject.Network.Owner is not null ) _readings = SBHub.Find();
		if ( _readings is null ) return "";
		var subject = scope == "server" ? "" : SuperuserMenuSections.Data( this ).SteamId();
		if ( scope == "player" && subject == "" ) return "";
		return _readings.Sync.Read( module, subject, name );
	}

	public bool CanReview()
	{
		if ( _inputs is not null )
			foreach ( var input in _inputs )
				if ( !input.CanReview() ) return false;
		if ( _conditions is not null )
			foreach ( var control in _conditions )
				if ( !control.UpdateValue() && control.Parent.IsVisible ) return false;
		return true;
	}

	static int Delay( SBViewWire node ) => (int)node.Number( "acceptDelay", 4, 0f, 0f, 60f );

	static string AcceptLabel( int seconds ) => SuperuserLocale.Text( "Accept" ) + (seconds > 0 ? " (" + seconds + "s)" : "");

	void Open( SBViewWire node )
	{
		var root = SuperuserMenuSections.Root( this );
		if ( root is null || !root.IsOpen || !SBPageActions.Current( root.Data, _source ) ) return;
		CloseWindow();
		if ( node.Kind == "ui.window" )
		{
			PopOut( root, node );
			return;
		}
		var size = node.Arg( "size", 2, "md" );
		var drawer = node.Kind == "ui.drawer";
		var modal = SuperuserModal.Open( this, drawer ? "sheet" : size == "sm" || size == "lg" ? size : size == "full" ? "l" : "md", node.Title, node.Module );
		_modal = modal;
		OpenWindow = node.WindowKey;
		modal.Layer.StyleSheet.Load( Sheet );
		modal.Layer.SetClass( "sb-drawer", drawer );
		modal.SetClass( "sb-full", size == "full" && !drawer );
		var dismissible = node.Arg( "dismissible", 3, "true" ) != "false";
		modal.Layer.ScrimCloses = dismissible;
		modal.CloseButton.SetEnabled( dismissible, "" );
		System.Func<bool> keep = () => !dismissible;
		modal.Layer.KeepOpenOnEscape = keep;
		System.Action closed = () => { _modal = null; _accept = null; OpenWindow = ""; };
		modal.Layer.Closed = closed;
		var canvas = modal.Body.AddChild( new SBPage( false ) );
		canvas._source = _source;
		canvas.Fill( canvas, node );
		SBContent.Refresh( canvas, canvas._values );
		_seconds = Delay( node );
		_ready = RealTime.Now + _seconds;
		System.Action accept = () =>
		{
			if ( RealTime.Now < _ready || modal.Layer.IsClosing || node.Command != "" && !canvas.CanReview() ) return;
			modal.Close();
			if ( node.Command != "" ) SBPageActions.Open( this, _source, node, "", canvas._values );
		};
		_accept = modal.AddAction( AcceptLabel( _seconds ), "primary", accept );
		_accept.SetEnabled( _seconds == 0, "" );
	}

	void PopOut( SuperuserMenuRoot root, SBViewWire node )
	{
		if ( !SBParser.IsId( node.Module ) || !SuperuserKey.IsValid( node.WindowKey ) ) return;
		var tag = "script-" + node.Module.Length + "-" + node.Module + "-" + node.WindowKey;
		foreach ( var child in root.Children )
		{
			if ( child is not SuperuserWindow existing || !existing.HasClass( tag ) ) continue;
			if ( existing.IsMinimised ) existing.ToggleMinimised();
			root.SetChildIndex( existing, root.ChildrenCount - 1 );
			return;
		}
		var width = node.Number( "width", 2, 640f, 360f, 1080f );
		var height = node.Number( "height", 3, 460f, 220f, 800f );
		var window = new SuperuserWindow( node.Title, "superuser/windows/" + tag + ".json", 360f, 220f, width, height, node.Arg( "resizable", 4, "true" ) != "false" );
		window.AddClass( tag );
		window.SetChip( node.Module, false, "" );
		System.Action close = () => window.Delete( true );
		window.AddClose( close );
		root.Adopt( window );
		var canvas = window.Body.AddChild( new SBPage( false ) );
		canvas._source = _source;
		canvas._window = window;
		var content = canvas.AddChild<Sandbox.UI.Panel>( "sb-stack sb-page-content superuser-scroll" );
		canvas.Fill( content, node );
		SBContent.Refresh( canvas, canvas._values );
	}

	public void CloseWindow()
	{
		if ( _modal is not null && !_modal.IsDeleting && _modal.Parent is not null ) _modal.Close();
	}

	public override void Tick()
	{
		base.Tick();
		if ( !_preview ) _catalog?.Tick();
		if ( _conditions is not null ) foreach ( var control in _conditions ) control.UpdateValue();
		if ( _window is not null )
		{
			var data = SuperuserMenuSections.Data( this );
			if ( _checked != data.Version() && !SBPageActions.Current( data, _source ) ) { _window.Delete( true ); return; }
			_checked = data.Version();
		}
		RefreshSettings();
		if ( _accept is null || _seconds == 0 ) return;
		var remaining = Math.Max( 0, (int)MathF.Ceiling( _ready - RealTime.Now ) );
		if ( _seconds == remaining ) return;
		_seconds = remaining;
		_accept.Text = AcceptLabel( remaining );
		if ( remaining == 0 ) _accept.SetEnabled( true, "" );
	}
}
