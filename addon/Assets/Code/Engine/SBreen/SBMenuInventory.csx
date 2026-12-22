/// <summary>Only public, mounted, client-side objects and identifiers. Never send the scan to a server or fetch packages.</summary>
public sealed class SBMenuInventory
{
	Dictionary<string, List<string>> _cache = new Dictionary<string, List<string>>();
	Dictionary<string, double> _expires = new Dictionary<string, double>();
	HashSet<string> _seen = new HashSet<string>();
	List<string> _items = new List<string>();
	Scene _scene;
	public int Revision;

	public void Add( string value )
	{
		if ( _items.Count >= 512 || string.IsNullOrWhiteSpace( value ) || value.Length > 160 || value.Contains( "<" ) || value.Contains( ">" )
			|| value.Contains( ":/" ) || value.Contains( "\\" ) || value.Contains( ".." ) || SuperuserPrefixTemplate.HasControl( value ) || !_seen.Add( value ) ) return;
		_items.Add( value );
	}

	public bool Highlight( Scene scene, string name )
	{
		var hub = SBHub.Find();
		return hub is not null && hub.Scene == scene && hub.Menus.Panels.Highlight( scene, name );
	}

	public List<string> List( Scene scene, string area )
	{
		if ( scene is null || scene != Game.ActiveScene || !SBGuiSurface.In( area, "panels weapons entities tools actions spawn context events teams maps properties" ) ) return new List<string>();
		if ( scene != _scene ) { _scene = scene; _cache.Clear(); _expires.Clear(); }
		if ( _cache.ContainsKey( area ) && _expires[area] > RealTime.NowDouble ) return _cache[area];
		var adapter = SuperuserHost.Find( scene )?.Adapter;
		_seen.Clear();
		_items.Clear();
		if ( area == "panels" )
		{
			var hub = SBHub.Find();
			if ( hub is not null ) hub.Menus.Panels.Inspect( scene, adapter, this, null );
			if ( Sandbox.Platform.Chat.Enabled ) Add( "chat" );
		}
		if ( area == "weapons" ) foreach ( var weapon in scene.GetAllComponents<BaseCombatWeapon>().Take( 512 ) )
		{
			if ( weapon.GameObject.IsDestroyed || (weapon.GameObject.Flags & GameObjectFlags.Hidden) != (GameObjectFlags)0 ) continue;
			Add( string.IsNullOrEmpty( weapon.GameObject.PrefabInstanceSource ) ? weapon.GameObject.Name : weapon.GameObject.PrefabInstanceSource );
		}
		if ( area == "weapons" ) foreach ( var pack in scene.GetAllComponents<BaseInventoryComponent>().Take( 64 ) )
		{
			if ( pack.Network.Owner != Connection.Local ) continue;
			foreach ( var item in pack.Items.Take( 64 ) )
				if ( item is BaseCombatWeapon ) Add( string.IsNullOrEmpty( item.GameObject.PrefabInstanceSource ) ? item.GameObject.Name : item.GameObject.PrefabInstanceSource );
		}
		if ( area == "actions" ) foreach ( var action in Input.GetActions().Take( 512 ) ) Add( action.Name );
		if ( area == "events" )
		{
			foreach ( var name in new string[] { "start", "join", "leave", "player.use", "chat.typing", "game.state" } )
				if ( SBCatalog.Find( name )?.Context == "event" ) Add( name );
		}
		if ( area == "maps" )
		{
			foreach ( var map in scene.GetAllComponents<MapInstance>().Take( 64 ) ) Add( map.MapName );
			foreach ( var path in FileSystem.Mounted.FindFile( "maps", "*.vmap_c", true ).Take( 256 ) ) Add( path );
		}
		if ( area == "teams" || area == "entities" ) Objects( scene, area );
		if ( area == "properties" ) SBMenuProperty.Discover( scene, this );
		if ( adapter.IsValid() ) adapter.ScriptInventory( area, this );
		_items.Sort();
		_expires[area] = RealTime.NowDouble + 2.0;
		if ( !_cache.ContainsKey( area ) || !_cache[area].SequenceEqual( _items ) )
		{
			Revision++;
			_cache[area] = new List<string>( _items );
		}
		return _cache[area];
	}

	void Objects( Scene scene, string area )
	{
		var seen = 0;
		foreach ( var obj in scene.GetAllObjects( false ) )
		{
			if ( ++seen > 4096 || _items.Count >= 512 ) break;
			if ( obj.IsDestroyed || !obj.Active || (obj.Flags & GameObjectFlags.Hidden) != (GameObjectFlags)0 || obj.Name.StartsWith( "Superuser" ) ) continue;
			if ( area == "teams" )
			{
				foreach ( var key in obj.Tags.TryGetAll() )
					if ( (key.StartsWith( "team-" ) || key.StartsWith( "team_" )) && SBParser.IsId( key.Substring( 5 ) ) ) Add( key.Substring( 5 ) );
			}
			else if ( obj.IsRoot && obj.Components.Get<PlayerController>() is null ) Add( string.IsNullOrEmpty( obj.PrefabInstanceSource ) ? obj.Name : obj.PrefabInstanceSource );
		}
	}
}
