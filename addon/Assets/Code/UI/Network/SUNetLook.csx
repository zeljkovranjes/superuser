/// <summary>A quick look at another server while its drawer is open.</summary>
public sealed class SUNetLook
{
	const float HereSeconds = 10f;

	public string View { get; private set; } = Guid.NewGuid().ToString( "N" );
	public string Server { get; private set; }
	public string Refused { get; private set; } = "";
	/// <summary>{"players","modules","maps"}; null until they arrive.</summary>
	public JsonObject Details { get; private set; }
	float _keptAt = -100f;
	bool _opened;

	public SUNetLook( string server )
	{
		Server = server;
	}

	/// <summary>Opens the look, then says every few seconds that someone still looks.</summary>
	public void Keep()
	{
		if ( RealTime.Now - _keptAt < HereSeconds ) return;
		_keptAt = RealTime.Now;
		var json = About( _opened ? "here" : "open" );
		_opened = true;
		json["server"] = JsonValue.Create( Server );
		json["sections"] = JsonValue.Create( "inspect" );
		SUNetAsk.Send( json );
	}

	public void Close()
	{
		if ( _opened ) SUNetAsk.Send( About( "close" ) );
	}

	JsonObject About( string act )
	{
		var json = new JsonObject();
		json["op"] = JsonValue.Create( "remote" );
		json["act"] = JsonValue.Create( act );
		json["view"] = JsonValue.Create( View );
		return json;
	}

	/// <summary>A message of the host about a view; true when it was this one's.</summary>
	public bool Take( JsonObject message )
	{
		if ( SUNetJson.Text( message, "view" ) != View ) return false;
		if ( message.ContainsKey( "refused" ) ) Refused = SUNetJson.Text( message, "refused" );
		if ( message.ContainsKey( "live" ) && SuperuserRemoteReply.Parse( SUNetJson.Text( message, "live" ) ) is JsonObject live
			&& SuperuserRemoteReply.Field( live, "details" ) is JsonObject details ) Details = details;
		return true;
	}
}
