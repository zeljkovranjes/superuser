/// <summary>Export revisions are cached. Enabled host services are always checked live.</summary>
public sealed class SBAddons
{
	public List<string> Features = new List<string>();
	public List<string> Pins = new List<string>();
	Dictionary<string, string> _events = new Dictionary<string, string>();
	SuperuserHost _host;
	float _next;

	static readonly SBAddonRegistry Providers = new SBAddonRegistry();

	// Only trusted host addons can supply these callbacks. No callback or provider enters the VM.
	public static void Register( string ident, object provider, System.Func<bool> active )
	{
		if ( SuperuserHost.IsHostMachine() ) Providers.Register( ident, provider, active );
	}

	public static void Unregister( string ident, object provider )
	{
		Providers.Unregister( ident, provider );
	}

	public static bool Owns( string ident, object provider ) => Providers.Owns( ident, provider );

	public static bool IsActive( string ident )
	{
		if ( !SuperuserHost.IsHostMachine() || Game.ActiveScene is null ) return false;
		if ( Providers.Registered( ident ) ) return Providers.IsActive( ident );
		foreach ( var marker in Game.ActiveScene.GetAllComponents<SBAddonMarker>() )
			if ( marker.Ident == ident && marker.Present() ) return true;
		return false;
	}

	public static string LiveProblem( SBProgram program )
	{
		if ( program.Game != "" && !string.Equals( program.Game, Game.Ident, System.StringComparison.OrdinalIgnoreCase ) )
			return "This module requires " + program.Game + ".";
		if ( program.RequiredAddons.Count == 0 && !program.NeedsAppearance ) return "";
		System.Func<string, bool> active = ident => IsActive( ident );
		System.Func<string, bool> appearance = ident => SBAppearance.Available( ident );
		return SBRequirements.AddonProblem( program, active, appearance );
	}

	// Owner preflight sees the server's current enabled addons, not the client's library or a mounted manifest.
	public List<string> ActiveFeatures()
	{
		var result = new List<string>( Features );
		foreach ( var ident in Providers.Idents )
		{
			if ( !Providers.IsActive( ident ) ) continue;
			result.Add( "addon:" + ident );
			if ( SBAppearance.Available( ident ) ) result.Add( "appearance:" + ident );
		}
		foreach ( var marker in _host.Scene.GetAllComponents<SBAddonMarker>() )
		{
			if ( !marker.Present() || Providers.Registered( marker.Ident ) ) continue;
			var feature = "addon:" + marker.Ident;
			if ( !result.Contains( feature ) ) result.Add( feature );
		}
		return result;
	}

	public void Add( string pin, string binding )
	{
		if ( _events.Count >= 512 || !SBRequirements.IsPin( pin ) || _events.ContainsKey( pin ) ) return;
		_events.Add( pin, binding );
		Pins.Add( pin );
	}

	public static SBAddons Get( SuperuserHost host, bool refresh )
	{
		var runtime = host.State.Modules.Scripts;
		var inventory = runtime.Inventory;
		if ( inventory is not null && inventory._host == host && (!refresh || RealTime.Now < inventory._next) ) return inventory;
		inventory = new SBAddons();
		inventory._host = host;
		inventory._next = RealTime.Now + 5f;
		inventory.Features.Add( "game:" + (Game.Ident ?? "").ToLowerInvariant() );
		if ( host.State.Dispatcher.Find( "gag" )?.Disabled == false ) inventory.Features.Add( "gag" );
		if ( host.Adapter is not null ) host.Adapter.ScriptExports( inventory );
		inventory.Pins.Sort();
		runtime.Inventory = inventory;
		return inventory;
	}

	public static string Problem( SBProgram program, bool author )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null ) return "No active server.";
		var inventory = Get( host, true );
		return SBRequirements.Problem( program, program.RequiredAddons.Count == 0 ? inventory.Features : inventory.ActiveFeatures(), inventory.Pins, author );
	}

	public static SBValue Call( SBInstance instance, string name, string pin )
	{
		if ( name == "addons.is_installed" ) return SBDataValue.Bool( IsActive( pin ) );
		var inventory = instance.State.Modules.Scripts.Inventory;
		if ( inventory is null || !instance.Program.Addons.ContainsKey( pin ) || !inventory._events.ContainsKey( pin ) ) return SBDataValue.Bool( false );
		if ( name == "addons.available" || name == "addons.require" ) return SBDataValue.Bool( true );
		var binding = inventory._events[pin];
		if ( binding.StartsWith( "tool/" ) ) return SBDataValue.Bool( instance.EventTool != "" && binding == "tool/" + instance.EventTool );
		return SBDataValue.Bool( instance.EventAsset != "" && binding == "weapon/" + instance.EventAsset );
	}

	// A published addon can name its public predicates and give them its release version. A manifest
	// cannot invent tools, load code, request filesystem paths, or replace an existing binding.
	public void Manifests()
	{
		HashSet<string> mounted = null;
		Dictionary<string, string> releases = null;
		foreach ( var path in FileSystem.Mounted.FindFile( "sbreen/addons", "*.json", false ).Take( 48 ) )
		{
			if ( path.Length > 53 || !path.EndsWith( ".json" ) || !SuperuserKey.IsValid( path.Substring( 0, path.Length - 5 ) ) ) continue;
			var file = "sbreen/addons/" + path;
			try
			{
				if ( FileSystem.Mounted.FileSize( file ) > 8192 ) continue;
				var manifest = SuperuserJson.Parse( FileSystem.Mounted.ReadAllText( file ) );
				var id = SuperuserJson.Text( manifest, "id", 48, "addon" );
				var version = SuperuserJson.Text( manifest, "version", 32, "addon" );
				if ( path != id + ".json" || !SBRegistryWire.Version( version ) ) continue;
				var exports = SuperuserJson.Object( manifest, "exports", "addon" );
				if ( exports.Count == 0 || exports.Count > 32 ) continue;
				var map = Json.Deserialize<Dictionary<string, string>>( exports.ToJsonString() );
				mounted ??= new HashSet<string>( _events.Values );
				releases ??= new Dictionary<string, string>();
				var release = id + "@" + version;
				foreach ( var key in map.Keys )
				{
					var binding = map[key];
					if ( !SuperuserKey.IsValid( key ) || string.IsNullOrEmpty( binding ) || !mounted.Contains( binding ) ) continue;
					var name = id + "/" + key;
					if ( (id == "tool" || id == "weapon") && name != binding ) continue;
					var pin = name + "@" + version;
					if ( pin.Length > 160 ) continue;
					Add( pin, binding );
					Add( release, "" );
					if ( !releases.ContainsKey( binding ) ) releases[binding] = release;
					else if ( releases[binding] != release ) releases[binding] = "";
				}
			}
			catch ( Exception e ) { Log.Warning( "Superuser: invalid addon metadata in " + path + ": " + e.Message ); }
		}

		// Only an unambiguous declaration can supply the release for a raw tool or prefab name.
		// Named exports remain usable when two addons declare predicates for the same event.
		if ( releases is null ) return;
		foreach ( var binding in releases.Keys )
		{
			var release = releases[binding];
			if ( release != "" ) Add( binding + release.Substring( release.IndexOf( '@' ) ), binding );
		}
	}
}
