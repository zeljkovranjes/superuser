/// <summary>Only an actual server owner can inspect their own sample, or enable a discovered property.</summary>
public sealed class SBPublicSharing
{
	public SBPublicPolicy Policy = new SBPublicPolicy();
	readonly SBWindowLimit _requests = new SBWindowLimit( 12, 5 );
	SuperuserHostState _state;

	public void Open( SuperuserHostState state )
	{
		if ( _state == state && Policy.Game == Game.Ident ) return;
		_state = state;
		Policy.Open( state.Store, Game.Ident, SuperuserHostState.Now() );
	}

	static JsonObject Reply( string error, JsonArray rows )
	{
		var reply = new JsonObject();
		reply["game"] = JsonValue.Create( SBChatText.Clean( Game.Ident ?? "", 128 ) );
		reply["error"] = JsonValue.Create( error );
		reply["rows"] = rows ?? new JsonArray();
		return reply;
	}

	static void Add( JsonArray rows, string key, string kind, bool enabled, string example )
	{
		var at = key.IndexOf( '.' );
		var source = at < 0 ? "Game integration" : key.Substring( 0, at );
		if ( source.Length > 9 && source.EndsWith( "Component" ) ) source = source.Substring( 0, source.Length - 9 );
		var item = new JsonObject();
		item["key"] = JsonValue.Create( key );
		item["kind"] = JsonValue.Create( kind );
		item["label"] = JsonValue.Create( SBPublicCatalog.Label( key.Substring( at + 1 ) ) );
		item["enabled"] = JsonValue.Create( enabled );
		item["source"] = JsonValue.Create( source );
		item["example"] = JsonValue.Create( SBChatText.Clean( example ?? "", 64 ) );
		item["sensitive"] = JsonValue.Create( SBPublicPolicy.Sensitive( key ) );
		rows.Add( item );
	}

	static Dictionary<string, string> Discover( GameObject body, Connection caller )
	{
		var fields = new Dictionary<string, string>();
		if ( !body.IsValid() || body.Network.Owner != caller || !body.Active ) return fields;
		var scanned = 0;
		foreach ( var component in body.Components.GetAll<Component>( FindMode.Enabled | FindMode.InSelf ) )
		{
			if ( ++scanned > 24 ) break;
			var name = component.ToString();
			if ( !component.Active || !SBPublicPolicy.Safe( name ) ) continue;
			var count = 0;
			foreach ( var property in TypeLibrary.GetPropertyDescriptions( component, false ) )
			{
				if ( ++count > 80 ) break;
				var field = SBPublicPolicy.Scalar( property.ToString() );
				if ( field is null ) continue;
				var key = name + "." + field;
				if ( fields.ContainsKey( key ) ) continue;
				var scalar = SBMenuProperty.Scalar( TypeLibrary.GetPropertyValue( component, field ) );
				if ( scalar is null ) continue;
				fields[key] = scalar;
				if ( fields.Count == 80 ) return fields;
			}
		}
		return fields;
	}

	public static JsonObject Request( SuperuserHost host, Connection caller, string action, string key )
	{
		var state = host?.State;
		var actor = caller is null ? null : SuperuserHostState.PlayerId( caller );
		if ( !SuperuserHost.IsHostMachine() || state?.IsReady != true || actor is null || state.FindPlayer( actor ) != caller
			|| !SBPublicPolicy.Owner( state.Resolver, actor ) ) return Reply( "Server owner required.", null );
		if ( !SBPublicPolicy.ValidGame( Game.Ident ) ) return Reply( "Unknown game.", null );
		if ( action == "list" ? key != "" : (action != "allow" && action != "deny") || !SBPublicPolicy.Path( key ) ) return Reply( "Invalid sharing request.", null );
		var hub = SBHub.Ensure( host );
		var samples = hub.PublicSamples ??= new SBPublicSamples();
		var sharing = samples.Sharing;
		if ( !sharing._requests.Allow( RealTime.NowDouble ) ) return Reply( "Try again in a moment.", null );
		sharing.Open( state );
		var policy = sharing.Policy;
		var body = host.Adapter?.Body( caller ) ?? SBHudGeneric.Body( host.Scene, caller );
		var fields = Discover( body, caller );
		if ( action != "list" )
		{
			if ( action == "allow" && !fields.ContainsKey( key ) ) return Reply( "Property unavailable.", null );
			var audit = Guid.NewGuid().ToString();
			var summary = Game.Ident + " " + action + " " + key;
			System.Func<bool> record = () =>
			{
				var intent = state.Audit( audit, SuperuserAuditStage.Intent, actor, caller.DisplayName, "sharing", summary, null, "", "" );
				if ( intent is null ) return false;
				state.Journal.Begin( intent );
				return true;
			};
			System.Action<string> outcome = result =>
				state.Journal.End( state.Store, state.Audit( audit, SuperuserAuditStage.Outcome, actor, caller.DisplayName, "sharing", summary, null, result == "" ? "success" : "failed", result ) );
			var error = policy.Change( state.Store, key, action == "allow", record, outcome );
			if ( error != "" ) return Reply( error, null );
			samples.Dirty = true;
		}
		var rows = new JsonArray();
		var game = host.Adapter?.ScriptRoster() ?? new SBRosterGame();
		var sample = new SBPublicRow();
		var keys = new SBPublicKeys();
		keys.All();
		game.Collect( host.Scene );
		game.PublicRead( host, caller, body, sample, keys );
		foreach ( var name in game.PublicKeys() )
		{
			var slot = SBPublicRow.Index( name );
			var value = slot >= 0 && sample.Numbers[slot] != 0 ? (sample.Numbers[slot] - 1).ToString() : sample.Values.ContainsKey( name ) ? sample.Values[name] : "";
			Add( rows, name, "integration", true, value );
		}
		foreach ( var path in policy.Paths )
		{
			var found = fields.ContainsKey( path );
			Add( rows, path, found ? "property" : "missing", true, found ? fields[path] : "" );
		}
		foreach ( var path in fields.Keys )
		{
			if ( rows.Count >= 96 ) break;
			if ( !policy.Paths.Contains( path ) ) Add( rows, path, "property", false, fields[path] );
		}
		return Reply( "", rows );
	}
}
