/// <summary>
/// The settings commands: <c>set &lt;key&gt; &lt;value&gt; [--rank &lt;rank&gt; | --add | --remove]</c>, <c>reset &lt;key&gt; [--rank &lt;rank&gt;]</c>
/// (admin.settings.edit, or admin.settings.&lt;key&gt; for one setting; a module's setting or the game's) and
/// <c>preset list|save|load|delete &lt;module&gt; [name] [group]</c> (admin.settings.presets). Every change is checked
/// against the setting's kind, range and choices, journaled before it applies, and answered with an Undo line.
/// </summary>
public static class SuperuserSettingActions
{
	public const string RankFlag = "--rank";
	public const string AddFlag = "--add";
	public const string RemoveFlag = "--remove";
	public const string CategoryFlag = "--category";

	/// <summary>
	/// Checked before a command is audited: <c>set</c> and <c>reset</c> run only for those who may change the named
	/// setting (admin.settings.edit or admin.settings.&lt;key&gt;). Null when it may run, else the refusal (audited as a
	/// throttled refusal, never as an intent).
	/// </summary>
	public static SuperuserCommandResult Gate( SuperuserHostState state, string actor, SuperuserDispatch dispatch )
	{
		var name = dispatch.Command.Name;
		if ( dispatch.Owner != SuperuserDispatcher.SuperuserOwner || (name != "set" && name != "reset") ) return null;
		var key = dispatch.Arguments.Text( "key" ).ToLowerInvariant();
		var definition = state.Settings.Registry.Definition( key );
		if ( !SBAssetService.Allowed( state, actor, definition ) ) return Refused( "denied", "Permission to edit this picker is required." );
		var owners = OwnersRefusal( state, actor, definition );
		if ( owners is not null ) return owners;
		var decision = state.Resolver.MayChangeSetting( actor, key );
		return decision.IsAllowed ? EditorRefusal( state, definition ) : Refused( "denied", decision.Reason );
	}

	static SuperuserCommandResult EditorRefusal( SuperuserHostState state, SuperuserSettingDefinition definition )
	{
		var title = SuperuserSettings.Editor( state, definition );
		return title == "" ? null : Refused( "denied", "Now edited in " + title );
	}

	static bool IsOwner( SuperuserHostState state, string actor )
		=> state.Resolver is not null && state.Resolver.MayEditRanks( actor ).IsAllowed;

	/// <summary>A refusal when only owners may change this setting and the actor isn't one (or the console); else null.</summary>
	public static SuperuserCommandResult OwnersRefusal( SuperuserHostState state, string actor, SuperuserSettingDefinition definition )
	{
		if ( definition is null || !definition.OwnersOnly ) return null;
		var allowed = definition.Key == SBTrustedList.Key ? SBTrustedList.CanManage( state.Resolver, actor ) : IsOwner( state, actor );
		return allowed ? null : Refused( "denied", $"Only owners can change {definition.Key}." );
	}

	/// <summary>Whether the player may change any setting (so <c>set</c> and <c>reset</c> belong in their catalog).</summary>
	public static bool MayChangeAny( SuperuserHostState state, string actor ) => state.Resolver is not null && state.Resolver.MayChangeAnySetting( actor );

	public static SuperuserCommandResult Set( SuperuserHostState state, SuperuserHost host, Connection caller, string actor, SuperuserArguments arguments, bool reset )
	{
		var key = arguments.Text( "key" ).ToLowerInvariant();
		var flag = arguments.Has( "for" ) ? arguments.Text( "for" ) : "";
		if ( reset && flag == CategoryFlag )
		{
			if ( arguments.Has( "rank" ) ) return Refused( "invalid", "A category reset can't take a rank." );
			return ResetCategory( state, host, caller, actor, key );
		}
		var edit = flag == AddFlag || flag == RemoveFlag;
		if ( edit && arguments.Has( "rank" ) ) return Refused( "invalid", $"{flag} takes one item and no rank." );
		var rank = edit ? "" : RankOf( arguments );
		if ( rank is null ) return Refused( "invalid", $"Name the rank after {RankFlag}: set <key> <value> {RankFlag} <rank>." );
		var definition = state.Settings.Registry.Definition( key );
		var value = reset ? null : arguments.Text( "value" );
		if ( !reset && definition is not null && definition.Document && value.StartsWith( "@document:" ) )
		{
			value = SBDocumentEdit.Take( state, caller, key, value );
			if ( value is null ) return Refused( "invalid", "Expired document edit." );
		}
		if ( edit && definition is null ) return Refused( "invalid", $"{flag} requires a module list setting." );
		if ( definition is null ) return Game( state, host, caller, actor, key, value, rank );
		if ( (key == SBTrustedList.Key || SBOverrides.Owns( key ) || SuperuserDupePolicy.ForEveryone( key )) && flag == RankFlag ) return Refused( "invalid", $"{Label( definition )} applies to everyone. Rank overrides are not allowed." );
		var decision = state.Resolver.MayChangeSetting( actor, key );
		if ( !decision.IsAllowed ) return Refused( "denied", decision.Reason );
		var refused = OwnersRefusal( state, actor, definition ) ?? EditorRefusal( state, definition ) ?? (rank == "" ? null : RankRefusal( state, actor, rank ));
		if ( refused is not null ) return refused;
		if ( !SBAssetService.Allowed( state, actor, definition ) ) return Refused( "denied", "Permission to edit this picker is required." );
		if ( edit ) return EditList( state, actor, definition, value, flag == AddFlag );
		return reset ? Reset( state, actor, definition, rank ) : Change( state, actor, definition, rank, value );
	}

	// Read and commit synchronously on the host. Undo also changes just this entry, even after other edits.
	static SuperuserCommandResult EditList( SuperuserHostState state, string actor, SuperuserSettingDefinition definition, string text, bool add )
	{
		var edit = new SuperuserSettingListEdit( state.Settings.Registry, definition, text, add );
		if ( edit.Problem is not null ) return Refused( edit.NoChange ? "nochange" : "invalid", edit.Problem );
		if ( add )
		{
			var problem = state.Settings.Assets.Refusal( state, actor, definition, state.Settings.Registry.Value( definition.Key ), edit.Value );
			if ( problem is not null ) return Refused( "invalid", problem );
		}
		var failed = Commit( state, definition, "", edit.Value );
		if ( failed is not null ) return failed;
		var undo = $"set {definition.Key} {Quote( edit.Item )} {(add ? RemoveFlag : AddFlag)}";
		var message = add ? $"Added {edit.Item} to {definition.Title}." : $"Removed {edit.Item} from {definition.Title}.";
		return SuperuserCommandResult.Undoable( message, undo );
	}

	// One rate-limited request. Derive membership on the host from the same permission- and owner-filtered
	// list as the menu. Never accept a client-supplied list of settings or remove rank overrides.
	static SuperuserCommandResult ResetCategory( SuperuserHostState state, SuperuserHost host, Connection caller, string actor, string key )
	{
		var visible = SuperuserSettings.Visible( state, actor, SuperuserMenuParts.MostSettings );
		JsonObject anchor = null;
		foreach ( var node in visible )
			if ( node is JsonObject item && SuperuserSettings.Text( item, "key" ) == key ) anchor = item;
		if ( anchor is null ) return Refused( "notfound", "That category is no longer available." );
		var page = SuperuserSettings.Text( anchor, "section" );
		var group = Category( anchor, page );
		var modules = new Dictionary<string, List<string>>();
		var count = 0;
		foreach ( var node in visible )
		{
			if ( node is not JsonObject item || SuperuserSettings.Text( item, "section" ) != page || Category( item, page ) != group ) continue;
			if ( item["default"] is null || item.ContainsKey( "editor" ) ) continue;
			var value = SuperuserSettings.Text( item, item["value"] is null ? "last" : "value" );
			if ( value == SuperuserSettings.Text( item, "default" ) || (item["value"] is null && item["last"] is null) ) continue;
			var name = SuperuserSettings.Text( item, "key" );
			var definition = state.Settings.Registry.Definition( name );
			if ( definition is null )
			{
				var result = Game( state, host, caller, actor, name, null, "" );
				if ( result.Outcome == "nochange" ) continue;
				if ( result.Outcome != "success" ) return Refused( result.Outcome, $"Reset {count} settings. {result.Message}" );
				count++;
				continue;
			}
			var problem = state.Settings.Assets.Refusal( state, actor, definition, value, definition.Default );
			if ( problem is not null ) return Refused( "invalid", problem );
			if ( !modules.ContainsKey( definition.Module ) ) modules[definition.Module] = new List<string>();
			modules[definition.Module].Add( name );
		}
		foreach ( var module in modules.Keys )
		{
			var keys = modules[module];
			var ranks = new List<string>();
			var values = new List<string>();
			for ( int i = 0; i < keys.Count; i++ ) { ranks.Add( "" ); values.Add( null ); }
			var change = SuperuserModuleChanges.Setting( module, keys, ranks, values );
			var failed = state.Commit( SuperuserJournalChange.ModuleState( change ) );
			if ( failed is not null ) return Refused( failed.Outcome, $"Reset {count} settings. {failed.Message}" );
			state.Settings.Applied( state, module, keys );
			count += keys.Count;
		}
		return SuperuserCommandResult.Success( $"{group}: reset {count} setting(s) to their defaults." );
	}

	static string Category( JsonObject item, string page )
	{
		var group = SuperuserSettings.Text( item, "group" );
		return group != "" ? group : page == "settings" ? "Server" : "Settings";
	}

	static SuperuserCommandResult Change( SuperuserHostState state, string actor, SuperuserSettingDefinition definition, string rank, string value )
	{
		var problem = definition.Refusal( value );
		if ( problem is not null ) return Refused( "invalid", problem );
		var registry = state.Settings.Registry;
		var key = definition.Key;
		var wanted = definition.Canonical( value );
		var old = rank == "" ? registry.Value( key ) : registry.Override( key, rank );
		if ( old == wanted ) return Refused( "nochange", $"{Label( definition )} is already {Show( wanted )}{For( rank )}." );
		problem = state.Settings.Assets.Refusal( state, actor, definition, old, wanted );
		if ( problem is not null ) return Refused( "invalid", problem );
		var failed = Commit( state, definition, rank, wanted );
		if ( failed is not null ) return failed;
		var undo = Restore( definition, rank, old );
		if ( definition.Document ) return DocumentResult( $"Updated {Label( definition )}{For( rank )}.", undo );
		var was = old is null ? "the server's value" : Show( old );
		var lowered = key == SuperuserCoreSettings.AuditRetention && old is not null && SuperuserSettingDefinition.NumberOf( wanted ) < SuperuserSettingDefinition.NumberOf( old );
		// Deleted days can't come back, so no Undo is offered for that
		if ( lowered )
			return SuperuserCommandResult.Success( $"{Label( definition )} is now {Show( wanted )} (was {Show( old )}). Older logs, including public chat, are permanently deleted at the next check." );
		return SuperuserCommandResult.Undoable( $"{Label( definition )} is now {Show( wanted )}{For( rank )} (was {was}).", undo );
	}

	static SuperuserCommandResult Reset( SuperuserHostState state, string actor, SuperuserSettingDefinition definition, string rank )
	{
		var key = definition.Key;
		var saved = state.Data.Settings.Find( definition.Module );
		var stored = saved is null ? null : rank == "" ? saved.Value( key ) : saved.Override( key, rank );
		if ( stored is null )
			return Refused( "nochange", rank == "" ? $"{Label( definition )} is already at its default, {Show( definition.Default )}." : $"{rank} has no value of its own for {key}." );
		var old = rank == "" ? state.Settings.Registry.Value( key ) : state.Settings.Registry.Override( key, rank ) ?? stored;
		if ( rank == "" )
		{
			var problem = state.Settings.Assets.Refusal( state, actor, definition, old, definition.Default );
			if ( problem is not null ) return Refused( "invalid", problem );
		}
		var failed = Commit( state, definition, rank, null );
		if ( failed is not null ) return failed;
		var undo = Restore( definition, rank, old );
		if ( definition.Document ) return DocumentResult( $"Reset {Label( definition )}{For( rank )}.", undo );
		if ( rank != "" ) return SuperuserCommandResult.Undoable( $"{rank} uses the server's value of {Label( definition )} again (its own was {Show( old )}).", undo );
		return SuperuserCommandResult.Undoable( $"{Label( definition )} is back to its default, {Show( definition.Default )} (was {Show( old )}).", undo );
	}

	// Undo runs as an ordinary command. It cannot replay a transfer token or carry a multi-line body.
	static string Restore( SuperuserSettingDefinition definition, string rank, string old )
	{
		if ( old is null ) return $"reset {definition.Key} {RankFlag} {rank}";
		if ( definition.Document && (old.Length > SuperuserTokenizer.MaximumTokenLength || old.Contains( '\n' )
			|| old.Contains( '\r' ) || old.StartsWith( "@document:" )) ) return null;
		return $"set {definition.Key} {Quote( old )}{RankSuffix( rank )}";
	}

	static SuperuserCommandResult DocumentResult( string message, string undo )
		=> undo is null ? SuperuserCommandResult.Success( message ) : SuperuserCommandResult.Undoable( message, undo );

	static SuperuserCommandResult Commit( SuperuserHostState state, SuperuserSettingDefinition definition, string rank, string value )
	{
		var keys = new List<string> { definition.Key };
		var change = SuperuserModuleChanges.Setting( definition.Module, keys, new List<string> { rank }, new List<string> { value } );
		var refused = state.Commit( SuperuserJournalChange.ModuleState( change ) );
		if ( refused is not null ) return refused;
		state.Settings.Applied( state, definition.Module, keys );
		return null;
	}

	// The game's adapter handles the global value. Rank exceptions never write a ConVar. A setting the
	// adapter lists without a value (it can't read it) is never refused as unchanged; its Undo goes back to the value the
	// adapter last saw applied ("last"), or there is none.
	static SuperuserCommandResult Game( SuperuserHostState state, SuperuserHost host, Connection caller, string actor, string key, string value, string rank )
	{
		var item = state.Settings.GameSetting( host, key );
		if ( item is null ) return Refused( "notfound", $"There is no setting '{key}'. Search the menu's Settings for its name." );
		var decision = state.Resolver.MayChangeSetting( actor, key );
		if ( !decision.IsAllowed ) return Refused( "denied", decision.Reason );
		if ( rank != "" )
		{
			if ( !SuperuserSettings.RankRule( state, key ) )
				return Refused( "invalid", $"{key} is the game's own setting: it has one value for everyone, so ranks can't have their own." );
			return RankRefusal( state, actor, rank ) ?? RankValue( state, rank, value, SuperuserSettings.GameDefinition( item ) );
		}
		var known = item["value"] is not null;
		var old = SuperuserSettings.Text( item, known ? "value" : "last" );
		var undoable = known || item["last"] is not null;
		if ( item["default"] is null && value is null ) return Refused( "invalid", $"The game gives no default for {key}; set a value instead." );
		var described = SuperuserSettings.GameDefinition( item );
		if ( described is null ) return Refused( "invalid", $"The game describes {key} in a way Superuser can't check, so it isn't changed." );
		var typed = value ?? SuperuserSettings.Text( item, "default" );
		var problem = described.Refusal( typed );
		if ( problem is not null ) return Refused( "invalid", problem );
		var wanted = described.Canonical( typed );
		if ( known && wanted == old ) return Refused( "nochange", $"{key} is already {Show( old )}." );
		var unsaved = state.Journal.WriteIntent( state.Store );
		if ( unsaved is not null ) return Refused( "failed", "Not saved: " + unsaved );
		problem = host.Adapter.ChangeGameSetting( caller, key, wanted );
		if ( problem is not null ) return Refused( "invalid", problem );
		state.Settings.Changed();
		if ( !undoable ) return SuperuserCommandResult.Success( $"{key} is now {Show( wanted )}. The game doesn't say what it was before, so there's no Undo." );
		var was = known ? Show( old ) : Show( old ) + " when Superuser last saw it";
		return SuperuserCommandResult.Undoable( $"{key} is now {Show( wanted )} (was {was}).", $"set {key} {Quote( old )}" );
	}

	static SuperuserCommandResult RankValue( SuperuserHostState state, string rank, string value, SuperuserSettingDefinition definition )
	{
		if ( definition is null ) return Refused( "invalid", "The game's setting is unavailable." );
		if ( value is not null )
		{
			var problem = definition.Refusal( value );
			if ( problem is not null ) return Refused( "invalid", problem );
			value = definition.Canonical( value );
		}
		var noclip = definition.Key == SuperuserSettingsFiles.AllowNoclip;
		var name = noclip ? "Noclip" : definition.Key;
		var old = state.Data.Settings.GameOverride( definition, rank );
		if ( old == value ) return Refused( "nochange", $"{name} is already {Show( value ?? "inherited" )} for {rank}." );
		var failed = state.Commit( SuperuserSettingsFiles.GameChange( definition.Key, value, rank ) );
		if ( failed is not null ) return failed;
		state.Settings.Changed();
		var rule = value is null ? "inherited" : !noclip ? value == "-1" ? "unlimited" : value : value == "true" ? "allowed" : "denied";
		return SuperuserCommandResult.Undoable( $"{name} is now {rule} for {rank}.", Restore( definition, rank, old ) );
	}

	// ---- Presets

	public static SuperuserCommandResult Preset( SuperuserHostState state, string actor, SuperuserArguments arguments )
	{
		var module = arguments.Text( "module" ).ToLowerInvariant();
		if ( state.Settings.Registry.Definitions( module ).Count == 0 ) return Refused( "notfound", $"No running module '{module}' has settings." );
		var owner = IsOwner( state, actor );
		var refusal = state.Settings.Registry.PresetRefusal( module, owner );
		if ( refusal is not null ) return Refused( "denied", refusal );
		var name = arguments.Has( "name" ) ? arguments.Text( "name" ).ToLowerInvariant() : "";
		string action = arguments.Text( "action" ).ToLowerInvariant();
		if ( action == "list" ) return List( state, module );
		if ( name == "" ) return Refused( "invalid", $"Name the preset: preset {action} {module} <name>." );
		switch ( action )
		{
			case "save": return Save( state, module, name );
			case "delete": return Delete( state, module, name );
		}

		return Load( state, actor, module, name, arguments.Has( "group" ) ? arguments.Text( "group" ) : "" );
	}

	static SuperuserCommandResult List( SuperuserHostState state, string module )
	{
		var registry = state.Settings.Registry;
		var names = registry.PresetNames( module, state.Data.Settings );
		if ( names.Count == 0 ) return SuperuserCommandResult.Success( $"{module} has no presets. Save one with /preset save {module} <name>." );
		var current = registry.PresetOf( module, "", state.Data.Settings );
		var lines = new List<string>();
		foreach ( var name in names )
			lines.Add( name + (registry.IsDeclaredPreset( module, name ) ? " (built in)" : "") + (name == current ? " (in use now)" : "") );
		if ( current == "" ) lines.Add( "The settings now match no preset (custom)." );
		return SuperuserCommandResult.Success( $"Presets of {module}:\n" + string.Join( "\n", lines ) );
	}

	static SuperuserCommandResult Save( SuperuserHostState state, string module, string name )
	{
		var refused = NameRefusal( state, module, name );
		if ( refused is not null ) return refused;
		var saved = state.Data.Settings.Find( module );
		var replaced = saved is not null && saved.HasPreset( name );
		var failed = CommitPreset( state, module, name, Current( state, module ) );
		if ( failed is not null ) return failed;
		var count = state.Settings.Registry.Definitions( module ).Count;
		if ( replaced ) return SuperuserCommandResult.Success( $"Saved {count} settings of {module} as {name}, replacing the earlier {name}." );
		return SuperuserCommandResult.Undoable( $"Saved {count} settings of {module} as {name}.", $"preset delete {module} {name}" );
	}

	static SuperuserCommandResult Delete( SuperuserHostState state, string module, string name )
	{
		var refused = NameRefusal( state, module, name );
		if ( refused is not null ) return refused;
		var saved = state.Data.Settings.Find( module );
		if ( saved is null || !saved.HasPreset( name ) ) return Refused( "notfound", $"{module} has no saved preset '{name}'. /preset list {module} shows them." );
		var failed = CommitPreset( state, module, name, null );
		return failed ?? SuperuserCommandResult.Success( $"Deleted the preset {name} of {module}." );
	}

	// Every setting of the module in the group that the preset sets differently, as one change; the values before go
	// to the "previous" preset first, so loading that undoes it
	static SuperuserCommandResult Load( SuperuserHostState state, string actor, string module, string name, string group )
	{
		var registry = state.Settings.Registry;
		var preset = registry.Preset( module, name, state.Data.Settings );
		if ( preset is null ) return Refused( "notfound", $"{module} has no preset '{name}'. /preset list {module} shows them." );
		var keys = new List<string>();
		var values = new List<string>();
		List<string> skipped = null;
		var inGroup = 0;
		foreach ( var definition in registry.Definitions( module ) )
		{
			if ( !SuperuserSettingRegistry.InGroup( definition, module, group ) ) continue;
			inGroup++;
			if ( !preset.ContainsKey( definition.Key ) || definition.Refusal( preset[definition.Key] ) is not null ) continue;
			var value = definition.Canonical( preset[definition.Key] );
			if ( value == registry.Value( definition.Key ) ) continue;
			if ( SuperuserSettings.Editor( state, definition ) != "" )
			{
				skipped ??= new List<string>();
				skipped.Add( definition.Title );
				continue;
			}
			var denied = OwnersRefusal( state, actor, definition );
			if ( denied is not null ) return denied;
			var refusal = state.Settings.Assets.Refusal( state, actor, definition, registry.Value( definition.Key ), value );
			if ( refusal is not null ) return Refused( "invalid", refusal );
			keys.Add( definition.Key );
			values.Add( value );
		}

		if ( inGroup == 0 ) return Refused( "notfound", $"{module} has no settings group '{group}'." );
		var where = group == "" ? module : $"{module} ({group})";
		var note = skipped is null ? "" : " Skipped settings managed in a studio: " + string.Join( ", ", skipped ) + ".";
		if ( keys.Count == 0 ) return Refused( "nochange", skipped is null ? $"{where} already matches the preset {name}." : $"No settings changed in {where}." + note );
		var ranks = new List<string>();
		for ( var i = 0; i < keys.Count; i++ ) ranks.Add( "" );
		var previous = SuperuserJournalChange.ModuleState( SuperuserModuleChanges.Preset( module, SuperuserSettingRegistry.PreviousPreset, Current( state, module ) ) );
		var change = SuperuserJournalChange.ModuleState( SuperuserModuleChanges.Setting( module, keys, ranks, values ) );
		// Both checked first, so a refusal leaves the earlier undo target in place
		var problem = previous.Check( state.Data, SuperuserHostState.Now() ) ?? change.Check( state.Data, SuperuserHostState.Now() );
		if ( problem is not null ) return Refused( "conflict", problem );
		var refused = state.Commit( previous ) ?? state.Commit( change );
		if ( refused is not null ) return refused;
		state.Settings.Applied( state, module, keys );
		return SuperuserCommandResult.Undoable( $"Loaded the preset {name} into {where}: {keys.Count} setting(s) changed." + note,
			$"preset load {module} {SuperuserSettingRegistry.PreviousPreset}" );
	}

	static SuperuserCommandResult CommitPreset( SuperuserHostState state, string module, string name, Dictionary<string, string> values )
	{
		var refused = state.Commit( SuperuserJournalChange.ModuleState( SuperuserModuleChanges.Preset( module, name, values ) ) );
		if ( refused is not null ) return refused;
		state.Settings.Changed();
		return null;
	}

	static SuperuserCommandResult NameRefusal( SuperuserHostState state, string module, string name )
	{
		if ( !SuperuserKey.IsValid( name ) || name.Contains( "." ) ) return Refused( "invalid", $"A preset name is one lowercase word, like strict or event-night." );
		if ( name == SuperuserSettingRegistry.PreviousPreset ) return Refused( "invalid", $"'{name}' is kept by Superuser to undo a preset load; pick another name." );
		if ( state.Settings.Registry.IsDeclaredPreset( module, name ) ) return Refused( "invalid", $"'{name}' is built into {module}; pick another name." );
		return null;
	}

	static Dictionary<string, string> Current( SuperuserHostState state, string module )
	{
		var values = new Dictionary<string, string>();
		foreach ( var definition in state.Settings.Registry.Definitions( module ) ) values[definition.Key] = state.Settings.Registry.Value( definition.Key );
		return values;
	}

	// ---- Ranks and text

	// "" without the flag, the rank with it, null when the flag or its rank is missing
	static string RankOf( SuperuserArguments arguments )
	{
		if ( !arguments.Has( "for" ) ) return arguments.Has( "rank" ) ? null : "";
		return arguments.Has( "rank" ) ? arguments.Text( "rank" ).ToLowerInvariant() : null;
	}

	// A rank's own values are set by those above it; owners set any (the owner rank included)
	static SuperuserCommandResult RankRefusal( SuperuserHostState state, string actor, string rank )
	{
		var group = state.Data.Ranks.Group( rank );
		if ( rank != SuperuserGroup.OwnerId && group is null )
		{
			var names = new List<string> { SuperuserGroup.OwnerId };
			foreach ( var each in state.Data.Ranks.Groups() ) names.Add( each.Id );
			return Refused( "invalid", $"There is no rank '{rank}'. Ranks: {string.Join( ", ", names )}." );
		}

		if ( IsOwner( state, actor ) ) return null;
		var level = group is null ? SuperuserOwners.OwnerImmunity : state.Resolver.GroupLevel( rank );
		return level < state.Resolver.Immunity( actor ) ? null : Refused( "denied", $"Only ranks above {rank} (or an owner) can give it values of its own." );
	}

	static string Label( SuperuserSettingDefinition definition ) => $"{definition.Title} ({definition.Key})";

	static string For( string rank ) => rank == "" ? "" : $" for {rank}";

	static string RankSuffix( string rank ) => rank == "" ? "" : $" {RankFlag} {rank}";

	static string Show( string value ) => value == "" ? "(empty)" : value;

	/// <summary>A value as one command token: quoted when empty or holding spaces or quotes.</summary>
	public static string Quote( string value )
	{
		var plain = value != "";
		foreach ( var character in value )
			if ( char.IsWhiteSpace( character ) || character == '"' || character == '\'' || character == '\\' ) plain = false;
		return plain ? value : "\"" + value.Replace( "\\", "\\\\" ).Replace( "\"", "\\\"" ) + "\"";
	}

	static SuperuserCommandResult Refused( string outcome, string message ) => SuperuserCommandResult.Refused( outcome, message );
}
