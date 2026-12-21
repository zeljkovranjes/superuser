/// <summary>Subscriptions accept maintenance releases, not new authority or changes to caller checks.</summary>
public static class SBUpdates
{
	public static string Review( SBProgram current, SBProgram next )
	{
		if ( next.Id != current.Id || !SBRegistryWire.Newer( next.Version, current.Version ) ) return "Not a newer release of this module.";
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
		foreach ( var setting in next.Settings )
		{
			SBSetting old = null;
			foreach ( var item in current.Settings ) if ( item.Name == setting.Name ) { old = item; break; }
			if ( old is null || old.Type != setting.Type || old.Default != setting.Default || old.Choices != setting.Choices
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
		foreach ( var id in next.Imports.Keys )
			if ( !current.Imports.ContainsKey( id ) || current.Imports[id] != next.Imports[id] ) return "Module dependencies changed.";
		if ( current.RequiredAddons.Count != next.RequiredAddons.Count ) return "Required addons changed.";
		foreach ( var ident in next.RequiredAddons.Keys )
			if ( !current.RequiredAddons.ContainsKey( ident ) || current.RequiredAddons[ident] != next.RequiredAddons[ident] ) return "Required addons changed.";
		foreach ( var pin in next.Addons.Keys )
			if ( !current.Addons.ContainsKey( pin ) || next.Addons[pin] != current.Addons[pin] ) return "Addon dependencies changed.";
		foreach ( var action in next.Commands )
		{
			SBHandler old = null;
			foreach ( var item in current.Commands ) if ( item.Name == action.Name ) { old = item; break; }
			if ( old is null || !SameHandler( old, action ) ) return "Review command access and behavior: " + action.Name;
		}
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
		if ( old is null || next is null ) return old == next;
		return old.Permission == next.Permission && old.GetItems?.Name == next.GetItems?.Name && old.Filter?.Name == next.Filter?.Name
			&& old.Validate?.Name == next.Validate?.Name && old.Format?.Name == next.Format?.Name;
	}

	static bool SameHandler( SBHandler old, SBHandler next )
	{
		if ( old.Name != next.Name || old.Picker != next.Picker || old.Priority != next.Priority || old.Gate != next.Gate
			|| old.Perm != next.Perm || old.Immunity != next.Immunity || old.PropAction != next.PropAction || old.SessionAction != next.SessionAction
			|| old.Bulk != next.Bulk || old.BulkAction != next.BulkAction
			|| old.OpensLogs != next.OpensLogs || old.SendsPrivate != next.SendsPrivate || old.WritesStyle != next.WritesStyle
			|| old.WritesStats != next.WritesStats || old.ObservationAction != next.ObservationAction || old.Args.Count != next.Args.Count ) return false;
		for ( int i = 0; i < next.Args.Count; i++ )
		{
			var a = old.Args[i];
			var b = next.Args[i];
			if ( a.Name != b.Name || a.Type != b.Type || a.Choices != b.Choices || a.Optional != b.Optional
				|| a.HasDefault != b.HasDefault || a.Default != b.Default ) return false;
		}
		return SameCode( old.Body, next.Body ) || StaticOutput( old.Body ) && StaticOutput( next.Body );
	}

	// Compare compiled behavior, not source locations or a bag of calls. A changed condition,
	// argument, local assignment or early return can alter who is affected by an unchanged call.
	static bool SameCode( List<SBNode> old, List<SBNode> next )
	{
		if ( old is null || next is null ) return old == next;
		if ( old.Count != next.Count ) return false;
		for ( int i = 0; i < next.Count; i++ )
		{
			var a = old[i];
			var b = next[i];
			if ( a.Op != b.Op || a.Name != b.Name || a.Key != b.Key || a.Type != b.Type || a.Library != b.Library ) return false;
			if ( !SameCode( a.Children, b.Children ) || !SameCode( a.Body, b.Body ) || !SameCode( a.Otherwise, b.Otherwise ) ) return false;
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
			if ( node.Op != "literal" && node.Op != "binary" && node.Op != "unary" && node.Op != "let"
				&& node.Library == 0 && !(node.Op == "host" && node.Name == "print") ) return false;
			if ( !StaticOutput( node.Children ) ) return false;
		}
		return true;
	}
}
