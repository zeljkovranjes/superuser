/// <summary>Only approved display nodes cross the staff menu's existing, per-recipient subscription. Never source, VM state or callbacks.</summary>
public sealed class SBWiring
{
	List<SBViewWire> _roots = new List<SBViewWire>();
	int _revision = -1;
	int _settings = -1;

	public static void Refresh( SuperuserHostState state )
	{
		state.Menu.Bump( "sbreen" );
	}

	// The immutable declaration tree is shared. Never cache an actor's grants, targets or JSON on this tree.
	void Prepare( SuperuserHostState state )
	{
		var revision = state.Menu.Version( "sbreen" );
		if ( _revision == revision && _settings == state.Settings.Version ) return;
		_roots.Clear();
		foreach ( var module in state.Modules.Scripts.Active )
		{
			var program = module.Program;
			if ( module.Failed || program.Ui.Count == 0 ) continue;
			var settings = new Dictionary<string, string>();
			foreach ( var setting in program.Settings )
			{
				var key = program.Id + "." + setting.Name;
				var definition = state.Settings.Registry.Definition( key );
				if ( definition is not null && definition.Module == program.Id )
					settings["settings." + setting.Name] = state.Settings.Registry.Value( key );
			}
			var views = SBViewWire.Tree( program, settings );
			// Each tree holds its own copy of the arguments, so the module's declared range stays as written.
			foreach ( var view in views )
				if ( view.Kind == "ui.tab" && view.Surface.Contains( '/' ) ) view.Spec.Args[view.Spec.Args.ContainsKey( "surface" ) ? "surface" : "0"] = Slot( state, view.Surface );
			_roots.AddRange( views );
		}
		_roots.AddRange( state.Modules.Addons.Views.Rows() );
		_revision = revision;
		_settings = state.Settings.Version;
	}

	// A tab may accept a range of provider releases. The menu knows only the slot of the release that runs.
	static string Slot( SuperuserHostState state, string surface )
	{
		var parts = surface.Split( '/' );
		foreach ( var module in state.Modules.Scripts.Active )
			if ( !module.Failed && SBHooks.Names( parts[0], module.Program ) ) return module.Program.Id + "@" + module.Program.Version + "/" + parts[1];
		return surface;
	}

	public JsonArray Views( SuperuserHostState state, string actor )
	{
		Prepare( state );
		var rows = new JsonArray();
		var remaining = SuperuserMenuHost.MaximumMessage - 128;
		// Dependency order puts a provider before its extensions. A hidden or oversized provider exports nothing.
		var slots = new HashSet<string>();
		foreach ( var node in _roots )
		{
			if ( (SBViewWire.Extension( node.Kind ) || node.Kind == "ui.contextAction") && !Visible( state, actor, node.Surface, slots ) ) continue;
			var row = Project( state, actor, node );
			if ( row is null ) continue;
			row["module"] = JsonValue.Create( node.Module );
			// Snapshot equality is per projected page; a global menu revision would reset unrelated drafts.
			// Count actual JSON escaping, including non-ASCII. Never split a widget tree or starve native menu updates.
			var size = row.ToJsonString().Length + 1;
			if ( size > remaining || rows.Count >= SBViewWire.MaxRoots )
			{
				state.Menu.Warned( "Some sBreen views exceed the menu's display limit. Reduce the number of views or their text." );
				if ( rows.Count >= SBViewWire.MaxRoots ) break;
				continue;
			}
			rows.Add( row );
			if ( row["children"] is JsonArray children )
				foreach ( var child in children ) if ( child is JsonObject item && item["slot"] is not null ) slots.Add( item["slot"].GetValue<string>() );
			remaining -= size;
		}
		return rows;
	}

	static bool Visible( SuperuserHostState state, string actor, string surface, HashSet<string> slots )
	{
		if ( surface == "profile" || surface == "players" ) return state.SeesPlayers( actor );
		if ( surface == "reports" ) return state.Has( actor, SuperuserPermissions.ReportsRead );
		if ( surface == "logs" ) return state.Has( actor, SuperuserPermissions.AuditRead ) || state.Has( actor, SuperuserPermissions.ResultsOwn );
		if ( surface == "ranks" ) return state.Has( actor, SuperuserPermissions.RanksManage ) || state.Has( actor, SuperuserPermissions.PermissionsExplain );
		if ( surface == "bans" ) return SuperuserMenuLists.SeesBans( state, actor ) || SuperuserMenuLists.SeesGags( state, actor );
		if ( surface == "home" ) return state.IsStaff( actor );
		return slots.Contains( surface );
	}

	// Called only for otherwise unclaimed shortcuts. Never reroute arguments or shadow another command.
	public static string ReaderAlias( SuperuserHostState state, string line )
	{
		if ( line is null || line.Length < 2 || line.Length > 25 || line[0] != '!' && line[0] != '/' ) return "";
		var alias = line.Substring( 1 ).ToLowerInvariant();
		if ( !SBParser.IsId( alias ) || alias[0] < 'a' || alias[0] > 'z' ) return "";
		var found = "";
		foreach ( var script in state.Modules.Scripts.Active )
		{
			if ( !script.Program.Capabilities.Contains( "pages.show" ) || !script.Enabled( "" ) ) continue;
			foreach ( var handler in script.Program.Commands )
			{
				if ( handler.Args.Count != 0 ) continue;
				var key = script.Program.Id + ".alias_" + handler.Name;
				if ( state.Settings.Registry.Definition( key )?.Kind != "text" || state.Settings.Registry.Value( key ) != alias || !ReaderOnly( handler.Body ) ) continue;
				if ( found != "" ) return "";
				found = handler.QualifiedName;
			}
		}
		return found;
	}

	// Only local, parameterless, self-display commands can bypass the ordinary confirmation form.
	static bool ReaderOnly( List<SBNode> nodes )
	{
		if ( nodes is null ) return true;
		foreach ( var n in nodes )
		{
			if ( (n.Op == "host" || n.Op == "call") && n.Library == 0 && !n.Name.StartsWith( "settings." ) && !n.Name.StartsWith( "pages." )
				&& n.Name != "text.slice" && n.Name != "text.length" && n.Name != "text.contains"
				&& n.Name != "ui.web_view" && n.Name != "ui.html_view" && n.Name != "command.reject" ) return false;
			if ( !ReaderOnly( n.Children ) || !ReaderOnly( n.Body ) || !ReaderOnly( n.Otherwise ) ) return false;
		}
		return true;
	}

	static JsonObject Project( SuperuserHostState state, string actor, SBViewWire node )
	{
		var permission = node.Arg( "perm", -1, "" );
		if ( permission != "" && !state.Has( actor, permission ) ) return null;
		var player = node.Kind == "ui.playerAction";
		if ( (player || node.Kind == "ui.playerBadge") && !state.SeesPlayers( actor ) ) return null;
		var json = new JsonObject();
		if ( node.Kind == "ui.slot" ) json["slot"] = JsonValue.Create( node.Slot );
		if ( player || node.Kind == "ui.assignments" || node.Kind == "ui.statEditor" || node.Kind == "ui.contextAction" || SBViewWire.Button( node.Kind ) || ((node.Window || node.Kind == "ui.callChip") && node.Command != "") )
		{
			var name = node.Command;
			var command = state.Dispatcher.Find( name );
			if ( command is null || command.Name != name || state.Dispatcher.OwnerOf( name ) != node.Module ) return null;
			if ( (node.Kind == "ui.assignments" || node.Kind == "ui.statEditor") && command.Disabled ) return null;
			if ( node.Kind == "ui.statEditor" && !state.IsStaff( actor ) ) return null;
			var key = command.PermissionFor( state.Resolver, actor );
			if ( !state.Dispatcher.IsOpen( name ) && !state.Has( actor, key ) ) return null;
			if ( node.ProfileChild || node.Kind == "ui.contextAction" )
			{
				var parameters = command.Arguments;
				if ( parameters.Count == 0 ) return null;
				player = parameters[0].Kind == SuperuserArgumentKind.Player;
			}
			if ( player )
			{
				var args = command.Arguments;
				if ( args.Count == 0 || args[0].Kind != SuperuserArgumentKind.Player ) return null;
				var punitive = args[0].TargetPolicy == SuperuserTargetPolicy.PunitiveOnlinePlayer || args[0].TargetPolicy == SuperuserTargetPolicy.PunitiveAnyPlayer;
				var targets = new JsonArray();
				foreach ( var connection in state.Players() )
				{
					if ( targets.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) break;
					var id = SuperuserHostState.PlayerId( connection );
					if ( id is null || SuperuserMenuPlayerLists.Hidden( state, actor, id ) ) continue;
					if ( punitive && !state.Resolver.MayAct( actor, key, id ).IsAllowed ) continue;
					targets.Add( JsonValue.Create( id ) );
				}
				if ( targets.Count == 0 ) return null;
				json["targets"] = targets;
			}
		}
		json["kind"] = JsonValue.Create( node.Kind );
		json["id"] = JsonValue.Create( node.Id );
		json["index"] = JsonValue.Create( node.Index );
		var values = new JsonArray();
		foreach ( var key in node.Spec.Args.Keys )
		{
			var value = node.Spec.Args[key];
			if ( node.Kind == "ui.table" && (key == "actions" || key == "bulk") )
			{
				value = SBPanelRules.VisibleActions( state.Dispatcher, state.Resolver, actor, node.Module, value );
				if ( value == "" ) continue;
			}
			values.Add( JsonValue.Create( key ) );
			values.Add( JsonValue.Create( value ) );
		}
		if ( node.Kind == "ui.webView" )
		{
			values.Add( JsonValue.Create( "trusted" ) );
			values.Add( JsonValue.Create( SBTrustedList.Trusted( node.Arg( "url", 0, "" ), SBTrustedDomains.Read( state ) ) ? "true" : "false" ) );
		}
		if ( node.Kind == "ui.domainStatus" )
		{
			var url = state.Settings.Registry.Value( node.Module + "." + node.Arg( "name", 0, "" ) );
			values.Add( JsonValue.Create( "url" ) ); values.Add( JsonValue.Create( url ) );
			values.Add( JsonValue.Create( "trusted" ) ); values.Add( JsonValue.Create( SBPageBundle.Allowed( url, SBTrustedDomains.Read( state ) ) ? "true" : "false" ) );
			values.Add( JsonValue.Create( "manage" ) ); values.Add( JsonValue.Create( SBTrustedList.CanManage( state.Resolver, actor ) ? "true" : "false" ) );
		}
		if ( node.Kind == "ui.button" )
		{
			foreach ( var module in state.Modules.Scripts.Active )
			{
				if ( module.Program.Id != node.Module || !module.Program.Capabilities.Contains( "pages.show" ) ) continue;
				foreach ( var handler in module.Program.Commands )
				{
					if ( handler.QualifiedName != node.Command || handler.Args.Count != 0 || !ReaderOnly( handler.Body ) ) continue;
					values.Add( JsonValue.Create( "quickPage" ) ); values.Add( JsonValue.Create( "true" ) );
				}
			}
		}
		json["args"] = values;
		if ( node.Children is not null )
		{
			var children = new JsonArray();
			foreach ( var child in node.Children )
			{
				var item = Project( state, actor, child );
				if ( item is not null ) children.Add( item );
			}
			json["children"] = children;
		}
		return json;
	}
}
