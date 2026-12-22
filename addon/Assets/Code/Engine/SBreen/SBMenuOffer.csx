/// <summary>A connection-specific offer is invalidated on every permission change or module reload.</summary>
public sealed class SBMenuOffer
{
	public Guid Token = Guid.NewGuid();
	public int Mask;
	public SBInstance Script;

	public static bool Allowed( SBInstance script, string actor, SBMenuEntry entry )
	{
		var state = script.State;
		if ( !script.Enabled( entry.Command is null ? "" : entry.Command.Gate ) || !SBOverrides.Allowed( state, "client_input" ) ) return false;
		if ( entry.Kind == "bind.key" )
		{
			if ( !SBOverrides.Allowed( state, "keys" ) || !SBOverrides.Allowed( state, "hud" ) || script.Program.Gui is null ) return false;
			var matched = false;
			var any = false;
			foreach ( var surface in script.Program.Gui.Surfaces.Values )
			{
				var permitted = surface.Perm == "" || state.Has( actor, surface.Perm );
				any |= permitted;
				if ( surface.Key != entry.Id ) continue;
				matched = true;
				if ( permitted ) return true;
			}
			return any && !matched;
		}
		if ( !SBOverrides.Allowed( state, "menus" ) || entry.Perm != "" && !state.Has( actor, entry.Perm ) ) return false;
		if ( entry.Kind == "menu.tab" ) return SBOverrides.Allowed( state, "hud" );
		return entry.Command is not null && state.Dispatcher.OwnerOf( entry.Command.QualifiedName ) == script.Program.Id;
	}

	public string Packet()
	{
		var data = new JsonObject();
		var rows = new JsonArray();
		data["token"] = JsonValue.Create( Token.ToString() );
		data["rows"] = rows;
		for ( int i = 0; i < Script.Program.GameEntries.Count; i++ )
		{
			if ( (Mask & (1 << i)) == 0 ) continue;
			var entry = Script.Program.GameEntries[i];
			var row = new JsonObject();
			row["slot"] = JsonValue.Create( i );
			row["kind"] = JsonValue.Create( entry.Kind );
			row["label"] = JsonValue.Create( entry.Label );
			row["id"] = JsonValue.Create( entry.Id );
			row["group"] = JsonValue.Create( entry.Group );
			row["icon"] = JsonValue.Create( entry.Icon );
			rows.Add( row );
		}
		return data.ToJsonString();
	}

	static string Owner( SuperuserHost host, SBInstance script, Connection caller, string actor, SBMenuEntry entry, GameObject target )
	{
		var adapter = host.Adapter;
		if ( !adapter.IsValid() || !target.IsValid() || target.IsDestroyed || target.Scene != host.Scene || !target.Active
			|| (target.Flags & GameObjectFlags.Hidden) != (GameObjectFlags)0 || (target.Root.Flags & GameObjectFlags.Hidden) != (GameObjectFlags)0
			|| !adapter.ScriptContext( caller, target, entry.Group ) ) return null;
		var owner = entry.Group == "player" ? adapter.PlayerOf( target ) : adapter.ScriptOwner( target );
		var id = SBMotion.Visible( script, owner );
		var body = id is not null && entry.Group == "player" && adapter.Body( owner ) == target;
		var allowed = body && host.State.Resolver.MayAct( actor, entry.Perm, id ).IsAllowed;
		return SBMenuGuard.Target( entry.Group, actor, id, body, allowed ) ? id : null;
	}

	public static bool Recheck( SBInstance script, Connection caller, GameObject target, string command, List<string> args )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( !SuperuserHost.IsHostMachine() || host is null || host.State != script.State || host.State.IsMigrated || !host.State.IsReady
			|| host.Scene.IsLoading || !host.State.Modules.Scripts.Active.Contains( script ) || args is null ) return false;
		var actor = SBMotion.Visible( script, caller );
		if ( actor is null ) return false;
		foreach ( var entry in script.Program.GameEntries )
		{
			if ( entry.Kind != "menu.context" || entry.Command.Name != command || entry.Command.Args.Count != args.Count || !Allowed( script, actor, entry ) ) continue;
			var owner = Owner( host, script, caller, actor, entry, target );
			if ( owner is not null && (args.Count == 0 || args[0] == owner) ) return true;
		}
		return false;
	}

	public void Run( SBHub hub, SuperuserHost host, Connection caller, string actor, int slot, GameObject target )
	{
		if ( Script.State != host.State
			|| !host.State.Modules.Scripts.Active.Contains( Script ) ) return;
		var entry = Script.Program.GameEntries[slot];
		if ( !Allowed( Script, actor, entry ) || entry.Kind != "menu.context" && target is not null ) return;
		if ( entry.Kind == "bind.key" || entry.Kind == "menu.tab" )
		{
			SBMenuService.Send( hub, caller, Script.Program.Id, "+" + Token.ToString() + ":" + slot, null );
			return;
		}
		var args = new List<string>();
		if ( entry.Kind == "menu.context" )
		{
			var id = Owner( host, Script, caller, actor, entry, target );
			if ( id is null ) return;
			if ( entry.Command.Args.Count == 1 ) args.Add( id );
		}
		var previous = Script.Subject;
		Script.Subject = target;
		try
		{
			var result = SuperuserCommandRunner.RunModule( host.State, caller, Script.Program.Id, entry.Command.Name, args );
			if ( result.Outcome != "review" && !string.IsNullOrEmpty( result.Message ) ) host.State.Notify( host, caller, result.Message );
		}
		finally { Script.Subject = previous; }
	}
}
