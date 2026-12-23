/// <summary>Permission-projected UI shared with Studio. Only spatial collections carry isolated local editor callbacks.</summary>
public sealed class SBViewWire
{
	public const int MaxDepth = 8;
	public const int MaxNodes = 128;
	public const int MaxRoots = 192;
	public const int MaxText = 8192;
	public string Module;
	public string Id;
	public int Index;
	public SBView Spec;
	public List<SBViewWire> Children;
	public List<string> Targets;
	public string Snapshot;
	public string Slot;
	public bool ProfileChild;
	public static bool Extension( string kind ) => kind == "ui.tab" || kind == "ui.profileTab" || kind == "ui.home";
	public static bool Native( string surface ) => surface == "logs" || surface == "ranks" || surface == "bans" || surface == "reports" || surface == "players";
	public string Surface => Kind == "ui.profileTab" ? "profile" : Kind == "ui.home" ? "home" : Arg( "surface", 0, "" );
	public string Label => Arg( "label", Kind == "ui.contextAction" ? 1 : 0, Command );

	public string Kind => Spec.Kind;
	public static bool IsWindow( string kind ) => kind == "ui.window" || kind == "ui.overlay" || kind == "ui.drawer" || kind == "ui.modal";
	public bool Window => IsWindow( Kind );
	public bool Page => Kind == "ui.page" || Window;
	public string WindowKey => Window && Kind != "ui.modal" ? Arg( "id", 0, Id ) : Id;
	public string Command { get; private set; } = "";

	public static bool Confirm( string kind ) => kind == "ui.holdButton" || kind == "ui.slideCommit" || kind == "ui.fuseButton";
	public static bool Button( string kind ) => kind == "ui.button" || kind == "ui.confirm" || Confirm( kind );
	public static bool Choices( string kind ) => kind == "ui.glideSelect" || kind == "ui.rubberSegment" || kind == "ui.jellyRadio" || kind == "ui.animatedList";
	public static bool Numeric( string kind ) => kind == "ui.scrubField" || kind == "ui.cometDial" || kind == "ui.wakeSlider";
	public static bool Field( string kind ) => Choices( kind ) || Numeric( kind ) || kind == "ui.pulseHeart" || kind == "ui.bellToggle"
		|| kind == "ui.codeSlots" || kind == "ui.peekRating" || kind == "ui.mentionDeck" || kind == "ui.squishSwitch";

	/// <summary>An external addon's own command, by its full name: its names don't start with the addon's ID like an sBreen module's.</summary>
	public void UseCommand( string command )
	{
		Command = command;
		Spec.Args["external"] = command;
	}

	void BindCommand()
	{
		if ( Kind == "ui.playerAction" && Spec.Args.ContainsKey( "external" ) ) { Command = Spec.Args["external"]; return; }
		if ( Kind == "ui.assignments" ) { Command = Module + "." + Arg( "command", 0, "" ); return; }
		if ( Kind == "ui.statEditor" ) { Command = Module + "." + Arg( "command", 1, "" ); return; }
		if ( Kind == "ui.window" || (Kind != "ui.playerAction" && Kind != "ui.contextAction" && !Button( Kind ) && Kind != "ui.callChip" && !Window) ) return;
		var local = Arg( "command", Kind == "ui.callChip" ? -1 : Kind == "ui.overlay" || Kind == "ui.drawer" ? 5 : Kind == "ui.contextAction" ? 2 : 1, "" );
		if ( local != "" ) Command = Module + "." + local;
	}
	public string Title => Arg( "title", (Window && Kind != "ui.modal") || Kind == "ui.tab" ? 1 : 0, Module );

	public string Arg( string name, int position, string fallback )
	{
		if ( Spec.Args.ContainsKey( name ) ) return Spec.Args[name];
		if ( position < 0 ) return fallback;
		var key = position.ToString();
		return Spec.Args.ContainsKey( key ) ? Spec.Args[key] : fallback;
	}

	public float Number( string name, int position, float fallback, float low, float high )
	{
		var text = Arg( name, position, "" );
		return SuperuserArgumentParser.IsNumber( text ) ? Math.Clamp( (float)SuperuserArgumentParser.ReadNumber( text ), low, high ) : fallback;
	}

	public static bool Container( string kind )
	{
		return Extension( kind ) || kind == "ui.page" || IsWindow( kind ) || kind == "ui.card" || kind == "ui.collection"
			|| kind == "ui.accordion" || kind == "ui.when"
			|| kind == "ui.scroll" || kind == "ui.tabs" || kind == "ui.dock" || kind == "ui.pillNav" || kind == "ui.stack" || kind == "ui.row" || kind == "ui.grid" || kind == "ui.splitPane";
	}

	public static bool ListSetting( string kind ) => kind == "ui.rule_list" || kind == "ui.asset_picker";

	/// <summary>A panel class of an external addon. Only the host writes this kind: the sBreen compiler has no such view.</summary>
	public const string External = "ui.external";

	static bool Known( string kind )
	{
		return kind == External || Container( kind ) || SBPanelRules.Known( kind ) || kind == "ui.variant" || kind == "ui.attribute" || kind == "ui.assignments" || kind == "ui.statEditor"
			|| kind == "ui.layoutEditor" || kind == "ui.readerEditor" || kind == "ui.workbench" || kind == "ui.markup" || kind == "ui.records" || kind == "ui.zoneMap" || kind == "ui.settings" || kind == "ui.settingsSave"
			|| kind == "ui.slot" || kind == "ui.contextAction" || kind == "ui.playerBadge" || kind == "ui.playerAction" || kind == "ui.stat" || kind == "ui.table"
			|| kind == "ui.callout" || kind == "ui.divider" || kind == "ui.badge" || kind == "ui.button" || kind == "ui.input"
			|| kind == "ui.toggle" || kind == "ui.select" || kind == "ui.colorPicker" || kind == "ui.copyChip" || kind == "ui.richText"
			|| Field( kind ) || Confirm( kind ) || kind == "ui.latticeLoader" || kind == "ui.statusMark" || kind == "ui.callChip" || kind == "ui.keyReveal"
			|| kind == "ui.richTextEditor" || kind == "ui.html" || kind == "ui.domainStatus" || kind == "ui.webView" || kind == "ui.assetList" || ListSetting( kind );
	}

	// Settings are resolved only from this module's declared display bindings. Never rewrite permissions or callbacks.
	public static SBView Bind( SBView source, Dictionary<string, string> settings )
	{
		var view = new SBView();
		view.Kind = source.Kind;
		foreach ( var key in source.Args.Keys )
		{
			var value = source.Args[key];
			if ( value.StartsWith( "settings." ) && !ListSetting( source.Kind ) && settings.ContainsKey( value ) && key != "perm" && key != "command" && key != "onClick"
				&& key != "bind" && key != "name" && key != "id" && key != "url" )
			{
				// Preserve only these display references so staged edits need not be sent to the host for preview.
				if ( source.Kind == "ui.html" && (key == "0" || key == "content" || key == "format") )
					view.Args[key == "format" ? "draftFormat" : "draftContent"] = value.Substring( 9 );
				value = settings[value];
			}
			view.Args[key] = value.Length <= MaxText ? value : value.Substring( 0, MaxText );
		}
		return view;
	}

	public static List<SBViewWire> Tree( SBProgram program, Dictionary<string, string> settings, bool preview = false )
	{
		var roots = new List<SBViewWire>();
		var stack = new List<SBViewWire>();
		SBViewWire implicitPage = null;
		var pages = 0;
		for ( int i = 0; i < program.Ui.Count && i < MaxNodes; i++ )
		{
			var spec = program.Ui[i];
			if ( spec.Kind == "ui.end" )
			{
				if ( stack.Count > 0 ) stack.RemoveAt( stack.Count - 1 );
				continue;
			}
			if ( !Known( spec.Kind ) ) continue;
			// Only explicit containers opt into a second editor outside Settings.
			if ( ListSetting( spec.Kind ) && (stack.Count == 0 || (stack.Count == 1 && stack[0] == implicitPage)) ) continue;
			var node = new SBViewWire();
			node.Module = program.Id;
			node.Id = "sb." + program.Id + ".v" + i;
			node.Spec = Bind( spec, settings );
			if ( node.Kind == "ui.collection" && program.EditorSource != "" ) node.Spec.Args["editor"] = program.EditorSource;
			node.BindCommand();
			if ( node.Kind == "ui.page" || Extension( node.Kind ) ) stack.Clear();
			if ( node.Kind == "ui.slot" ) node.Slot = program.Id + "@" + program.Version + "/" + node.Arg( "name", 0, "" );
			if ( node.Kind == "ui.playerBadge" || node.Kind == "ui.playerAction" || node.Kind == "ui.contextAction" )
			{
				roots.Add( node );
				continue;
			}
			if ( stack.Count == 0 && !node.Page && !Extension( node.Kind ) )
			{
				implicitPage = new SBViewWire();
				implicitPage.Module = program.Id;
				implicitPage.Id = "sb." + program.Id + ".vp" + pages++;
				implicitPage.Spec = new SBView();
				implicitPage.Spec.Kind = "ui.page";
				implicitPage.Spec.Args["title"] = program.Title;
				implicitPage.Children = new List<SBViewWire>();
				if ( program.Sidebar || preview ) roots.Add( implicitPage );
				stack.Add( implicitPage );
			}
			if ( stack.Count == 0 )
			{
				// A preceding badge, action or control must not change the rail destination during hot reload.
				if ( node.Page ) node.Id = "sb." + program.Id + ".vp" + pages++;
				if ( !node.Page || program.Sidebar || preview ) roots.Add( node );
			}
			else
			{
				node.ProfileChild = stack[0].Kind == "ui.profileTab";
				var group = stack[stack.Count - 1].Children;
				node.Index = group.Count;
				group.Add( node );
			}
			if ( !Container( node.Kind ) ) continue;
			if ( stack.Count >= MaxDepth ) return new List<SBViewWire>();
			node.Children = new List<SBViewWire>();
			stack.Add( node );
		}
		return roots;
	}

	// The DOM cannot enumerate object keys in Breen. Arguments travel as alternating key/value strings.
	public static SBViewWire Read( JsonObject json, string module, int depth )
	{
		if ( depth > MaxDepth + 1 || json["args"] is not JsonArray args || args.Count > 50 || args.Count % 2 != 0 ) return null;
		var node = new SBViewWire();
		node.Module = module;
		node.Id = SuperuserJson.Text( json, "id", 128, "view" );
		if ( !SuperuserKey.IsValid( module ) || !node.Id.StartsWith( "sb." + module + ".v" ) || !SuperuserKey.IsValid( node.Id ) ) return null;
		node.Index = (int)SuperuserJson.Long( json, "index", "view" );
		node.Spec = new SBView();
		node.Spec.Kind = SuperuserJson.Text( json, "kind", 32, "view" );
		if ( !Known( node.Kind ) || depth == 0 && (node.Kind == "ui.variant" || node.Kind == "ui.attribute") ) return null;
		var pairs = SuperuserJson.Texts( json, "args", 50, MaxText, "view" );
		for ( int i = 0; i < pairs.Count; i += 2 ) node.Spec.Args[pairs[i]] = pairs[i + 1];
		if ( node.Kind == "ui.webView" && SBWebPolicy.Host( node.Arg( "url", 0, "" ) ) == "" ) return null;
		if ( node.Kind == "ui.workbench" && (depth != 1 || !SBParser.IsId( node.Surface ) || !node.Arg( "perm", -1, "" ).StartsWith( module + "." )) ) return null;
		if ( SBPanelRules.Extended( node.Spec ) && SBPanelRules.Error( node, null ) != "" ) return null;
		node.BindCommand();
		if ( node.Kind == "ui.slot" ) node.Slot = SuperuserJson.Text( json, "slot", 166, "view" );
		if ( node.Kind == "ui.playerAction" || json.ContainsKey( "targets" ) ) node.Targets = SuperuserJson.Texts( json, "targets", SuperuserArgumentParser.MaximumOnlinePlayers, 20, "view" );
		if ( Container( node.Kind ) )
		{
			var children = SuperuserJson.Array( json, "children", MaxNodes, "view" );
			node.Children = new List<SBViewWire>();
			var workbench = false;
			for ( int i = 0; i < children.Count; i++ )
			{
				var child = Read( SuperuserJson.Item( children, i, "view" ), module, depth + 1 );
				if ( child is null || (node.Kind == "ui.collection") != (child.Kind == "ui.variant" || child.Kind == "ui.attribute") ) return null;
				if ( child.Kind == "ui.workbench" )
				{
					if ( workbench || node.Kind != "ui.page" || child.Arg( "perm", -1, "" ) != node.Arg( "perm", -1, "" ) ) return null;
					workbench = true;
				}
				node.Children.Add( child );
			}
		}
		if ( depth == 0 ) node.Snapshot = json.ToJsonString();
		return node;
	}
}
