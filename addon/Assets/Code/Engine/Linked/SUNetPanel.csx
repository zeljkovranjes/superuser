/// <summary>
/// Someone on another server who looks at this one: the menu of a staff member who isn't here. It gets the same parts and pages
/// as a menu on this server, built with their rank here, so this server decides what they see. Only the open sections are sent, and
/// only what changed. Who looks isn't proven before a Steam sign-in, so whatever no other server should hold is left out
/// (<see cref="SUNetRemoteRules"/>).
/// </summary>
public sealed class SUNetPanel
{
	public string View { get; private set; }
	public string SteamId { get; private set; }
	public string Sections { get; set; } = "";
	/// <summary>The last message of theirs taken in.</summary>
	public long Heard { get; set; }

	SuperuserMenuSubscriber _subscriber;
	double _pushAt;
	bool _refused;

	public SUNetPanel( string view, string steamId )
	{
		View = view;
		SteamId = steamId;
		_subscriber = new SuperuserMenuSubscriber( null, steamId );
	}

	bool Open( string section ) => ("," + Sections + ",").Contains( "," + section + "," );

	/// <summary>Whether they only want the quick look, which needs no menu parts.</summary>
	bool QuickLook => Sections == "inspect";

	/// <summary>What changed since they last got it, at most every <paramref name="seconds"/>.</summary>
	public void Push( SuperuserHostState state, SuperuserHost host, SUNetCarry carry, double now, double seconds )
	{
		if ( now < _pushAt || QuickLook ) return;
		_pushAt = now + seconds;
		if ( !state.IsStaff( SteamId ) )
		{
			if ( !_refused ) carry.Show( View, SuperuserMenuParts.Revoked() );
			_refused = true;
			_subscriber = new SuperuserMenuSubscriber( null, SteamId );
			return;
		}
		_refused = false;
		var message = SuperuserMenuParts.ForPanel( state, host, state.Menu, _subscriber, Open( "home" ), Open( "settings" ) || Open( "server" ) );
		if ( message is null ) return;
		// Settings of a server with many modules are large: each part is a message of its own then
		if ( message.Length <= SUNetSync.PieceSize * 8 ) carry.Show( View, message );
		else
			for ( var i = 0; i < _subscriber.PendingCount; i++ ) carry.Show( View, _subscriber.PendingMessage( i ) );
		_subscriber.Commit();
	}

	/// <summary>A message of their menu.</summary>
	public void Take( SuperuserHostState state, SuperuserHost host, SUNetCarry carry, string text )
	{
		var request = SuperuserMenuRequest.Parse( text );
		if ( request is null || !state.IsStaff( SteamId ) ) return;
		if ( request.Op == "hello" )
		{
			_subscriber = new SuperuserMenuSubscriber( null, SteamId );
			_pushAt = 0.0;
			return;
		}
		if ( request.Op != "page" ) return;
		JsonObject answer;
		try
		{
			answer = SUNetRemoteRules.List( request.List ) ? SuperuserMenuLists.Answer( state, host, state.Menu, null, SteamId, request ) : SuperuserMenuLists.Failed( SUNetRemoteRules.NotRemote + "." );
		}
		catch ( Exception e )
		{
			Log.Warning( $"Superuser: the list '{request.List}' for another server failed: {e.Message}" );
			answer = SuperuserMenuLists.Failed( "The server couldn't make that list: " + e.Message );
		}
		answer["op"] = JsonValue.Create( "page" );
		answer["id"] = JsonValue.Create( request.Id );
		answer["version"] = JsonValue.Create( state.Menu.Version( request.List ) );
		var made = answer.ToJsonString();
		if ( made.Length > SuperuserMenuHost.MaximumMessage )
		{
			var refused = SuperuserMenuLists.Failed( "That page is too large to send." );
			refused["op"] = JsonValue.Create( "page" );
			refused["id"] = JsonValue.Create( request.Id );
			made = refused.ToJsonString();
		}
		carry.Show( View, made );
	}
}
