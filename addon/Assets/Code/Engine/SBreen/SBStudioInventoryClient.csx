/// <summary>Per-Studio cache. No subscriptions, idle timers or client work while the editor isn't asking for names.</summary>
public sealed class SBStudioInventoryClient
{
	public const string GameSources = "weapons entities tools actions panels spawn context events teams properties maps sounds models materials ranks permissions commands settings exports games addons languages channels";
	Dictionary<string, SBStudioInventoryAssets> _assets = new Dictionary<string, SBStudioInventoryAssets>();
	Dictionary<string, SBStudioInventoryPage> _pages = new Dictionary<string, SBStudioInventoryPage>();
	SuperuserMenuData _data;
	SBHub _hub;
	SuperuserHost _host;
	int _catalog;
	int _settings;
	int _views;
	int _revision;
	int _epoch;
	string _ranks;
	float _next;

	public SBStudioInventoryClient( SuperuserMenuData data ) { _data = data; }

	public void Clear()
	{
		_epoch++;
		_pages.Clear();
		_assets.Clear();
		_hub = null;
		_host = null;
	}

	public static bool Live( string group ) => group == "game.weapons" || group == "game.entities" || group == "game.tools" || group == "game.actions"
		|| group == "game.panels" || group == "game.spawn" || group == "game.context" || group == "game.events" || group == "game.teams" || group == "game.maps" || group == "game.properties";

	public static bool Provides( string group ) => SBStudioInventoryPage.Remote( group ) || Live( group ) || group == "game.models"
		|| group == "game.sounds" || group == "game.materials" || group == "game.languages" || group == "game.games";

	bool Changed()
	{
		if ( _hub is null || !_hub.IsValid() || _host is null || !_host.IsValid() )
		{
			Clear();
			_hub = SBHub.Find();
			_host = SuperuserHost.Find( Game.ActiveScene );
			if ( _host is null || _hub is null ) return true;
		}
		if ( _catalog == _hub.CatalogVersion && _settings == _data.SettingsVersion && _views == _data.ViewVersion && _ranks == _host.Ranks ) return false;
		if ( _catalog != _hub.CatalogVersion ) _assets.Clear();
		_catalog = _hub.CatalogVersion;
		_settings = _data.SettingsVersion;
		_views = _data.ViewVersion;
		_ranks = _host.Ranks;
		_epoch++;
		_pages.Clear();
		return true;
	}

	public bool Stale( string group )
	{
		if ( Changed() ) return true;
		if ( !Live( group ) ) return false;
		var inventory = _hub.Menus.Inventory;
		inventory.List( _hub.Scene, group.Substring( 5 ) );
		return _revision != inventory.Revision;
	}

	// null means the previous transfer or a local scan is still in progress. Only the consumer's current query is polled.
	public SBStudioInventoryPage Read( string group, string query, int index, string module )
	{
		Changed();
		if ( !_data.IsOwner() || _hub is null || _host is null )
			return new SBStudioInventoryPage( group, query, index ) { Error = SuperuserLocale.Text( "Host inventory is unavailable." ) };
		if ( !SBParser.IsId( module ) ) module = "";
		var key = group + ":" + module + ":" + index + ":" + query;
		if ( Live( group ) )
		{
			var inventory = _hub.Menus.Inventory;
			var items = inventory.List( _hub.Scene, group.Substring( 5 ) );
			if ( inventory.Revision != _revision ) { _revision = inventory.Revision; _pages.Clear(); }
			if ( _pages.ContainsKey( key ) ) return _pages[key];
			var current = new SBStudioInventoryPage( group, query, index );
			current.Filter( items );
			return Store( key, current );
		}
		if ( _pages.ContainsKey( key ) )
		{
			var cached = _pages[key];
			if ( cached.Error != "" ) _pages.Remove( key );
			return cached;
		}
		if ( SBStudioInventoryPage.Remote( group ) )
		{
			if ( RealTime.Now >= _next && !SBClient.Busy() ) Ask( key, group, query, index, module );
			return null;
		}
		if ( group != "game.games" && group != "game.languages" )
		{
			if ( !_assets.ContainsKey( group ) ) _assets[group] = new SBStudioInventoryAssets( group );
			if ( !_assets[group].Advance() ) return null;
		}
		var page = new SBStudioInventoryPage( group, query, index );
		if ( group == "game.games" ) page.Add( Game.Ident, true );
		else if ( group == "game.languages" ) page.Filter( SuperuserLocale.Codes() );
		else page.Filter( _assets[group].Names );
		return Store( key, page );
	}

	SBStudioInventoryPage Store( string key, SBStudioInventoryPage page )
	{
		if ( _pages.Count >= 32 ) _pages.Clear();
		_pages[key] = page;
		return page;
	}

	void Ask( string key, string group, string query, int index, string module )
	{
		var epoch = _epoch;
		var input = new JsonObject();
		input["source"] = JsonValue.Create( group );
		input["module"] = JsonValue.Create( module );
		input["query"] = JsonValue.Create( query );
		input["page"] = JsonValue.Create( index );
		_next = RealTime.Now + 0.25f;
		System.Action<string> receive = text =>
		{
			if ( epoch != _epoch || !_data.IsOwner() ) return;
			var result = SuperuserJson.Parse( text );
			var page = new SBStudioInventoryPage( group, query, index );
			page.Error = SuperuserMenuHostRows.Text( result, "error" );
			if ( page.Error == "" )
			{
				page.Total = SuperuserMenuHostRows.Int( result, "total" );
				page.Values = SuperuserJson.Texts( result, "names", SBStudioInventoryPage.Size, 256, "Studio" );
				var help = result["help"] as JsonObject;
				foreach ( var value in page.Values ) if ( help.ContainsKey( value ) ) page.Describe( value, SuperuserMenuHostRows.Text( help, value ) );
			}
			Store( key, page );
		};
		SBClient.Send( "inventory", input.ToJsonString(), receive );
	}
}
