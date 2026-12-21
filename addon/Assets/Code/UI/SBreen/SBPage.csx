/// <summary>Closed component vocabulary. No script-provided class names, styles, factories, events or markup.</summary>
public sealed class SBPage : Sandbox.UI.Panel
{
	public const string Sheet = "/Code/UI/SBreen/SBPage.scss";
	bool _preview;
	SBViewWire _source;
	SuperuserModal _modal;
	SuperuserWindow _window;
	int _checked = -1;
	List<SuperuserMenuSettingRow> _lists;
	List<string> _keys;
	List<SuperuserSettingsGroup> _rules;
	SBCatalogBinding _catalog;
	public Dictionary<string, string> PreviewSettings;
	public SBProgram PreviewProgram;
	SuperuserButton _accept;
	float _ready;
	int _seconds;
	Dictionary<string, string> _values = new Dictionary<string, string>();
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
		_lists = null;
		_keys = null;
		_rules = null;
		_catalog = null;
		_checked = -1;
		_source = source;
		var content = AddChild<Sandbox.UI.Panel>( "sb-stack sb-page-content superuser-scroll" );
		content.CanDragScroll = false;
		if ( source.Window ) Render( content, source );
		else if ( SBViewWire.Extension( source.Kind ) ) Fill( content, source );
		else if ( source.Kind == "ui.page" )
		{
			var module = _preview ? "" : SuperuserModulesRules.Title( SuperuserMenuSections.Data( this ), source.Module );
			var heading = SectionHeader.Add( content, module == source.Title ? "" : module );
			SuperuserText.Clip( heading.AddChild( new Sandbox.UI.Label( source.Title, "sb-title" ) ) );
			heading.SetChildIndex( heading.GetChild( 1, false ), 0 );
			Fill( content, source );
			if ( source.Children.Count == 0 ) EmptyState.Add( content, SuperuserLocale.Text( "Nothing here yet" ) );
		}
		else Render( content, source );
		SBContent.Refresh( this, _values );
		if ( _preview || reopen == "" ) return;
		if ( source.Window ) Open( source );
		else if ( source.Children is not null )
			foreach ( var child in source.Children )
				if ( child.Window && child.WindowKey == reopen ) Open( child );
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
				var shell = parent.AddChild( new ModalShell() );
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
		if ( kind == "ui.richText" || kind == "ui.richTextEditor" || kind == "ui.html" || kind == "ui.webView" ) SBContent.Add( parent, node, _values, _preview );
		else if ( kind == "ui.domainStatus" ) DomainStatus( parent, node );
		else if ( kind == "ui.tabs" || kind == "ui.pillNav" ) parent.AddChild( new SBPageTabs( this, node, _preview ) );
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
			if ( row || kind == "ui.stack" )
			{
				var gap = (int)node.Number( "gap", 0, 8f, 0f, 24f );
				group.Style.Set( "gap", gap + "px" );
				var align = node.Arg( "align", 1, "" );
				if ( row && (align == "start" || align == "end" || align == "center" || align == "stretch") ) group.AddClass( "sb-" + align );
			}
			if ( kind == "ui.scroll" ) group.AddClass( "sb-scroll superuser-scroll" );
			if ( kind == "ui.card" )
			{
				group.AddClass( "sb-card" );
				var title = node.Arg( "title", 0, "" );
				if ( title != "" ) SectionHeader.Add( group, title );
				var accent = node.Arg( "accent", 1, "" );
				if ( accent != "" ) Accent( group, accent );
			}
			Fill( group, node );
		}
		else if ( kind == "ui.callout" )
		{
			var box = parent.AddChild<Sandbox.UI.Panel>( "sb-stack sb-card sb-callout" );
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
			var chip = StatusBadge.Add( parent, node.Arg( "text", 0, "" ), SBPageActions.Tone( color ) );
			if ( color.StartsWith( "#" ) && color.Length == 7 )
			{
				chip.Style.FontColor = SBTint.Ink( color );
			}
		}
		else if ( kind == "ui.stat" )
		{
			var metrics = parent.AddChild( new MetricStrip() );
			metrics.AddMetric( node.Arg( "label", 0, "" ), new Sandbox.UI.Label( node.Arg( "value", 1, "" ) ) );
		}
		else if ( kind == "ui.table" ) Table( parent, node );
		else if ( kind == "ui.records" ) parent.AddChild( new SBRecordTable( _source, node, _preview, Target ) );
		else if ( kind == "ui.settings" ) Settings( parent, node );
		else if ( kind == "ui.settingsSave" )
		{
			if ( _preview ) parent.AddChild( new SuperuserButton( node.Label, "secondary", null ) );
			else parent.AddChild( new SBSettingsSubmit( node.Label ) ).Bind();
		}
		else if ( kind == "ui.collection" ) parent.AddChild( new SBRecordCollection( _source, node, _preview ) );
		else if ( kind == "ui.markup" ) SBMarkupView.Add( parent, node.Arg( "html", 0, "" ), node.Arg( "css", 1, "" ) );
		else if ( kind == "ui.layoutEditor" ) parent.AddChild( new SBLayoutSession( _source, node, _preview, PreviewProgram ) );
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
				System.Action retry = () => SBPageActions.Open( this, _source, node, Target, _values );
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
			if ( _preview ) SectionHeader.Add( parent, node.Slot );
			else parent.AddChild( new SBExtensionTabs( node.Slot, null ) );
		}
		else if ( SBViewWire.Button( kind ) || kind == "ui.playerAction" || kind == "ui.contextAction" )
		{
			if ( !_preview && _source.Kind == "ui.profileTab" && (Target == "" || (node.Targets is not null && !node.Targets.Contains( Target ))) ) return;
			System.Action click = () => { if ( !_preview ) SBPageActions.Open( this, _source, node, Target, _values ); };
			var icon = node.Arg( "icon", -1, "" );
			if ( parent is SuperuserDock dock ) dock.Item( icon, node.Label, click );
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
		StatusBadge.Add( bar, _preview ? "Preview only" : trusted ? "Trusted domain" : host == "" ? "Enter a public HTTPS address" : "Domain not trusted", trusted ? "ok" : "warn" );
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
		if ( _preview ) { SectionHeader.Add( parent, title ); return; }
		SuperuserSettingsGroup group = null;
		foreach ( var setting in SuperuserMenuSections.Data( this ).Settings() )
		{
			if ( setting.Module != node.Module || setting.Group != title || setting.ListUI == "rule_list" ) continue;
			if ( group is null )
			{
				var section = parent.AddChild<Sandbox.UI.Panel>( "sb-stack settings-workspace sb-settings-card" );
				section.StyleSheet.Load( "/Code/UI/Settings/SuperuserSettings.scss" );
				group = new SuperuserSettingsGroup( section, "module/" + node.Module, node.Module, title, "sbreen/" + node.Module + "/" + title, "" );
			}
			group.Register( setting );
		}
		if ( group is null ) return;
		group.Show( null, false, new List<SuperuserSettingsItem>() );
		_rules ??= new List<SuperuserSettingsGroup>();
		_rules.Add( group );
	}

	string ExampleValue( string setting )
	{
		var key = "settings." + setting;
		return PreviewSettings is not null && PreviewSettings.ContainsKey( key ) ? PreviewSettings[key] : "";
	}

	void RuleLists( Sandbox.UI.Panel parent, List<SBViewWire> nodes, int first, int last )
	{
		SuperuserSettingsGroup group = null;
		for ( int i = first; i <= last; i++ )
		{
			var node = nodes[i];
			var local = node.Arg( "items", 5, "" );
			var key = node.Module + "." + local;
			SuperuserMenuSetting item;
			if ( _preview )
			{
				item = new SuperuserMenuSetting();
				item.Module = node.Module;
				item.Key = key;
				item.ListUI = "rule_list";
				item.Kind = "list";
				item.Title = node.Arg( "label", 1, local );
				item.Description = node.Arg( "description", 2, "" );
				item.Placeholder = node.Arg( "placeholder", 3, "" );
				item.Value = ExampleValue( local );
			}
			else item = SuperuserModulesDetail.Setting( SuperuserMenuSections.Data( this ).Settings(), key );
			if ( item is null || item.ListUI != "rule_list" || item.Module != node.Module ) continue;
			group ??= new SuperuserSettingsGroup( parent, "module/" + node.Module, node.Module, "Lists", "sbreen/" + node.Module + "/" + local, "" );
			group.Register( item );
		}
		if ( group is null ) return;
		group.Panel.AddClass( "sb-list-group" );
		group.Show( null, false, null );
		if ( _preview ) { group.Editor.SetBusy( true ); return; }
		_rules ??= new List<SuperuserSettingsGroup>();
		_rules.Add( group );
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
		var key = node.Module + "." + name;
		var data = SuperuserMenuSections.Data( this );
		var item = SuperuserModulesDetail.Setting( data.Settings(), key );
		if ( item is null || item.Module != node.Module || item.Kind != "list" ) return;
		if ( picker && (item.ListUI != "asset_picker" || item.Catalog != kind) ) return;
		var section = parent.ChildrenCount > 0 ? parent.GetChild( parent.ChildrenCount - 1, false ) as SuperuserPropertySection : null;
		if ( section is null )
		{
			section = parent.AddChild( new SuperuserPropertySection( "Asset lists", true ) );
			section.AsCategory( "sbreen/" + node.Module + "/" + name, "", true );
		}
		var row = SuperuserMenuSettingRow.Make( item, section );
		foreach ( var field in row.Descendants )
		{
			if ( field is not SuperuserMenuSettingRow binding ) continue;
			_lists ??= new List<SuperuserMenuSettingRow>();
			_keys ??= new List<string>();
			_lists.Add( binding );
			_keys.Add( key );
			break;
		}
	}

	static void Accent( Sandbox.UI.Panel card, string value )
	{
		card.AddClass( value == "rule" || value == "accent" || value == "true" ? "sb-rule" : "sb-" + SBPageActions.Tone( value ) );
		if ( !value.StartsWith( "#" ) || value.Length != 7 ) return;
		card.Style.BackgroundColor = SBTint.Ink( value ).WithAlpha( 0.07f );
	}

	static void Table( Sandbox.UI.Panel parent, SBViewWire view )
	{
		var title = view.Arg( "title", 2, "" );
		if ( title != "" ) SectionHeader.Add( parent, title );
		var labels = view.Arg( "columns", 0, "" ).Split( ',' );
		var count = Math.Min( labels.Length, SuperuserUiLimits.MostColumns );
		var table = parent.AddChild( new SuperuserTable() );
		table.AddClass( "dense sb-table" );
		for ( int c = 0; c < count; c++ ) table.AddColumn( labels[c], 0f, true, false );
		var rows = new List<SuperuserTableRow>();
		var data = view.Arg( "rows", 1, "" ).Split( ';' );
		for ( int i = 0; i < data.Length && i < 200; i++ )
		{
			if ( data[i] == "" ) continue;
			var cells = data[i].Split( ',' );
			var row = new SuperuserTableRow();
			row.Key = i.ToString();
			for ( int c = 0; c < count && c < cells.Length; c++ ) row.Cells.Add( cells[c] );
			rows.Add( row );
		}
		table.SetRows( rows );
		table.Style.Height = Sandbox.UI.Length.Pixels( 84f + 32f * Math.Clamp( rows.Count, 1, 7 ) );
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
			if ( RealTime.Now < _ready || modal.Layer.IsClosing ) return;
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
		if ( _window is not null || _lists is not null || _rules is not null )
		{
			var data = SuperuserMenuSections.Data( this );
			if ( _checked != data.Version() )
			{
				_checked = data.Version();
				if ( _window is not null && !SBPageActions.Current( data, _source ) ) { _window.Delete( true ); return; }
				if ( _rules is not null ) foreach ( var group in _rules )
				{
					if ( !group.Panel.IsValid() ) continue;
					var allowed = true;
					foreach ( var binding in group.Items )
					{
						var setting = SuperuserModulesDetail.Setting( data.Settings(), binding.Key );
						if ( setting is null || !binding.Refresh( setting ) ) { allowed = false; break; }
					}
					group.Panel.SetClass( "hidden", !allowed );
				}
				if ( _lists is not null ) for ( int i = 0; i < _lists.Count; i++ )
				{
					var item = SuperuserModulesDetail.Setting( data.Settings(), _keys[i] );
					if ( !_lists[i].IsValid() ) continue;
					_lists[i].SetClass( "hidden", item is null );
					if ( item is not null ) _lists[i].Show( item.Value );
				}
			}
		}
		if ( _accept is null || _seconds == 0 ) return;
		var remaining = Math.Max( 0, (int)MathF.Ceiling( _ready - RealTime.Now ) );
		if ( _seconds == remaining ) return;
		_seconds = remaining;
		_accept.Text = AcceptLabel( remaining );
		if ( remaining == 0 ) _accept.SetEnabled( true, "" );
	}
}
