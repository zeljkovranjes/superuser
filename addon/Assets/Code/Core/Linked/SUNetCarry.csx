/// <summary>
/// What travels with the next upload besides changes: results of remote commands, this server's profile and details, and the
/// messages of panels. Taken by one upload at a time; one that got no answer puts everything back, in order.
/// </summary>
public sealed class SUNetCarry
{
	static readonly string[] Names = new string[] { "acks", "asks", "shows", "heard", "closed" };

	Dictionary<string, List<JsonNode>> _waiting = new Dictionary<string, List<JsonNode>>();
	Dictionary<string, List<JsonNode>> _flying = new Dictionary<string, List<JsonNode>>();
	string _profile;
	string _details;
	string _flyingProfile;
	string _flyingDetails;

	public bool Any
	{
		get
		{
			if ( _profile is not null || _details is not null ) return true;
			foreach ( var list in _waiting.Values )
				if ( list.Count > 0 ) return true;
			return false;
		}
	}

	/// <summary>Something waits, or is on its way without an answer yet.</summary>
	public bool Busy => Any || _flying.Count > 0;

	void Add( string name, JsonNode node )
	{
		if ( !_waiting.ContainsKey( name ) ) _waiting[name] = new List<JsonNode>();
		_waiting[name].Add( node );
	}

	static JsonArray Pair( string first, JsonNode second )
	{
		var pair = new JsonArray();
		pair.Add( JsonValue.Create( first ) );
		pair.Add( second );
		return pair;
	}

	/// <summary>running, succeeded or failed, with a sentence.</summary>
	public void Ack( string command, string status, string message )
	{
		var row = Pair( command, JsonValue.Create( status ) );
		var text = message ?? "";
		row.Add( JsonValue.Create( text.Length > 512 ? text.Substring( 0, 512 ) : text ) );
		Add( "acks", row );
	}

	/// <summary>A panel message to the server someone here looks at.</summary>
	public void Ask( string view, string body ) => Add( "asks", Pair( view, JsonValue.Create( body ) ) );

	/// <summary>A panel message to the server someone looks from.</summary>
	public void Show( string view, string body ) => Add( "shows", Pair( view, JsonValue.Create( body ) ) );

	public void Heard( string view, long number ) => Add( "heard", Pair( view, JsonValue.Create( number ) ) );
	public void Closed( string view ) => Add( "closed", JsonValue.Create( view ) );
	public void Profile( string json ) => _profile = json;
	public void Details( string json ) => _details = json;

	/// <summary>Moves what waits into <paramref name="batch"/>, at most about <paramref name="room"/> characters of messages (always one).</summary>
	public void Take( JsonObject batch, int room )
	{
		if ( _profile is not null ) batch["profile"] = JsonNode.Parse( _profile );
		if ( _details is not null ) batch["details"] = JsonNode.Parse( _details );
		_flyingProfile = _profile;
		_flyingDetails = _details;
		_profile = null;
		_details = null;
		var used = 0;
		foreach ( var name in Names )
		{
			if ( !_waiting.ContainsKey( name ) || _waiting[name].Count == 0 ) continue;
			var list = _waiting[name];
			var sent = new JsonArray();
			var taken = 0;
			while ( taken < list.Count && taken < 48 )
			{
				var length = list[taken].ToJsonString().Length;
				if ( used > 0 && used + length > room ) break;
				used += length;
				sent.Add( list[taken].DeepClone() );
				taken++;
			}
			if ( taken == 0 ) continue;
			_flying[name] = list.GetRange( 0, taken );
			list.RemoveRange( 0, taken );
			batch[name] = sent;
		}
	}

	/// <summary>The upload was applied.</summary>
	public void Landed()
	{
		_flying.Clear();
		_flyingProfile = null;
		_flyingDetails = null;
	}

	/// <summary>The upload got no answer: everything goes again, before what came since.</summary>
	public void Lost()
	{
		foreach ( var name in _flying.Keys )
		{
			if ( !_waiting.ContainsKey( name ) ) _waiting[name] = new List<JsonNode>();
			_waiting[name].InsertRange( 0, _flying[name] );
		}
		_profile ??= _flyingProfile;
		_details ??= _flyingDetails;
		Landed();
	}

	/// <summary>Drops the messages of a panel that closed.</summary>
	public void Forget( string view )
	{
		foreach ( var name in new string[] { "asks", "shows", "heard" } )
		{
			if ( !_waiting.ContainsKey( name ) ) continue;
			var list = _waiting[name];
			for ( var i = list.Count - 1; i >= 0; i-- )
				if ( SUNetJson.TextOf( list[i][0] ) == view ) list.RemoveAt( i );
		}
	}
}
