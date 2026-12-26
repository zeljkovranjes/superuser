/// <summary>Subscriptions accept maintenance releases, not new authority or changes to caller checks.</summary>
public static class SBUpdates
{
	// The offline release tests enumerate the actual program fields. Every addition needs a review rule.
	// Title, author, description and changelog are display text, never executable identity.
	public const string ReviewedFields = "Id Title Version MinSuperuser Data Gui GuiSource GameEntries Addons RequiredAddons NeedsAppearance Description Changelog Author Requires Game Exports Labels LabelImports PlayerTag Slots SlotImports Hooks Imports Promises Needs Enabled Sidebar Settings Commands Events Pickers Capabilities Grants Permissions PermissionRanks DiagnosticsPermission LayoutPermission Collection Stats EditorSource PreviewSource Ui";

	// Only adopt an exact legacy name in the same storage namespace; never a page from a newer release.
	public static string LegacyFile( List<string> names, string prefix, string suffix, string version )
	{
		var best = "";
		var result = "";
		foreach ( var name in names )
		{
			if ( !name.StartsWith( prefix ) || !name.EndsWith( suffix ) || name.Length <= prefix.Length + suffix.Length ) continue;
			var part = name.Substring( prefix.Length, name.Length - prefix.Length - suffix.Length );
			if ( part.Contains( '.' ) ) continue;
			var candidate = part.Replace( '_', '.' );
			if ( candidate != version && !SBRegistryWire.Newer( version, candidate ) ) continue;
			if ( result != "" && !SBRegistryWire.Newer( candidate, best ) ) continue;
			best = candidate;
			result = name;
		}
		return result;
	}

	// 0.1.16 rewrites the manifest without the legacy flag, and blanks version/floor
	// for a release it couldn't compile. Restore only omissions from the pinned file.
	public static void Restore( JsonObject row, JsonObject file, SBProgram program, string digest )
	{
		var registry = row["registry"].GetValue<bool>();
		// Replacing a local copy with the same source rewrites its file as a release. The older local
		// row must still load if that switch fails; the hash proves the source is the same.
		if ( file["id"]?.ToString() != program.Id || row["id"]?.ToString() != program.Id || registry && !file["registry"].GetValue<bool>()
			|| file["hash"]?.ToString() != digest || row["hash"]?.ToString() != digest || !SBRegistryWire.Digest( digest ) ) throw new Exception( "Unexpected installed release." );
		// A release file can carry the registry's number. A local row keeps the one in its source.
		var version = !registry && file["registry"].GetValue<bool>() ? program.Version : SuperuserJson.Text( file, "version", 20, "sBreen" );
		var index = SuperuserJson.Text( row, "version", 20, "sBreen" );
		if ( !SBRegistryWire.Version( version ) || index != "" && index != version ) throw new Exception( "Unexpected installed version." );
		if ( registry )
		{
			var floor = SuperuserJson.Text( file, "releaseBuild", 20, "sBreen" );
			var build = row["releaseBuild"]?.ToString() ?? "";
			if ( !SBRegistryWire.Version( floor ) || build != "" && build != floor ) throw new Exception( "Unexpected runtime requirement." );
			var marker = row["legacy"] ?? file["legacy"];
			var legacy = marker is null ? program.Version != version : marker.GetValue<bool>();
			if ( file["legacy"] is not null && file["legacy"].GetValue<bool>() != legacy ) throw new Exception( "Unexpected legacy release." );
			if ( row["legacy"] is null ) row["legacy"] = JsonValue.Create( legacy );
			if ( build == "" ) row["releaseBuild"] = JsonValue.Create( floor );
		}
		if ( index == "" ) row["version"] = JsonValue.Create( version );
	}

	// Legacy is a property of a specific immutable registry tuple, never a flag supplied by Studio.
	public static void Pin( SBProgram program, string id, string version, string hash, string actual, string floor, string build, bool legacy )
	{
		if ( !SBRegistryWire.Digest( hash ) || hash != actual || program.Id != id || !SBRegistryWire.Version( version )
			|| program.Version != version && !legacy ) throw new Exception( "Module ID, version or hash does not match the approved release." );
		if ( !SBRegistryWire.Version( floor ) || SBRegistryWire.Newer( program.MinSuperuser, floor ) && !legacy )
			throw new Exception( "Incorrect Superuser version requirement." );
		var minimum = SBRegistryWire.Newer( program.MinSuperuser, floor ) ? program.MinSuperuser : floor;
		if ( SBRegistryWire.Newer( minimum, build ) ) throw new Exception( "This release needs Superuser " + minimum + " or later." );
		program.Version = version;
	}
	public static string Audience( SBProgram previous, SBProgram next )
	{
		var changes = new List<string>();
		Visibility( changes, "player", previous, next.Data.Player );
		Visibility( changes, "server", previous, next.Data.Server );
		return changes.Count == 0 ? "" : "Shares saved data: " + string.Join( ", ", changes );
	}

	static void Visibility( List<string> changes, string scope, SBProgram previous, Dictionary<string, SBDataField> fields )
	{
		foreach ( var field in fields.Values )
		{
			if ( string.IsNullOrEmpty( field.Audience ) || field.Audience == "none" ) continue;
			var before = previous?.Data.Field( scope, field.Name );
			if ( before is not null && before.Audience == field.Audience && before.Kind == field.Kind ) continue;
			changes.Add( scope + "." + field.Name + " with " + field.Audience );
		}
	}
	static bool SameMap( Dictionary<string, string> a, Dictionary<string, string> b )
	{
		if ( a.Count != b.Count ) return false;
		foreach ( var key in a.Keys ) if ( !b.ContainsKey( key ) || a[key] != b[key] ) return false;
		return true;
	}

	static bool SameFields( Dictionary<string, SBDataField> a, Dictionary<string, SBDataField> b )
	{
		if ( a.Count != b.Count ) return false;
		foreach ( var key in a.Keys )
		{
			if ( !b.ContainsKey( key ) ) return false;
			var x = a[key];
			var y = b[key];
			if ( x.Kind != y.Kind || x.Audience != y.Audience || x.Indexed != y.Indexed || x.Name != y.Name || x.Initial().Text != y.Initial().Text ) return false;
		}
		return true;
	}

	static bool SameData( SBDataSchema a, SBDataSchema b )
	{
		if ( !SameFields( a.Player, b.Player ) || !SameFields( a.Server, b.Server ) || a.Tables.Count != b.Tables.Count ) return false;
		foreach ( var key in a.Tables.Keys ) if ( !b.Tables.ContainsKey( key ) || !SameFields( a.Tables[key], b.Tables[key] ) ) return false;
		return true;
	}

	static bool SameGui( SBGuiDefinition a, SBGuiDefinition b )
	{
		if ( !a.Replaces.SetEquals( b.Replaces ) || !a.Images.SequenceEqual( b.Images ) || a.Styles.Count != b.Styles.Count || a.Surfaces.Count != b.Surfaces.Count ) return false;
		if ( a.Stock != b.Stock || a.Mixed != b.Mixed || !SameMap( a.Targets, b.Targets ) ) return false;
		foreach ( var key in a.Styles.Keys ) if ( !b.Styles.ContainsKey( key ) || !SameMap( a.Styles[key], b.Styles[key] ) ) return false;
		foreach ( var key in a.Surfaces.Keys )
		{
			if ( !b.Surfaces.ContainsKey( key ) ) return false;
			var x = a.Surfaces[key];
			var y = b.Surfaces[key];
			if ( x.Id != y.Id || x.Layer != y.Layer || x.Key != y.Key || x.Perm != y.Perm || x.Anchor != y.Anchor
				|| x.X != y.X || x.Y != y.Y || x.Width != y.Width || x.Height != y.Height || x.Fps != y.Fps
				|| x.Order != y.Order || x.Bit != y.Bit || x.Cursor != y.Cursor ) return false;
		}
		return true;
	}

	static bool SameStats( SBStatConfig a, SBStatConfig b )
	{
		if ( a is null || b is null ) return a is null && b is null;
		return a.Catalog == b.Catalog && a.Command == b.Command && a.Perm == b.Perm && a.Noun == b.Noun && a.Give == b.Give
			&& a.MinPercent == b.MinPercent && a.MaxPercent == b.MaxPercent && a.Profiles.SequenceEqual( b.Profiles )
			&& SameMap( a.Groups, b.Groups ) && SameMap( a.Metrics, b.Metrics ) && SameMap( a.Bulk, b.Bulk );
	}

	static bool SameCollection( SBRecordSchema a, SBRecordSchema b )
	{
		if ( a is null || b is null ) return a is null && b is null;
		if ( a.Id != b.Id || a.Singular != b.Singular || a.Parts != b.Parts || a.Perm != b.Perm || a.Scope != b.Scope || a.Spatial != b.Spatial
			|| a.EditorSource != b.EditorSource || a.Templates != b.Templates || a.RegisteredTools != b.RegisteredTools || a.Variants.Count != b.Variants.Count ) return false;
		for ( int i = 0; i < a.Variants.Count; i++ )
		{
			var x = a.Variants[i];
			var y = b.Variants[i];
			if ( x.Id != y.Id || x.Title != y.Title || x.Category != y.Category || x.Trigger != y.Trigger || x.Icon != y.Icon
				|| x.Description != y.Description || x.Repeatable != y.Repeatable || x.Quick != y.Quick || x.Fields.Count != y.Fields.Count ) return false;
			for ( int j = 0; j < x.Fields.Count; j++ )
			{
				var f = x.Fields[j];
				var g = y.Fields[j];
				if ( f.Id != g.Id || f.Label != g.Label || f.Kind != g.Kind || f.Initial != g.Initial || f.Options != g.Options || f.Min != g.Min || f.Max != g.Max ) return false;
			}
		}
		return true;
	}

	static string PlatformChanges( SBProgram a, SBProgram b )
	{
		if ( a.MinSuperuser != b.MinSuperuser ) return "Superuser requirement changed.";
		if ( !SameData( a.Data, b.Data ) ) return "Review saved fields and who can see them.";
		if ( a.GuiSource != b.GuiSource || !SameGui( a.Gui, b.Gui ) ) return "Review client panels and input.";
		if ( a.GameEntries.Count != b.GameEntries.Count || a.PlayerTag != b.PlayerTag ) return "Review game menus, keys and tags.";
		for ( int i = 0; i < a.GameEntries.Count; i++ )
		{
			var x = a.GameEntries[i];
			var y = b.GameEntries[i];
			if ( x.Kind != y.Kind || x.Label != y.Label || x.Group != y.Group || x.Id != y.Id || x.Icon != y.Icon || x.Perm != y.Perm
				|| x.Command?.Name != y.Command?.Name ) return "Review game menus, keys and tags.";
		}
		if ( !a.Promises.SequenceEqual( b.Promises ) || !a.Exports.SequenceEqual( b.Exports ) || !a.Labels.SequenceEqual( b.Labels )
			|| !a.Slots.SequenceEqual( b.Slots ) ) return "Module exports changed.";
		if ( a.Needs.Count != b.Needs.Count || !SameMap( a.Imports, b.Imports ) || !a.LabelImports.SequenceEqual( b.LabelImports )
			|| !a.SlotImports.SequenceEqual( b.SlotImports ) || !a.Hooks.SequenceEqual( b.Hooks ) ) return "Module dependencies changed.";
		foreach ( var key in a.Needs.Keys ) if ( !b.Needs.ContainsKey( key ) || !a.Needs[key].SequenceEqual( b.Needs[key] ) ) return "Module imports changed.";
		if ( a.Sidebar != b.Sidebar || a.EditorSource != b.EditorSource || a.PreviewSource != b.PreviewSource ) return "Module interface changed.";
		if ( !SameCollection( a.Collection, b.Collection ) || !SameStats( a.Stats, b.Stats ) ) return "Records or stats changed.";
		if ( a.NeedsAppearance != b.NeedsAppearance || a.Addons.Count != b.Addons.Count ) return "Addon dependencies changed.";
		if ( a.Commands.Count != b.Commands.Count || a.Pickers.Count != b.Pickers.Count || a.Settings.Count != b.Settings.Count ) return "Commands or settings changed.";
		if ( a.Grants.Count != b.Grants.Count || a.Capabilities.Count != b.Capabilities.Count || a.Permissions.Count != b.Permissions.Count ) return "Module access changed.";
		return "";
	}

	public static string Review( SBProgram current, SBProgram next )
	{
		if ( next.Id != current.Id || !SBRegistryWire.Newer( next.Version, current.Version ) ) return "Not a newer release of this module.";
		var change = PlatformChanges( current, next );
		if ( change != "" ) return change;
		foreach ( var grant in next.Grants ) if ( !current.Grants.Contains( grant ) ) return "New manifest permission: " + grant;
		foreach ( var cap in next.Capabilities ) if ( !current.Capabilities.Contains( cap ) ) return "New capability: " + cap;
		foreach ( var perm in next.Permissions ) if ( !current.Permissions.Contains( perm ) ) return "New permission: " + perm;
		if ( next.DiagnosticsPermission != current.DiagnosticsPermission ) return "Review diagnostics access.";
		if ( next.LayoutPermission != current.LayoutPermission ) return "Review layout access.";
		if ( current.PermissionRanks is not null )
			foreach ( var key in current.PermissionRanks.Keys )
				if ( next.PermissionRanks is null || !next.PermissionRanks.ContainsKey( key ) ) return "Review default permission rank: " + key;
		if ( next.PermissionRanks is not null )
			foreach ( var key in next.PermissionRanks.Keys )
				if ( current.PermissionRanks is null || !current.PermissionRanks.ContainsKey( key ) || current.PermissionRanks[key] != next.PermissionRanks[key] )
					return "Review default permission rank: " + key;
		if ( next.Enabled != current.Enabled || next.Requires != current.Requires || next.Game != current.Game ) return "Activation requirements changed.";
		return Bindings( current, next );
	}

	static string Bindings( SBProgram current, SBProgram next )
	{
		for ( int i = 0; i < next.Settings.Count; i++ )
		{
			var setting = next.Settings[i];
			var old = current.Settings[i];
			if ( old.Name != setting.Name || old.Type != setting.Type || old.Default != setting.Default || old.Choices != setting.Choices
				|| old.AllowManualId != setting.AllowManualId || old.Advanced != setting.Advanced || old.Placeholder != setting.Placeholder
				|| old.OnAdd != setting.OnAdd || old.OnRemove != setting.OnRemove || old.OnReset != setting.OnReset || old.OnToggle != setting.OnToggle || old.OnClear != setting.OnClear
				|| old.Min != setting.Min || old.Max != setting.Max || old.Document != setting.Document || old.Inverted != setting.Inverted
				|| old.Group != setting.Group || old.Catalog != setting.Catalog || old.ListUI != setting.ListUI || !SamePicker( old.Picker, setting.Picker ) )
				return "Review setting and default: " + setting.Name;
		}
		// Multiple handlers can share a trigger. One old handler cannot authorize a second copy.
		if ( current.Events.Count != next.Events.Count ) return "Event handlers changed.";
		for ( int i = 0; i < next.Events.Count; i++ )
			if ( !SameHandler( current.Events[i], next.Events[i] ) ) return "Review event behavior: " + next.Events[i].Name;
		foreach ( var name in next.Pickers.Keys )
			if ( !current.Pickers.ContainsKey( name ) || !SameHandler( current.Pickers[name], next.Pickers[name] ) ) return "Review picker behavior: " + name;
		// Container order determines inherited permissions. Keep URLs, commands and settings bound to that scope.
		if ( current.Ui.Count != next.Ui.Count ) return "Review UI bindings.";
		for ( int i = 0; i < next.Ui.Count; i++ )
		{
			var old = current.Ui[i];
			var view = next.Ui[i];
			if ( old.Kind != view.Kind || old.Args.Count != view.Args.Count ) return "Review UI bindings: " + view.Kind;
			foreach ( var key in view.Args.Keys )
			{
				if ( !old.Args.ContainsKey( key ) ) return "Review UI bindings: " + view.Kind;
				if ( old.Args[key] == view.Args[key] ) continue;
				if ( old.Args[key].StartsWith( "settings." ) || view.Args[key].StartsWith( "settings." ) || !DisplayText( view.Kind, key ) )
					return "Review UI bindings: " + view.Kind;
			}
		}
		if ( current.RequiredAddons.Count != next.RequiredAddons.Count ) return "Required addons changed.";
		foreach ( var ident in next.RequiredAddons.Keys )
			if ( !current.RequiredAddons.ContainsKey( ident ) || current.RequiredAddons[ident] != next.RequiredAddons[ident] ) return "Required addons changed.";
		foreach ( var pin in next.Addons.Keys )
			if ( !current.Addons.ContainsKey( pin ) || next.Addons[pin] != current.Addons[pin] ) return "Addon dependencies changed.";
		for ( int i = 0; i < next.Commands.Count; i++ )
			if ( !SameHandler( current.Commands[i], next.Commands[i] ) ) return "Review command access and behavior: " + next.Commands[i].Name;
		return "";
	}

	// Permit copy edits on display-only labels, never on actions or fields that can select a resource.
	static bool DisplayText( string kind, string key )
	{
		if ( kind == "ui.page" || kind == "ui.card" ) return key == "0" || key == "title";
		if ( kind == "ui.stat" ) return key == "0" || key == "label";
		if ( kind == "ui.badge" ) return key == "0" || key == "text";
		return kind == "ui.callout" && (key == "1" || key == "2" || key == "title" || key == "text");
	}

	// Picker callback names are removed from the view arguments during binding.
	static bool SamePicker( SBPickerSpec old, SBPickerSpec next )
	{
		if ( old is null || next is null ) return old is null && next is null;
		if ( old.Extended != next.Extended || !old.Tabs.SequenceEqual( next.Tabs ) || !old.Labels.SequenceEqual( next.Labels )
			|| old.Add != next.Add || old.Remove != next.Remove || old.Selected != next.Selected || old.Accent != next.Accent || old.Placeholder != next.Placeholder
			|| (old.Items is null) != (next.Items is null) ) return false;
		if ( old.Items is not null )
		{
			if ( old.Items.Count != next.Items.Count ) return false;
			for ( int i = 0; i < old.Items.Count; i++ )
			{
				var a = old.Items[i].Fields;
				var b = next.Items[i].Fields;
				if ( a.Count != b.Count ) return false;
				foreach ( var key in a.Keys ) if ( !b.ContainsKey( key ) || a[key].Kind != b[key].Kind || a[key].Text != b[key].Text ) return false;
			}
		}
		return old.Permission == next.Permission && old.GetItems?.Name == next.GetItems?.Name && old.Filter?.Name == next.Filter?.Name
			&& old.Validate?.Name == next.Validate?.Name && old.Format?.Name == next.Format?.Name;
	}

	static bool SameHandler( SBHandler old, SBHandler next )
	{
		if ( old.Name != next.Name || old.QualifiedName != next.QualifiedName || old.Picker != next.Picker || old.Priority != next.Priority || old.Gate != next.Gate
			|| old.Perm != next.Perm || old.Immunity != next.Immunity || old.PropAction != next.PropAction || old.SessionAction != next.SessionAction
			|| old.Bulk != next.Bulk || old.BulkAction != next.BulkAction || !old.ReviewOperations.SequenceEqual( next.ReviewOperations )
			|| old.OpensLogs != next.OpensLogs || old.SendsPrivate != next.SendsPrivate || old.WritesStyle != next.WritesStyle
			|| old.WritesStats != next.WritesStats || old.ObservationAction != next.ObservationAction || old.Args.Count != next.Args.Count ) return false;
		if ( !SameArguments( old, next ) ) return false;
		var functions = new Dictionary<SBHandler, SBHandler>();
		var queue = new List<SBHandler>();
		if ( !SameCode( old.Body, next.Body, functions, queue ) ) return StaticOutput( old.Body ) && StaticOutput( next.Body );
		// Each function gets a fresh comparison stack. Chaining nested blocks and expressions
		// across calls can otherwise exhaust Breen's stack even though each body is legal.
		for ( int i = 0; i < queue.Count; i++ )
		{
			var left = queue[i];
			var right = functions[left];
			if ( !SameArguments( left, right ) || !SameCode( left.Body, right.Body, functions, queue ) ) return false;
		}
		return true;
	}

	static bool SameArguments( SBHandler old, SBHandler next )
	{
		if ( old.Args.Count != next.Args.Count ) return false;
		for ( int i = 0; i < next.Args.Count; i++ )
		{
			var a = old.Args[i];
			var b = next.Args[i];
			if ( a.Name != b.Name || a.Type != b.Type || a.Choices != b.Choices || a.Optional != b.Optional
				|| a.HasDefault != b.HasDefault || a.Default != b.Default ) return false;
		}
		return true;
	}

	// Compare compiled behavior, not source locations or a bag of calls. A changed condition,
	// argument, local assignment or early return can alter who is affected by an unchanged call.
	static bool SameCode( List<SBNode> old, List<SBNode> next, Dictionary<SBHandler, SBHandler> functions, List<SBHandler> queue )
	{
		if ( old is null || next is null ) return old == next;
		if ( old.Count != next.Count ) return false;
		for ( int i = 0; i < next.Count; i++ )
		{
			var a = old[i];
			var b = next[i];
			if ( a.Op != b.Op || a.Name != b.Name || a.Key != b.Key || a.Type != b.Type || a.Library != b.Library ) return false;
			if ( a.Constant != b.Constant || a.Literal?.Kind != b.Literal?.Kind || a.Literal?.Text != b.Literal?.Text ) return false;
			if ( a.Function is not null || b.Function is not null )
			{
				if ( a.Function is null || b.Function is null ) return false;
				if ( functions.ContainsKey( a.Function ) )
				{
					if ( functions[a.Function] != b.Function ) return false;
				}
				else
				{
					functions.Add( a.Function, b.Function );
					queue.Add( a.Function );
				}
			}
			if ( !SameCode( a.Children, b.Children, functions, queue ) || !SameCode( a.Body, b.Body, functions, queue )
				|| !SameCode( a.Otherwise, b.Otherwise, functions, queue ) ) return false;
		}
		return true;
	}

	// Keep the exception for pure calculations and static console messages at handler scope:
	// a changed calculation in a guard or before a privileged operation can affect execution.
	static bool StaticOutput( List<SBNode> nodes )
	{
		if ( nodes is null ) return true;
		foreach ( var node in nodes )
		{
			if ( node.Function is not null || node.Body is not null || node.Otherwise is not null ) return false;
			if ( node.Op != "literal" && !(node.Op == "host" && (node.Name == "print" || node.Name == "words.at")) ) return false;
			if ( !StaticOutput( node.Children ) ) return false;
		}
		return true;
	}
}
