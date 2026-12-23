/// <summary>Compile only known display data. No expressions or setting substitutions in authority-bearing fields.</summary>
public sealed class SBViewChecker
{
	SBChecker _checker;
	List<string> _containers = new List<string>();
	HashSet<string> _channels = new HashSet<string>();
	HashSet<string> _prefixes = new HashSet<string>();
	HashSet<string> _providers = new HashSet<string>();
	HashSet<string> _presets = new HashSet<string>();
	HashSet<string> _ruleIds = new HashSet<string>();
	HashSet<string> _layouts = new HashSet<string>();
	HashSet<string> _queries = new HashSet<string>();
	string _pagePermission = "";
	string _workbench, _workbenchPermission;
	public bool InContainer => _containers.Count > 0;

	public SBViewChecker( SBChecker checker )
	{
		_checker = checker;
	}

	public void Finish()
	{
		var schema = _checker.Program.Collection;
		if ( _workbench is not null && !SBWorkbenchRules.Panel( _checker.Program, _workbench, _workbenchPermission ) )
			throw new Exception( "1:1: A workbench needs a panel surface with the same local permission as its page." );
		if ( (_layouts.Count > 0 || _checker.Program.LayoutPermission != "") && !_providers.Contains( "ui.scoreboard" ) )
			throw new Exception( "1:1: Layout presets and editors require a ui.scoreboard in this module." );
		foreach ( var command in _checker.Program.Commands )
			if ( command.WritesStats && (_checker.Program.Stats is null || command.Perm != _checker.Program.Stats.Perm) )
				throw new Exception( command.Site.At + "Stat mutations require a ui.statEditor with the same perm:." );
		foreach ( var capability in _checker.Program.Capabilities )
		{
			if ( schema is null && capability.StartsWith( "records." ) ) throw new Exception( "1:1: Record operations require ui.collection." );
			if ( capability == "events.stats.changed" && _checker.Program.Stats is null ) throw new Exception( "1:1: stats.changed requires ui.statEditor." );
			if ( (schema is null || !schema.Spatial) && (capability.StartsWith( "events.editor." ) || capability.StartsWith( "events.contact." ) || capability.StartsWith( "contact." )
				|| capability == "records.at" || capability == "records.shape" || capability == "records.center" || capability == "records.travel" || capability == "records.current") )
				throw new Exception( "1:1: " + capability + " requires a spatial ui.collection." );
		}
	}

	public void Add( SBNode node )
	{
		var kind = node.Name;
		var panel = SBPanelRules.Known( kind );
		if ( _containers.Count > 0 && _containers[_containers.Count - 1] == "ui.dock" && kind != "ui.end" && kind != "ui.button" )
			throw new Exception( node.Site.At + "A dock accepts only ui.button children." );
		var member = kind == "ui.variant" || kind == "ui.attribute";
		var inside = _containers.Count > 0 && _containers[_containers.Count - 1] == "ui.collection";
		if ( member != inside && kind != "ui.end" )
			throw new Exception( node.Site.At + "Only ui.variant and ui.attribute belong directly inside a collection." );
		var record = member || kind == "ui.collection";
		var spec = SBCatalog.Find( kind );
		var view = new SBView { Kind = kind };
		var used = new HashSet<string>();
		var index = 0;
		var provider = kind == "ui.chatbox" || kind == "ui.scoreboard";
		var list = SBViewWire.ListSetting( kind );
		var surface = "";
		var command = "";
		var settingName = "";
		var catalog = "";
		var picker = kind == "ui.asset_picker" ? new SBPickerSpec() : null;
		foreach ( var child in node.Children )
		{
			var key = child.Key;
			if ( key == "onClick" && kind == "ui.button" ) key = "command";
			if ( key == "onChange" && kind == "ui.richTextEditor" ) key = "bind";
			// Five positional arguments omit the source unless items is supplied by name.
			if ( kind == "ui.rule_list" && index == 4 && key == "" && (node.Children.Count == 5 || node.Children[5].Key != "") )
			{
				key = "items";
				foreach ( var arg in node.Children ) if ( arg.Key == "items" ) key = "autocompleteSource";
			}
			var slot = key == "" ? index : spec.Keys.IndexOf( key );
			if ( slot < 0 || slot >= spec.Keys.Count || (key == "" && slot >= spec.Positional) ) throw new Exception( child.Site.At + "Unknown argument to " + kind + "." );
			var field = spec.Keys[slot];
			if ( !used.Add( field ) ) throw new Exception( child.Site.At + "Duplicate UI argument: " + field );
			if ( picker is not null && (field == "items" || field == "tabs") )
			{
				picker.Records( _checker, field, child );
				index++;
				continue;
			}
			if ( kind == "ui.statEditor" )
			{
				var type = spec.Types[slot];
				if ( type == "rows" || type == "list" )
				{
					if ( child.Op != "array" ) throw new Exception( child.Site.At + "Use literal stat lists." );
					if ( type == "rows" ) foreach ( var row in child.Children )
						if ( row.Op != "array" ) throw new Exception( row.Site.At + "Use literal stat rows." );
				}
				else if ( child.Op != "literal" && !(type == "number" && child.Op == "unary" && child.Name == "-") )
					throw new Exception( child.Site.At + "Stat editor settings must be literal." );
			}
			if ( (list || record || kind == "ui.records" || kind == "ui.zoneMap" || kind == "ui.readerEditor") && child.Op != "literal" && !(record && child.Op == "unary" && child.Name == "-") )
				throw new Exception( child.Site.At + field + " requires a literal." );
			if ( record || panel ) key = field;
			if ( (panel || kind == "ui.table" && slot >= 3) && child.Op == "read" ) throw new Exception( child.Site.At + "Use literal control options." );
			var value = kind == "ui.chart" && field == "values" && child.Op == "array" ? Points( child ) : Value( child, field, spec.Types[slot], kind );
			if ( field == "perm" ) _checker.Permission( child.Site, value );
			if ( kind == "ui.page" && field == "title" )
			{
				var title = value;
				if ( child.Op == "read" )
					foreach ( var option in _checker.Program.Settings ) if ( "settings." + option.Name == value ) { title = option.Default; break; }
				if ( !SBReader.VisibleLabel( title ) )
					throw new Exception( child.Site.At + "Page titles cannot contain control characters or hidden direction marks." );
			}
			if ( kind == "ui.layoutPreset" && child.Op != "literal" && child.Op != "array" )
				throw new Exception( child.Site.At + "Use literal preset options." );
			if ( field == "command" ) command = value;
			if ( kind == "ui.scoreboard" && field == "custom" && (child.Op != "literal" || !_checker.Program.Labels.Contains( value )) )
				throw new Exception( child.Site.At + "Use a local label.show key for the custom column." );
			if ( provider && field == "label" )
			{
				if ( child.Op != "literal" || child.Key != "label" ) throw new Exception( child.Site.At + "Use a literal label: module@version/hook." );
				SBHooks.ImportLabel( _checker.Program, value, child.Site.At );
			}
			if ( kind == "ui.playerTag" )
			{
				if ( _checker.Program.PlayerTag != "" || !_checker.Program.Labels.Contains( value ) )
					throw new Exception( child.Site.At + "Use one local label.show export as the player tag." );
				_checker.Program.PlayerTag = value;
			}
			if ( field == "status" && !value.StartsWith( "settings." ) && value != "running" && value != "done" )
			{
				if ( kind == "ui.statusMark" && value != "pending" && value != "failed" ) throw new Exception( child.Site.At + "Expected pending, running, done or failed." );
				if ( kind == "ui.callChip" && value != "idle" && value != "error" ) throw new Exception( child.Site.At + "Expected idle, running, done or error." );
			}
			if ( kind == "ui.latticeLoader" && field == "status" && !value.StartsWith( "settings." ) && value != "working" && value != "done" && value != "error" )
				throw new Exception( child.Site.At + "Expected working, done or error." );
			if ( (kind == "ui.rubberSegment" || kind == "ui.jellyRadio") && field == "options" && value.Split( ',' ).Length > 12 )
				throw new Exception( child.Site.At + "Use up to twelve options." );
			if ( SBViewWire.Numeric( kind ) && field == "step" && !value.StartsWith( "settings." ) && SuperuserArgumentParser.ReadNumber( value ) <= 0 )
				throw new Exception( child.Site.At + "Use a positive slider step." );
			if ( kind == "ui.keyReveal" && field == "value" && value.Length > 128 )
				throw new Exception( child.Site.At + "A key can display at most 128 characters." );
			if ( list )
			{
				key = field;
				if ( field == "items" || field == "blockedItems" ) settingName = value;
				if ( field == "autocompleteSource" || field == "assetSource" ) catalog = value;
				if ( field.StartsWith( "on" ) ) Callback( child.Site, field, value );
				if ( field == "title" || field == "label" || field == "description" || field == "placeholder" )
				{
					var required = field == "title" || field == "label";
					var max = required ? SuperuserSettingDefinition.MaximumTitleLength : SuperuserSettingDefinition.MaximumDescriptionLength;
					if ( (required && string.IsNullOrWhiteSpace( value )) || SBChatText.Clean( value, max ) != value )
						throw new Exception( child.Site.At + "Use single-line " + field + " text of up to " + max + " characters." );
				}
			}
			else if ( kind == "ui.assetList" )
			{
				if ( field == "name" ) settingName = value;
				if ( field == "catalog" ) catalog = value;
			}
			if ( field == "surface" ) surface = value;
			if ( (SBViewWire.Extension( kind ) && field == "title") || (kind == "ui.contextAction" && field == "label") )
			{
				if ( child.Op != "literal" || string.IsNullOrWhiteSpace( value ) || value.Length > 48 || SBChatText.Clean( value, 48 ) != value )
					throw new Exception( child.Site.At + "Use a short literal label (1 to 48 characters)." );
			}
			if ( kind == "ui.slot" && field == "name" )
			{
				var slots = _checker.Program.Slots;
				if ( _containers.Count != 1 || (_containers[0] != "ui.page" && _containers[0] != "ui.tab") || !SBParser.IsId( value ) || slots.Count >= 16 || slots.Contains( value ) )
					throw new Exception( child.Site.At + "Use up to 16 unique slots directly inside ui.page or ui.tab." );
				slots.Add( value );
				_checker.Capability( "slot:" + value );
			}
			if ( field == "url" )
			{
				var host = SBWebPolicy.Host( value );
				if ( host == "" ) throw new Exception( child.Site.At + "Use a literal HTTPS URL on a public DNS domain." );
				_checker.Capability( "domain:" + host );
			}
			if ( kind == "ui.domainStatus" && field == "name" && _checker.Setting( child.Site, "settings." + value ) != "string" )
				throw new Exception( child.Site.At + "Use the name of a local string setting for the web address." );
			if ( kind == "ui.html" && field == "format" && child.Op == "literal" && value != "html" && value != "markdown" && value != "plain" )
				throw new Exception( child.Site.At + "Use html, markdown or plain for the preview format." );
			if ( kind == "ui.stylePreset" )
			{
				if ( child.Op != "literal" || field == "title" && (!SBStyleBook.Valid( "preset", value, "" ) || !_presets.Add( value ) || _presets.Count > SBStyleBook.MaxExamples)
					|| field == "source" && (string.IsNullOrWhiteSpace( value ) || SBChatText.Clean( value, SBStyleBook.Limit ) != value) )
					throw new Exception( child.Site.At + "Use up to " + SBStyleBook.MaxExamples + " unique preset names (1 to 40 characters) and single-line sources (1 to 512 characters)." );
			}
			else if ( kind == "chat.channel" )
			{
				if ( field == "id" && (!SBChatText.Channel( value ) || !_channels.Add( value ) || _channels.Count > SBChatLayout.MaxChannels) )
					throw new Exception( child.Site.At + "Use at most 16 unique, non-reserved channel names." );
				if ( field == "prefix" && (!SBChatText.Prefix( value ) || !_prefixes.Add( value )) )
					throw new Exception( child.Site.At + "Use a unique punctuation prefix other than ! or /." );
			}
			else if ( field == "id" || field == "name" || field == "bind" )
			{
				if ( !SuperuserKey.IsValid( value ) ) throw new Exception( child.Site.At + "Expected a lowercase local key." );
			}
			if ( key == "" ) key = index.ToString();
			view.Args.Add( key, value );
			index++;
		}
		for ( var i = 0; i < spec.Keys.Count; i++ )
			if ( spec.Required[i] && !used.Contains( spec.Keys[i] ) ) throw new Exception( node.Site.At + "Missing " + spec.Keys[i] + " for " + kind + "." );
		if ( record )
		{
			var program = _checker.Program;
			var wire = new SBViewWire { Module = program.Id, Spec = view };
			try
			{
				if ( member ) program.Collection.Add( wire );
				else if ( program.Collection is not null ) throw new Exception( "Use one collection per module." );
				else program.Collection = SBRecordSchema.Read( wire );
			}
			catch ( Exception e ) { throw new Exception( node.Site.At + e.Message ); }
		}
		if ( SBPanelRules.Extended( view ) )
		{
			_checker.Program.RequireBuild( SBProgram.Platform );
			if ( kind == "ui.table" )
				foreach ( var item in view.Args.Values )
					if ( item.StartsWith( "settings." ) ) throw new Exception( node.Site.At + "Use literal rows and options for interactive tables." );
			var error = SBPanelRules.Error( new SBViewWire { Spec = view }, _checker.Program );
			if ( error != "" ) throw new Exception( node.Site.At + error );
		}
		if ( kind == "ui.table" && view.Args.ContainsKey( "query" ) )
		{
			var wire = new SBViewWire { Module = _checker.Program.Id, Spec = view };
			var key = wire.Arg( "query", -1, "" );
			if ( !SBParser.IsId( key ) || !_queries.Add( key ) || !_checker.Program.Capabilities.Contains( "events.ui.query" )
				|| _containers.Count == 0 || (_containers[0] != "ui.page" && _containers[0] != "ui.profileTab")
				|| !_pagePermission.StartsWith( wire.Module + "." ) || wire.Arg( "perm", -1, "" ) != _pagePermission )
				throw new Exception( node.Site.At + "Use a unique query key, on(\"ui.query\") and the same local perm: as the enclosing page." );
		}
		if ( kind == "ui.zoneMap" )
		{
			var wire = new SBViewWire { Module = _checker.Program.Id, Spec = view };
			var key = wire.Arg( "key", 0, "" );
			var shape = wire.Arg( "shape", 1, "" );
			if ( !SBParser.IsId( key ) || !_queries.Add( key ) || !_checker.Program.Capabilities.Contains( "events.ui.query" )
				|| _containers.Count == 0 || (_containers[0] != "ui.page" && _containers[0] != "ui.profileTab")
				|| !_pagePermission.StartsWith( wire.Module + "." ) || wire.Arg( "perm", -1, "" ) != _pagePermission )
				throw new Exception( node.Site.At + "Use a unique query key, on(\"ui.query\") and the same local perm: as the enclosing page." );
			if ( shape != "figure" && shape != "radial" && shape != "grid" )
				throw new Exception( node.Site.At + "Use figure, radial or grid for ui.zoneMap." );
			if ( view.Args.ContainsKey( "bind" ) && !SBParser.IsId( view.Args["bind"] ) )
				throw new Exception( node.Site.At + "Bind ui.zoneMap to a local name." );
		}
		if ( picker is not null ) picker.Bind( _checker.Program, node.Site, view.Args );
		if ( kind == "ui.page" || kind == "ui.profileTab" ) _pagePermission = view.Args.ContainsKey( "perm" ) ? view.Args["perm"] : "";
		if ( kind == "ui.readerEditor" && (_containers.Count == 0 || _containers[0] != "ui.page") )
			throw new Exception( node.Site.At + "A reader editor belongs on a settings page." );
		if ( kind == "ui.records" )
		{
			var wire = new SBViewWire { Module = _checker.Program.Id, Spec = view };
			var key = wire.Arg( "key", 0, "" );
			if ( !SBParser.IsId( key ) || !_queries.Add( key ) || wire.Arg( "archive", -1, "" ) == "" && !_checker.Program.Capabilities.Contains( "events.ui.query" )
				|| _containers.Count == 0 || (_containers[0] != "ui.page" && _containers[0] != "ui.profileTab") || !_pagePermission.StartsWith( wire.Module + "." ) || wire.Arg( "perm", -1, "" ) != _pagePermission )
				throw new Exception( node.Site.At + "Use a unique query key, on(\"ui.query\") and the same local perm: as the enclosing page." );
			var archive = wire.Arg( "archive", -1, "" );
			var linked = wire.Arg( "linked", -1, "" );
			if ( linked != "" && archive == "" ) throw new Exception( node.Site.At + "A linked action requires an archive." );
			foreach ( var name in new List<string> { archive, linked } )
			{
				if ( name == "" ) continue;
				var open = Command( node.Site, name );
				if ( open.Perm != _pagePermission || open.Args.Count != 1 || open.Args[0].Type != "string" || open.ObservationAction != "archive.open" )
					throw new Exception( node.Site.At + "Use an archive.open command with one string argument and the page permission." );
			}
			var layout = wire.Arg( "layout", -1, "" );
			var jump = wire.Arg( "jump", -1, "" );
			if ( layout == "feed" || layout == "summary" )
			{
				if ( _containers[0] != "ui.profileTab" || archive != "" || layout == "feed" && wire.Arg( "journal", -1, "" ) == "" )
					throw new Exception( node.Site.At + "Use summary and journal feed layouts in a profile tab." );
			}
			else if ( layout != "" && (layout != "inspector" || archive == "") )
				throw new Exception( node.Site.At + "Expected a valid table layout." );
			if ( jump != "" && layout != "inspector" )
				throw new Exception( node.Site.At + "Select an archive inspector to open indexed events." );
			if ( jump != "" )
			{
				var seek = Command( node.Site, jump );
				if ( seek.Perm != _pagePermission || seek.ObservationAction != "archive.open" || seek.Args.Count != 2
					|| seek.Args[0].Type != "string" || seek.Args[1].Type != "number" )
					throw new Exception( node.Site.At + "Use a local archive.open command taking an id and numeric offset with the page permission." );
			}
			foreach ( var field in new List<string> { "fields", "icons", "groups", "tones", "emptyTab" } )
			{
				var pairs = wire.Arg( field, -1, "" );
				if ( pairs == "" ) continue;
				var entries = pairs.Split( ',' );
				if ( entries.Length > (field == "emptyTab" ? 1 : 8) ) throw new Exception( node.Site.At + "Too many inspector labels." );
				foreach ( var pair in entries )
				{
					var parts = pair.Split( ':' );
					if ( parts.Length != 2 || string.IsNullOrWhiteSpace( parts[0] ) || string.IsNullOrWhiteSpace( parts[1] ) || parts[0].Length > 64 || parts[1].Length > 64 )
						throw new Exception( node.Site.At + "Use short key:value inspector entries." );
					if ( field == "icons" ) Command( node.Site, parts[0] );
				}
			}
			foreach ( var field in new List<string> { "toolbar", "add", "actions", "bulk", "review", "dangerActions", "bannerAction" } )
			{
				var actions = wire.Arg( field, -1, "" );
				if ( actions == "" ) continue;
				var pairs = actions.Split( ',' );
				var rowAction = field == "actions" || field == "dangerActions" || field == "bannerAction";
				if ( pairs.Length > (field == "bulk" || field == "bannerAction" ? 1 : 8) ) throw new Exception( node.Site.At + "Too many table actions." );
				foreach ( var pair in pairs )
				{
					var parts = pair.Split( ':' );
					if ( parts.Length != 2 || string.IsNullOrWhiteSpace( parts[0] ) || parts[0].Length > 40 ) throw new Exception( node.Site.At + "Expected Label:command." );
					if ( layout == "summary" && field == "actions" && parts[1] == "@spectate" ) continue;
					var action = Command( node.Site, parts[1] );
					if ( (field == "bulk" || rowAction || field == "review") && (action.Args.Count == 0 || action.Args[0].Type != "string" && (!rowAction || action.Args[0].Type != "player")) )
						throw new Exception( node.Site.At + "A row action needs a player or string id. Bulk actions take a string." );
				}
			}
		}
		if ( kind == "ui.workbench" )
		{
			if ( _workbench is not null || !_checker.Program.Sidebar || _containers.Count != 1 || _containers[0] != "ui.page"
				|| !_pagePermission.StartsWith( _checker.Program.Id + "." ) || !view.Args.ContainsKey( "perm" ) || view.Args["perm"] != _pagePermission )
				throw new Exception( node.Site.At + "Place one workbench directly inside a sidebar page with the same local perm:." );
			_workbench = surface;
			_workbenchPermission = _pagePermission;
		}
		if ( kind == "ui.layoutEditor" )
		{
			var perm = view.Args["perm"];
			if ( _checker.Program.LayoutPermission != "" || _containers.Count != 1 || _containers[0] != "ui.page"
				|| perm != _pagePermission || !perm.StartsWith( _checker.Program.Id + "." ) )
				throw new Exception( node.Site.At + "Place one editor directly inside a page with the same local perm:." );
			_checker.Program.LayoutPermission = perm;
		}
		if ( kind == "ui.layoutPreset" )
		{
			var preset = view.Args["preset"];
			if ( !SBLayoutBook.ValidName( preset ) || !_layouts.Add( preset.ToLowerInvariant() ) || _layouts.Count > SBLayoutBook.MaxExamples )
				throw new Exception( node.Site.At + "Use up to eight distinct preset names of 1 to 40 characters." );
		}
		if ( kind == "ui.layoutPreset" || kind == "ui.scoreboard" || kind == "ui.markup" )
		{
			try
			{
				var defaults = new Dictionary<string, string>();
				foreach ( var setting in _checker.Program.Settings ) defaults["settings." + setting.Name] = setting.Default;
				var bound = SBViewWire.Bind( view, defaults );
				if ( kind == "ui.markup" )
				{
					var wire = new SBViewWire { Spec = bound };
					var parsed = SBMarkup.Parse( wire.Arg( "html", 0, "" ), wire.Arg( "css", 1, "" ), SBMarkupSchema.Empty() );
					if ( parsed.Error != "" ) throw new Exception( parsed.Error );
				}
				else SBScoreboardLayout.Build( bound ).Encode();
			}
			catch ( Exception error ) { throw new Exception( node.Site.At + error.Message ); }
		}
		if ( list || kind == "ui.assetList" ) BindList( node.Site, view, settingName, catalog, picker );
		if ( kind == "ui.tab" || kind == "ui.contextAction" )
		{
			if ( !SBViewWire.Native( surface ) )
			{
				var parts = surface.Split( '/' );
				if ( kind != "ui.tab" || parts.Length != 2 || !SBParser.IsId( parts[1] ) ) throw new Exception( node.Site.At + "Unsupported extension surface." );
				SBHooks.Import( _checker.Program, parts[0], false, node.Site.At );
				if ( !_checker.Program.SlotImports.Contains( surface ) ) _checker.Program.SlotImports.Add( surface );
			}
			_checker.Capability( kind + ":" + surface );
		}
		if ( kind == "ui.statEditor" )
		{
			var save = Command( node.Site, command );
			var program = _checker.Program;
			SBStatConfig config;
			try { config = SBStatConfig.Read( new SBViewWire { Spec = view, Module = program.Id } ); }
			catch ( Exception error ) { throw new Exception( node.Site.At + error.Message ); }
			if ( program.Stats is not null || !save.WritesStats || save.Gate != "" || save.Perm != config.Perm || save.Args.Count != 4 )
				throw new Exception( node.Site.At + "Bind one stat editor to an ungated local stat command with the same perm:." );
			for ( int i = 0; i < save.Args.Count; i++ )
				if ( save.Args[i].Optional || save.Args[i].Type != (i == 3 ? "number" : "string") )
					throw new Exception( node.Site.At + "Use three required strings and a required number." );
			program.Stats = config;
		}
		if ( kind == "ui.assignments" )
		{
			var save = Command( node.Site, command );
			if ( !_providers.Add( kind ) || !save.WritesStyle || !view.Args.ContainsKey( "perm" ) || view.Args["perm"] != save.Perm || save.Args.Count != 3 )
				throw new Exception( node.Site.At + "Bind one assignment editor to a local style write command with the same perm: and three required strings." );
			foreach ( var arg in save.Args ) if ( arg.Type != "string" || arg.Optional ) throw new Exception( node.Site.At + "Expected three required strings." );
		}
		if ( kind == "ui.html" && (!view.Args.ContainsKey( "format" ) || view.Args["format"] == "html") )
		{
			var source = view.Args.ContainsKey( "content" ) ? view.Args["content"] : view.Args["0"];
			if ( !source.StartsWith( "settings." ) )
			{
				var document = SBHtmlDocument.Read( source );
				if ( document.Error != "" ) throw new Exception( node.Site.At + document.Error );
			}
		}
		if ( kind == "ui.webView" && !_checker.Program.Grants.Contains( "ui.web_view" ) )
			throw new Exception( node.Site.At + "Declare ui.web_view in module permissions before using ui.webView." );
		if ( used.Contains( "command" ) ) Target( node.Site, command, kind, surface );
		if ( provider && !_providers.Add( kind ) ) throw new Exception( node.Site.At + "Only one " + kind + " provider is allowed per module." );
		if ( kind == "ui.end" )
		{
			if ( _containers.Count == 0 ) throw new Exception( node.Site.At + "No container to close." );
			_containers.RemoveAt( _containers.Count - 1 );
			if ( _containers.Count == 0 ) _pagePermission = "";
		}
		else
		{
			if ( !list && !provider && kind != "ui.layoutPreset" && kind != "ui.playerTag" && kind != "ui.stylePreset" && kind != "chat.channel" && kind != "ui.playerBadge" && kind != "ui.playerAction" && kind != "ui.contextAction" ) Nest( node );
			_checker.Capability( kind == "ui.webView" ? "ui.webview" : kind );
		}
		_checker.Program.Ui.Add( view );
	}

	void BindList( SBToken site, SBView view, string name, string catalog, SBPickerSpec picker )
	{
		var args = view.Args;
		var rules = view.Kind == "ui.rule_list";
		var legacy = view.Kind == "ui.assetList";
		if ( rules )
		{
			if ( args.ContainsKey( "autocompleteSource" ) && catalog != "registered_tools" )
				throw new Exception( site.At + "Use registered_tools or omit autocompleteSource." );
			if ( !_ruleIds.Add( args["id"] ) ) throw new Exception( site.At + "Use a unique rule list tab id." );
		}
		else if ( (picker is null || !picker.Custom) && catalog != "models" && catalog != "entities" && catalog != "tools" && catalog != "weapons" && catalog != "inputs" && (legacy || catalog != "prefabs") )
			throw new Exception( site.At + "Unknown asset catalog." );
		SBSetting local = null;
		foreach ( var item in _checker.Program.Settings ) if ( item.Name == name ) local = item;
		if ( local is null || local.Type != "string" || local.ListUI != "" || (local.Catalog != "" && (!legacy || local.Catalog != catalog)) )
			throw new Exception( site.At + "Use a string setting in this module with one list binding." );
		local.Catalog = catalog;
		if ( legacy ) return;
		if ( rules )
		{
			local.ListUI = "rule_list";
			local.Group = "Lists";
			local.Label = args["label"];
			local.Description = args["description"];
			local.Placeholder = args["placeholder"];
			if ( args.ContainsKey( "onAdd" ) ) local.OnAdd = args["onAdd"];
			if ( args.ContainsKey( "onRemove" ) ) local.OnRemove = args["onRemove"];
			if ( args.ContainsKey( "onReset" ) ) local.OnReset = args["onReset"];
		}
		else
		{
			local.ListUI = "asset_picker";
			local.Picker = picker;
			local.Label = args["title"];
			local.AllowManualId = !args.ContainsKey( "allowManualId" ) || args["allowManualId"] == "true";
			if ( args.ContainsKey( "onToggle" ) ) local.OnToggle = args["onToggle"];
			if ( args.ContainsKey( "onClear" ) ) local.OnClear = args["onClear"];
		}
	}

	void Callback( SBToken site, string field, string name )
	{
		var args = Command( site, name ).Args;
		if ( field == "onClear" || field == "onReset" )
		{
			if ( args.Count != 0 ) throw new Exception( site.At + field + " needs a command with no arguments." );
		}
		else if ( args.Count != 1 || args[0].Type != "string" || args[0].Optional )
			throw new Exception( site.At + field + " needs a command with one required string argument." );
	}

	void Nest( SBNode node )
	{
		var kind = node.Name;
		var window = SBViewWire.IsWindow( kind );
		if ( kind == "ui.page" || SBViewWire.Extension( kind ) ) _containers.Clear();
		else if ( window )
		{
			if ( _containers.Count > 0 && (_containers.Count != 1 || _containers[0] != "ui.page") )
				throw new Exception( node.Site.At + "Windows must be top level or direct children of a page." );
		}
		else if ( _containers.Count == 0 ) _containers.Add( "ui.page" );
		if ( !SBViewWire.Container( kind ) ) return;
		if ( _containers.Count >= SBViewWire.MaxDepth ) throw new Exception( node.Site.At + "UI nesting exceeds eight levels." );
		_containers.Add( kind );
	}

	SBHandler Command( SBToken site, string name )
	{
		foreach ( var handler in _checker.Program.Commands ) if ( handler.Name == name ) return handler;
		throw new Exception( site.At + "The command must be declared in this module." );
	}

	void Target( SBToken site, string command, string kind, string surface )
	{
		var handler = Command( site, command );
		var first = handler.Args.Count == 0 ? "" : handler.Args[0].Type;
		if ( kind == "ui.playerAction" && first != "player" ) throw new Exception( site.At + "A player action needs a command whose first argument is a player." );
		var profile = (SBViewWire.Button( kind ) || kind == "ui.callChip") && _containers.Count > 0 && _containers[0] == "ui.profileTab";
		if ( (profile || kind == "ui.contextAction") && first != "string" && !(first == "player" && (profile || surface == "players")) )
			throw new Exception( site.At + "Start the command with a string ID, or a player for player actions." );
	}

	string Value( SBNode node, string key, string expected, string kind = "" )
	{
		var literal = key == "surface" || key == "command" || key == "perm" || key == "url" || key == "prefix" || key == "id" || key == "name" || key == "bind" || key == "catalog";
		if ( literal && (node.Op != "literal" || node.Type != "string" || node.Name.StartsWith( "settings." )) )
			throw new Exception( node.Site.At + key + " requires a literal string." );
		if ( node.Op == "array" && (expected == "list" || expected == "rows" || key == "tabs") )
			return ListValue( node, expected == "rows", expected == "rows" && kind == "ui.table" );
		var type = node.Type;
		var text = node.Name;
		if ( node.Op == "read" && text.StartsWith( "settings." ) ) type = _checker.Setting( node.Site, text );
		else if ( node.Op == "unary" && text == "-" && node.Children[0].Op == "literal" && SBChecker.Number( node.Children[0].Type ) )
		{
			type = node.Children[0].Type;
			text = "-" + node.Children[0].Name;
		}
		else if ( node.Op != "literal" || text.StartsWith( "settings." ) ) throw new Exception( node.Site.At + "Use literals or settings.name in views." );
		if ( expected == "list" || expected == "rows" ) expected = "string";
		if ( !SBChecker.Matches( expected, type ) ) throw new Exception( node.Site.At + key + " requires " + expected + "." );
		return text;
	}

	static string Points( SBNode node )
	{
		if ( node.Children is null || node.Children.Count == 0 || node.Children.Count > 32 ) throw new Exception( node.Site.At + "Use 1–32 chart values." );
		var points = new List<string>();
		foreach ( var child in node.Children )
		{
			if ( child.Op == "literal" && (SBChecker.Number( child.Type ) || child.Type == "string") && !child.Name.Contains( "," ) ) points.Add( child.Name );
			else if ( child.Op == "unary" && child.Name == "-" && child.Children[0].Op == "literal" && SBChecker.Number( child.Children[0].Type ) ) points.Add( "-" + child.Children[0].Name );
			else throw new Exception( child.Site.At + "Use chart numbers or synced field names." );
		}
		return string.Join( ",", points );
	}

	static string ListValue( SBNode node, bool rows, bool allowEmpty = false )
	{
		if ( node.Children.Count == 0 )
		{
			if ( allowEmpty ) return "";
			throw new Exception( node.Site.At + "An empty display list is not allowed." );
		}
		var items = new List<string>();
		foreach ( var child in node.Children )
		{
			if ( rows && child.Op == "array" ) items.Add( ListValue( child, false, false ) );
			else if ( child.Op == "literal" && child.Type == "string" && child.Name != "" && !child.Name.Contains( ";" ) && (rows || !child.Name.Contains( "," )) )
				items.Add( child.Name );
			else throw new Exception( child.Site.At + "Use literal text without list separators." );
		}
		var text = string.Join( rows ? ";" : ",", items );
		if ( text.Length > SBViewWire.MaxText || text.StartsWith( "settings." ) ) throw new Exception( node.Site.At + "Invalid or oversized display list." );
		return text;
	}
}
