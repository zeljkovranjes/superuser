/// <summary>Sends messages about the network to the server this player is on, whatever server the menu shows.</summary>
public static class SUNetAsk
{
	const float ListSeconds = 10f;

	public static void Send( JsonObject json )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || Connection.Local is null ) return;
		if ( host.State is not null ) host.State.Menu.Ask( host.State, host, Connection.Local, json.ToJsonString() );
		else host.MenuAsk( json.ToJsonString() );
	}

	/// <summary>Keeps the live server list coming while a panel shows it; call it as often as you like.</summary>
	public static void List( Sandbox.UI.Panel panel )
	{
		var root = SuperuserMenuSections.Root( panel );
		if ( root is null || RealTime.Now - root.ListAskedAt < ListSeconds ) return;
		root.ListAskedAt = RealTime.Now;
		var json = new JsonObject();
		json["op"] = JsonValue.Create( "remote" );
		json["act"] = JsonValue.Create( "list" );
		Send( json );
	}

	/// <summary>Cancels a command that hasn't run, or ends a remote session.</summary>
	public static void Stop( string what, string id )
	{
		var json = new JsonObject();
		json["op"] = JsonValue.Create( "remote" );
		json["act"] = JsonValue.Create( what );
		json["id"] = JsonValue.Create( id );
		Send( json );
	}
}
