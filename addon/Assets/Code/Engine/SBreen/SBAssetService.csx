/// <summary>Private data-only picker reads. Use the live declaration and re-run it at save, never trust a client catalog.</summary>
public sealed class SBAssetService
{
	SuperuserRateLimiter _budget = new SuperuserRateLimiter( 10, 8 );
	Dictionary<string, string> _queries = new Dictionary<string, string>();

	public void Forget( string actor )
	{
		_queries.Remove( actor );
		_budget.Forget( actor );
	}

	public static bool Allowed( SuperuserHostState state, string actor, SuperuserSettingDefinition definition ) =>
		definition is null || definition.Picker is null || definition.Picker.Permission == "" || state.Has( actor, definition.Picker.Permission );

	public string Read( SuperuserHostState state, Connection caller, string key, string query, string tab, string batch, bool manual )
	{
		var actor = SuperuserHostState.PlayerId( caller );
		if ( actor is null || state.FindPlayer( actor ) != caller || !_budget.Allow( actor, RealTime.Now, 1 ) ) throw new Exception( "Please slow down and retry." );
		var registry = state.Settings.Registry;
		var definition = registry.Definition( key );
		if ( definition is null || definition.Picker is null || !state.Resolver.MayChangeSetting( actor, key ).IsAllowed
			|| SuperuserSettingActions.OwnersRefusal( state, actor, definition ) is not null || !Allowed( state, actor, definition ) )
			throw new Exception( "This picker is unavailable." );
		var spec = definition.Picker;
		if ( !spec.Tabs.Contains( tab ) || SBChatText.Clean( query, 256 ) != query ) throw new Exception( "Invalid picker query." );
		var run = new SBPickerRun( definition, registry.Value( key ), spec.GetItems is null ? null : new SBAssetRoster( state, actor ) );
		if ( spec.Custom )
		{
			var result = run.Browse( query, tab ).ToJsonString();
			// A lazy source may return different IDs for a search. Retain only the last query, never its decisions.
			if ( spec.GetItems is not null ) _queries[actor] = key + "\n" + tab + "\n" + query;
			return result;
		}
		var items = SuperuserJson.Array( SuperuserJson.Parse( batch ), "items", SBPickerSpec.Batch, "catalog" );
		return run.Catalog( query, items, manual ).ToJsonString();
	}

	public string Refusal( SuperuserHostState state, string actor, SuperuserSettingDefinition definition, string old, string next )
	{
		var spec = definition.Picker;
		if ( spec is null ) return null;
		if ( !Allowed( state, actor, definition ) ) return "Permission to edit this picker is required.";
		if ( string.IsNullOrEmpty( next ) || !spec.Custom && spec.Validate is null && spec.Format is null ) return null;
		var query = "";
		var tab = "";
		if ( spec.GetItems is not null && _queries.ContainsKey( actor ) )
		{
			var recent = _queries[actor].Split( '\n' );
			if ( recent[0] == definition.Key ) { tab = recent[1]; query = recent[2]; }
		}
		try
		{
			var run = new SBPickerRun( definition, old ?? "", spec.GetItems is null ? null : new SBAssetRoster( state, actor ) );
			return run.Refusal( next, query, tab );
		}
		catch ( Exception error ) { return "Picker refused this change: " + SBChatText.Clean( error.Message, 180 ); }
	}
}
