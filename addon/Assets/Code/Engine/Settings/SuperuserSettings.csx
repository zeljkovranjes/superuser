/// <summary>
/// Settings on the host: the modules' declared settings and the values in effect (<see cref="Registry"/>), the
/// game's own settings through its adapter, per-player reads (a player's ranks are looked up once per connection), the
/// menu's pages of settings, and telling a module when one of its settings changed. <see cref="Version"/> moves on
/// every change, so the menu knows when its pages are stale.
/// </summary>
public sealed class SuperuserSettings
{
	public const int PageSize = 20;
	public const int MaximumGameSettings = 512;

	SuperuserSettingRegistry _registry = new SuperuserSettingRegistry();
	Dictionary<Guid, string> _players = new Dictionary<Guid, string>();
	string _gameText;
	List<JsonObject> _gameSettings = new List<JsonObject>();
	string _gameError = "";

	public SuperuserSettingRegistry Registry => _registry;
	public SBAssetService Assets = new SBAssetService();

	/// <summary>A new number whenever a setting, an override or the set of settings changed.</summary>
	public int Version { get; private set; }

	/// <summary>Something changed the settings (here, a module starting or stopping, or the game's own settings page).</summary>
	public void Changed() => Version++;

	public const string RankProvider = "sandboxextra";

	public static bool RankNoclip( SuperuserHostState state ) => Provides( state, "rank_noclip" );
	public static bool RankLimits( SuperuserHostState state ) => Provides( state, "rank_limits" );

	/// <summary>Whether ranks can have their own value of this game setting right now.</summary>
	public static bool RankRule( SuperuserHostState state, string key ) => key == SuperuserSettingsFiles.AllowNoclip ? RankNoclip( state )
		: key.StartsWith( SuperuserSettingsFiles.LimitPrefix ) && RankLimits( state );

	// A stored override is inert unless the optional, game-pinned provider is running.
	static bool Provides( SuperuserHostState state, string setting )
	{
		var key = RankProvider + "." + setting;
		if ( Game.Ident != "facepunch.sandbox" || state.Settings.Registry.Definition( key )?.Kind != "bool"
			|| state.Settings.Registry.Value( key ) != "true" ) return false;
		foreach ( var instance in state.Modules.Scripts.Active )
			if ( instance.Program.Id == RankProvider && instance.Program.Game == Game.Ident && instance.Enabled( "" ) ) return true;
		return false;
	}

	/// <summary>A player is online: their Steam ID, kept by connection for per-player reads.</summary>
	public void Joined( Connection connection, string steamId )
	{
		_players[connection.Id] = steamId;
	}

	public void Left( Connection connection )
	{
		if ( _players.ContainsKey( connection.Id ) ) Assets.Forget( _players[connection.Id] );
		_players.Remove( connection.Id );
	}

	/// <summary>The ranks whose overrides apply to this player, the winner first; null when they aren't a player.</summary>
	public List<string> Ranks( SuperuserHostState state, Connection connection )
	{
		var id = PlayerId( connection );
		return id is null || state.Resolver is null ? null : state.Resolver.SettingRanks( id );
	}

	public string PlayerId( Connection connection )
	{
		if ( connection is null ) return null;
		return _players.ContainsKey( connection.Id ) ? _players[connection.Id] : SuperuserHostState.PlayerId( connection );
	}

	/// <summary>A module's settings were changed and saved in memory: the values in effect are worked out again and the module hears of each key.</summary>
	public void Applied( SuperuserHostState state, string module, List<string> keys )
	{
		_registry.Refresh( state.Data.Settings, module );
		Version++;
		foreach ( var key in keys ) state.Modules.SettingChanged( module, key );
		if ( state.Modules.AnyAddon() ) foreach ( var key in keys ) state.Modules.Addons.News.Add( "setting", key );
		if ( keys.Contains( SBTrustedList.Key ) )
		{
			var hub = SBHub.Find();
			if ( hub is not null ) hub.Pages.PolicyChanged( hub, SBTrustedDomains.Read( state ) );
		}
	}

	// ---- The game's settings (its adapter)

	/// <summary>The game's settings as its adapter lists them ({"key","title",...} objects), read again when they changed.</summary>
	public List<JsonObject> GameSettings( SuperuserHost host )
	{
		var text = AdapterSettings( host );
		if ( text == _gameText ) return _gameSettings;
		_gameText = text;
		_gameSettings = new List<JsonObject>();
		if ( text == "" ) return _gameSettings;
		try
		{
			var items = SuperuserJson.Array( SuperuserJson.Parse( text ), "settings", MaximumGameSettings, "game settings" );
			for ( var i = 0; i < items.Count; i++ )
			{
				var item = SuperuserJson.Item( items, i, "game settings" );
				var key = Text( item, "key" );
				if ( key != SBTrustedList.Key && SuperuserKey.IsValid( key ) ) _gameSettings.Add( item );
			}
		}
		catch ( Exception e )
		{
			Log.Warning( "Superuser: the game's settings couldn't be read: " + e.Message );
		}

		return _gameSettings;
	}

	// The adapter is the game's code: when it throws, its settings are left out (logged once per new error) and the
	// rest (ranks, owners, commands, modules' settings) carries on without them
	string AdapterSettings( SuperuserHost host )
	{
		var adapter = host is null ? null : host.Adapter;
		if ( adapter is null ) return "";
		try
		{
			var text = adapter.GameSettings() ?? "";
			_gameError = "";
			return text;
		}
		catch ( Exception e )
		{
			if ( e.Message != _gameError ) Log.Warning( "Superuser: the game's adapter couldn't list its settings, so they are left out: " + e.Message );
			_gameError = e.Message;
			return "";
		}
	}

	/// <summary>One of the game's settings by key, or null.</summary>
	public JsonObject GameSetting( SuperuserHost host, string key )
	{
		foreach ( var item in GameSettings( host ) )
			if ( Text( item, "key" ) == key ) return item;
		return null;
	}

	/// <summary>
	/// A game setting as a definition (kind, range, choices), to check a value before it reaches the game's adapter;
	/// null when the adapter describes it in a way that can't be checked.
	/// </summary>
	public static SuperuserSettingDefinition GameDefinition( JsonObject item )
	{
		var key = Text( item, "key" );
		var dot = key.IndexOf( '.' );
		string kind = Text( item, "kind" );
		if ( dot <= 0 ) return null;
		try
		{
			var minimum = Number( item, "min", -SuperuserArgumentParser.MaximumMagnitude );
			var maximum = Number( item, "max", SuperuserArgumentParser.MaximumMagnitude );
			var choices = new List<string>();
			if ( item["choices"] is JsonArray list )
				for ( var i = 0; i < list.Count && i < SuperuserSettingDefinition.MaximumChoices; i++ ) choices.Add( list[i]?.ToString() ?? "" );
			var stand = kind == "bool" ? "false" : kind == "choice" ? (choices.Count > 0 ? choices[0] : "") : kind == "text" ? ""
				: SuperuserArgumentParser.Format( kind == "integer" ? Math.Ceiling( minimum ) : minimum );
			var title = Text( item, "title" ) == "" ? key : Text( item, "title" );
			return new SuperuserSettingDefinition( key.Substring( 0, dot ), key, kind, stand, minimum, maximum, kind == "choice" ? string.Join( ",", choices ) : "",
				"", SuperuserSettingDefinition.SharedSection, title.Length > SuperuserSettingDefinition.MaximumTitleLength ? key : title, "", false );
		}
		catch ( Exception )
		{
			return null;
		}
	}

	// A number field (a JSON number, or text holding one); the fallback when it is missing
	static double Number( JsonObject item, string name, double fallback )
	{
		if ( item[name] is null ) return fallback;
		try
		{
			return item[name].GetValue<double>();
		}
		catch ( Exception )
		{
			var text = Text( item, name );
			return text != "" && SuperuserArgumentParser.IsNumber( text ) ? SuperuserArgumentParser.ReadNumber( text ) : fallback;
		}
	}

	/// <summary>The keys of every setting (modules' and the game's), for the permission keys admin.settings.&lt;key&gt;.</summary>
	public List<string> Keys( SuperuserHost host )
	{
		var keys = new List<string>();
		foreach ( var definition in _registry.Definitions( "" ) )
			if ( definition.Key != SBTrustedList.Key && SBTrainingHost.Visible( definition.Key ) ) keys.Add( definition.Key );
		foreach ( var item in GameSettings( host ) ) keys.Add( Text( item, "key" ) );
		return keys;
	}

	// ---- The menu

	/// <summary>
	/// A page of the settings <c>actor</c> may change: {"count","pages","items":[{"key","title","description","group",
	/// "section","kind","min","max","step","choices","value","default","advanced","overrides":[{"rank","value"}]}]}.
	/// <c>section</c>: "" for all, "settings" for the shared page, or a module's id; <c>search</c> matches key, title or group.
	/// </summary>
	public static JsonObject Page( SuperuserHostState state, string actor, string section, string search, int page )
	{
		var matches = Matching( state, actor, section ?? "", (search ?? "").Trim().ToLowerInvariant() );
		var pages = Math.Max( 1, (matches.Count + PageSize - 1) / PageSize );
		var first = Math.Clamp( page, 0, pages - 1 ) * PageSize;
		var items = new JsonArray();
		for ( var i = first; i < matches.Count && i < first + PageSize; i++ ) items.Add( matches[i] );
		var root = new JsonObject();
		root["count"] = JsonValue.Create( matches.Count );
		root["pages"] = JsonValue.Create( pages );
		root["items"] = items;
		return root;
	}

	/// <summary>Every setting <c>actor</c> may change, at most <c>most</c>, in the same item shape as <see cref="Page"/>.</summary>
	public static JsonArray Visible( SuperuserHostState state, string actor, int most )
	{
		var items = new JsonArray();
		foreach ( var item in Matching( state, actor, "", "" ) )
		{
			if ( items.Count >= most ) break;
			items.Add( item );
		}

		return items;
	}

	public static string Editor( SuperuserHostState state, SuperuserSettingDefinition definition )
	{
		if ( definition is null ) return "";
		foreach ( var instance in state.Modules.Scripts.Active )
		{
			var program = instance.Program;
			if ( instance.Failed || definition.Module != program.Id || !definition.Key.StartsWith( program.Id + "." ) ) continue;
			if ( SBChatLayout.Covers( program, definition.Key.Substring( program.Id.Length + 1 ) ) && instance.Designs?.Active is not null )
				return program.Title == "" ? program.Id : program.Title;
		}
		return "";
	}

	static List<JsonObject> Matching( SuperuserHostState state, string actor, string section, string search )
	{
		var settings = state.Settings;
		var host = SuperuserHost.Find( Game.ActiveScene );
		var matches = new List<JsonObject>();
		if ( state.Resolver is null ) return matches;
		foreach ( var definition in settings._registry.Definitions( "" ) )
		{
			if ( !SBTrainingHost.Visible( definition.Key ) ) continue;
			if ( SuperuserSettingActions.OwnersRefusal( state, actor, definition ) is not null ) continue;
			if ( state.Remote.ForOthers && (definition.Document || !SUNetRemoteRules.Setting( definition.Key, definition.OwnersOnly )) ) continue;
			if ( !SBAssetService.Allowed( state, actor, definition ) ) continue;
			if ( !Shows( state, actor, definition.Key, definition.Title, definition.Group, definition.Section, section, search ) ) continue;
			var item = Item( settings._registry, definition );
			var editor = Editor( state, definition );
			if ( editor != "" ) item["editor"] = JsonValue.Create( editor );
			if ( definition.Key == SuperuserDupePolicy.Excluded ) OfferRanks( state, item );
			else if ( definition.Key == SuperuserDupePolicy.Rule ) item["excluded"] = JsonValue.Create( settings._registry.Value( SuperuserDupePolicy.Excluded ) );
			matches.Add( item );
		}

		var limits = RankLimits( state );
		foreach ( var game in settings.GameSettings( host ) )
		{
			var place = Text( game, "section" ) == "" ? SuperuserSettingDefinition.SharedSection : Text( game, "section" );
			if ( !Shows( state, actor, Text( game, "key" ), Text( game, "title" ), Text( game, "group" ), place, section, search ) ) continue;
			var item = (JsonObject)game.DeepClone();
			item["section"] = JsonValue.Create( place );
			item["advanced"] = JsonValue.Create( false );
			var overrides = new JsonArray();
			var key = Text( game, "key" );
			var noclip = key == SuperuserSettingsFiles.AllowNoclip && Text( game, "kind" ) == "bool" && RankNoclip( state );
			if ( noclip || limits && key.StartsWith( SuperuserSettingsFiles.LimitPrefix ) )
			{
				item["rankRule"] = JsonValue.Create( true );
				if ( noclip ) item["description"] = JsonValue.Create( "Server default for noclip. Ranks > Gameplay can allow it when off or deny it when on. Inherit keeps Sandbox permissions." );
				var files = state.Data.Settings;
				var saved = files.Find( SuperuserSettingsFiles.GameModule );
				var definition = GameDefinition( game );
				if ( saved is not null && saved.HasOverrides( key ) )
					foreach ( var rank in saved.OverrideRanks( key ) )
					{
						var value = files.GameOverride( definition, rank );
						if ( value is not null ) AddOverride( overrides, rank, value );
					}
			}
			item["overrides"] = overrides;
			matches.Add( item );
		}

		return matches;
	}

	// Highest first. Owners are never limited, so there is nothing to exclude them from
	static void OfferRanks( SuperuserHostState state, JsonObject item )
	{
		var groups = state.Data.Ranks.Groups();
		groups.Sort( ( a, b ) => a.Immunity != b.Immunity ? b.Immunity - a.Immunity : string.CompareOrdinal( a.Id, b.Id ) );
		var ids = new List<string>();
		var titles = new List<string>();
		foreach ( var group in groups )
		{
			if ( ids.Count == SuperuserSettingDefinition.MaximumListItems ) break;
			ids.Add( group.Id );
			titles.Add( SuperuserMenuJson.Title( state, group.Id ) );
		}

		item["choices"] = SuperuserJson.TextArray( ids );
		item["labels"] = SuperuserJson.TextArray( titles );
	}

	static bool Shows( SuperuserHostState state, string actor, string key, string title, string group, string place, string section, string search )
	{
		if ( section != "" && place != section ) return false;
		if ( search != "" && !key.Contains( search ) && !title.ToLowerInvariant().Contains( search ) && !group.ToLowerInvariant().Contains( search ) ) return false;
		return state.Resolver.MayChangeSetting( actor, key ).IsAllowed;
	}

	static JsonObject Item( SuperuserSettingRegistry registry, SuperuserSettingDefinition definition )
	{
		var item = new JsonObject();
		item["key"] = JsonValue.Create( definition.Key );
		item["title"] = JsonValue.Create( definition.Title );
		item["description"] = JsonValue.Create( definition.Description );
		item["group"] = JsonValue.Create( definition.Group );
		item["section"] = JsonValue.Create( definition.Section );
		if ( definition.Section != definition.Module ) item["module"] = JsonValue.Create( definition.Module );
		item["kind"] = JsonValue.Create( definition.Kind );
		if ( !string.IsNullOrEmpty( definition.Catalog ) ) item["catalog"] = JsonValue.Create( definition.Catalog );
		if ( definition.Kind == SuperuserSettingDefinition.List )
		{
			if ( definition.ListUI == "rule_list" )
			{
				item["listUI"] = JsonValue.Create( definition.ListUI );
				if ( !string.IsNullOrEmpty( definition.Placeholder ) ) item["placeholder"] = JsonValue.Create( definition.Placeholder );
				if ( !string.IsNullOrEmpty( definition.OnAdd ) ) item["onAdd"] = JsonValue.Create( definition.OnAdd );
				if ( !string.IsNullOrEmpty( definition.OnRemove ) ) item["onRemove"] = JsonValue.Create( definition.OnRemove );
				if ( !string.IsNullOrEmpty( definition.OnReset ) ) item["onReset"] = JsonValue.Create( definition.OnReset );
			}
			else if ( definition.ListUI == "asset_picker" )
			{
				item["listUI"] = JsonValue.Create( definition.ListUI );
				if ( definition.AllowManualId ) item["allowManualId"] = JsonValue.Create( true );
				if ( definition.Picker is not null && definition.Picker.Extended ) item["picker"] = definition.Picker.Presentation();
				if ( !string.IsNullOrEmpty( definition.OnToggle ) ) item["onToggle"] = JsonValue.Create( definition.OnToggle );
				if ( !string.IsNullOrEmpty( definition.OnClear ) ) item["onClear"] = JsonValue.Create( definition.OnClear );
			}
		}
		item["min"] = JsonValue.Create( definition.Minimum );
		item["max"] = JsonValue.Create( definition.Maximum );
		item["step"] = JsonValue.Create( definition.Step );
		item["choices"] = SuperuserJson.TextArray( definition.Choices );
		item["value"] = JsonValue.Create( registry.Value( definition.Key ) );
		item["default"] = JsonValue.Create( definition.Default );
		item["advanced"] = JsonValue.Create( definition.Advanced );
		if ( definition.Inverted ) item["inverted"] = JsonValue.Create( true );
		if ( definition.Document ) item["document"] = JsonValue.Create( true );
		var overrides = new JsonArray();
		var ranks = registry.Overrides( definition.Key );
		var names = ranks.Keys.ToList();
		names.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		foreach ( var rank in names ) AddOverride( overrides, rank, ranks[rank] );
		item["overrides"] = overrides;
		return item;
	}

	static void AddOverride( JsonArray overrides, string rank, string value )
	{
		var entry = new JsonObject();
		entry["rank"] = JsonValue.Create( rank );
		entry["value"] = JsonValue.Create( value );
		overrides.Add( entry );
	}

	/// <summary>A text field of a game setting, "" when missing or not text.</summary>
	public static string Text( JsonObject item, string name )
	{
		try
		{
			return item[name] is JsonValue ? item[name].ToString() : "";
		}
		catch ( Exception )
		{
			return "";
		}
	}
}
