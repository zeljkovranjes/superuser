/// <summary>Subscriptions accept maintenance releases, not new authority or changes to caller checks.</summary>
public static class SBUpdates
{
	public static string Review( SBProgram current, SBProgram next )
	{
		if ( next.Id != current.Id || !SBRegistryWire.Newer( next.Version, current.Version ) ) return "Not a newer release of this module.";
		foreach ( var cap in next.Capabilities ) if ( !current.Capabilities.Contains( cap ) ) return "New capability: " + cap;
		foreach ( var perm in next.Permissions ) if ( !current.Permissions.Contains( perm ) ) return "New permission: " + perm;
		if ( next.DiagnosticsPermission != "" && next.DiagnosticsPermission != current.DiagnosticsPermission ) return "Review diagnostics access.";
		if ( next.PermissionRanks is not null )
			foreach ( var key in next.PermissionRanks.Keys )
				if ( current.PermissionRanks is null || !current.PermissionRanks.ContainsKey( key ) || current.PermissionRanks[key] != next.PermissionRanks[key] )
					return "Review default permission rank: " + key;
		if ( next.Enabled != current.Enabled || next.Requires != current.Requires || next.Game != current.Game ) return "Activation requirements changed.";
		foreach ( var handler in next.Events )
		{
			var same = false;
			foreach ( var old in current.Events ) if ( old.Name == handler.Name && old.Gate == handler.Gate ) same = true;
			if ( !same ) return "Review event activation: " + handler.Name;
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
			var same = false;
			foreach ( var old in current.Commands )
				if ( old.Name == action.Name && old.Perm == action.Perm && old.Immunity == action.Immunity && old.PropAction == action.PropAction
					&& old.Gate == action.Gate && old.SessionAction == action.SessionAction && old.OpensLogs == action.OpensLogs
					&& old.WritesStats == action.WritesStats && old.ObservationAction == action.ObservationAction
					&& (action.PropAction == "" || old.Args.Count == action.Args.Count) ) same = true;
			if ( !same ) return "Review command access: " + action.Name;
		}
		return "";
	}
}
