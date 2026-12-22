/// <summary>
/// A complete Superuser addon. Players thank each other with /commend. Staff get a page with the most thanked players,
/// a tab on every profile, a card on Home and an action on players. It keeps its own file, answers requests from
/// players' machines, warns for a staff member, leaves a staff note by itself, and offers a function and an event to
/// sBreen modules.
/// </summary>
public sealed class CommendModule : SuperuserModule
{
	public const string Give = "commend.give";
	public const string View = "commend.view";
	public const string Clear = "commend.clear";
	const string Goal = "commend.goal";
	const string Wait = "commend.wait";
	const string File = "counts";
	const float SaveSeconds = 10f;

	Dictionary<string, int> _counts = new Dictionary<string, int>();
	Dictionary<string, float> _gaveAt = new Dictionary<string, float>();
	bool _unsaved;
	float _savedAt;

	public override string Id() => "commend";
	public override string Title() => "Commendations";
	public override string Description() => "Players thank each other, and staff see who helps.";
	public override string Author() => "Your name";
	public override string Version() => "1.0.0";
	public override int ApiVersion() => 1;

	// The last one is Superuser's own: AsServer() below needs it, and the owner reads what that means before turning this on
	public override string Permissions() => "commend.give,commend.view,commend.clear,admin.players.note";

	// What AsCaller() below needs. The owner reads that it can only happen when a staff member uses this addon
	public override string CallerPermissions() => "admin.players.warn";

	public override void Start()
	{
		Load();
		Superuser.Permission( Give, "Commend players", "Run /commend.", "player" );
		Superuser.Permission( View, "See commendations", "Open the Commendations page and profile tab.", "moderator" );
		Superuser.Permission( Clear, "Clear commendations", "Remove a player's commendations and warn them.", "admin" );

		Superuser.Setting( SuperuserSettingDescriptor.Integer( Goal, "Note at", 10, 0, 1000 )
			.Describe( "Leave a staff note when a player reaches this many; 0 turns it off." ).Group( "Rewards" ) );
		Superuser.Setting( SuperuserSettingDescriptor.Integer( Wait, "Wait", 60, 0, 3600 )
			.Describe( "Seconds a player waits before commending again." ).Group( "Limits" ) );

		Superuser.Command( new SuperuserCommandDescriptor( "commend", Give, "Thank a player.", SuperuserExecutionPolicy.ChangesState )
			.Argument( SuperuserArgumentDescriptor.Player( "player", "Who helped you.", SuperuserTargetPolicy.OnlinePlayer ) ) );
		// Punitive: Superuser refuses it against someone of the same or a higher rank before this addon hears of it
		Superuser.Command( new SuperuserCommandDescriptor( "commendclear", Clear, "Remove a player's commendations and warn them.", SuperuserExecutionPolicy.ChangesState )
			.Argument( SuperuserArgumentDescriptor.Player( "player", "Whose to remove.", SuperuserTargetPolicy.PunitiveAnyPlayer ) ) );

		Superuser.Page( "top", "Commendations", "heart", "CommendPage", View );
		Superuser.ProfileTab( "profile", "Commendations", "CommendProfile", View );
		Superuser.HomeCard( "home", "Most commended", "CommendCard", View );
		Superuser.SettingsPanel( "CommendSettings", View );
		Superuser.Hud( "hud", "CommendHud", "" );
		Superuser.PlayerAction( "clear", "Clear commendations", "remove", "commendclear" );

		Superuser.Route( "top", View, 0, 60 );
		Superuser.Route( "count", View, 20, 120 );
		Superuser.Route( "mine", "", 0, 30 );

		// For sBreen: exports.call( "commend@1.0.0+/count", steamId ) and on( "hook:commend@1.0.0+/given" )
		Superuser.Function( "count" );
		Superuser.Event( "given" );
	}

	// Many commendations at once are one save
	public override void OnTick()
	{
		if ( _unsaved && RealTime.Now - _savedAt >= SaveSeconds ) Save();
	}

	// Turned off, reloaded, or the map changes: the last commendations aren't in the file yet
	public override void Stop()
	{
		if ( _unsaved ) Save();
	}

	public override void OnCommand( string command, Connection caller )
	{
		var steamId = Superuser.ArgPlayer( "player" );
		if ( command == "commendclear" )
		{
			if ( !_counts.ContainsKey( steamId ) )
			{
				Superuser.Refuse( "nochange", "They have no commendations." );
				return;
			}
			_counts.Remove( steamId );
			_unsaved = true;
			Superuser.Reply( "Removed their commendations." );
			// As the staff member who ran this: it fails when they may not warn, and the audit log names them
			if ( caller is null ) return;
			var warned = AsCaller().Warn( steamId, "Faked commendations" );
			Superuser.Reply( warned.IsOk ? "They were warned." : "They weren't warned: " + warned.Message );
			return;
		}

		var giver = Superuser.SteamIdOf( caller );
		if ( giver == steamId )
		{
			Superuser.Refuse( "invalid", "You can't commend yourself." );
			return;
		}
		var wait = (float)Superuser.SettingNumber( Wait );
		if ( giver is not null && _gaveAt.ContainsKey( giver ) && RealTime.Now - _gaveAt[giver] < wait )
		{
			Superuser.Refuse( "cancelled", "Wait a moment before you commend someone again." );
			return;
		}
		_counts[steamId] = Count( steamId ) + 1;
		_unsaved = true;
		if ( giver is not null ) _gaveAt[giver] = RealTime.Now;
		Superuser.Reply( $"Commended {Name( steamId )}." );
		Superuser.Notify( Superuser.FindPlayer( steamId ), "Someone commended you. Thank you for helping!" );
		Raise( "given", steamId );
		// Nobody asked for the note, so it is the server's: the audit log shows this addon as its author
		if ( _counts[steamId] == (int)Superuser.SettingNumber( Goal ) ) AsServer().Note( steamId, $"Reached {_counts[steamId]} commendations." );
	}

	// Superuser already checked the permission, the length and the rate. The text itself is still whatever they sent.
	public override string OnAsk( string route, Connection caller, string body )
	{
		if ( route == "mine" ) return Count( Superuser.SteamIdOf( caller ) ).ToString();
		if ( route == "count" ) return Count( body ).ToString();

		var rows = new JsonArray();
		foreach ( var steamId in _counts.Keys.OrderByDescending( id => _counts[id] ).Take( 20 ) )
		{
			var row = new JsonObject();
			row["name"] = JsonValue.Create( Name( steamId ) );
			row["count"] = JsonValue.Create( _counts[steamId] );
			rows.Add( row );
		}
		return rows.ToJsonString();
	}

	public override string OnFunction( string name, string steamId, string data ) => Count( data ).ToString();

	// A banned player loses what others gave them
	public override void OnPunished( SuperuserPunishment punishment )
	{
		if ( punishment.Kind == "ban" && _counts.Remove( punishment.SteamId ) ) _unsaved = true;
	}

	public override void OnLeave( Connection player )
	{
		_gaveAt.Remove( Superuser.SteamIdOf( player ) ?? "" );
	}

	int Count( string steamId ) => steamId is not null && _counts.ContainsKey( steamId ) ? _counts[steamId] : 0;

	static string Name( string steamId )
	{
		var name = Superuser.SeenName( steamId );
		return name == "" ? steamId : name;
	}

	void Load()
	{
		_counts.Clear();
		var text = ReadFile( File );
		if ( text is null ) return;
		var players = JsonNode.Parse( text )["players"] as JsonArray;
		foreach ( var row in players ) _counts[row["id"].GetValue<string>()] = row["count"].GetValue<int>();
	}

	void Save()
	{
		_savedAt = RealTime.Now;
		var players = new JsonArray();
		foreach ( var steamId in _counts.Keys )
		{
			var row = new JsonObject();
			row["id"] = JsonValue.Create( steamId );
			row["count"] = JsonValue.Create( _counts[steamId] );
			players.Add( row );
		}
		var root = new JsonObject();
		root["players"] = players;
		var problem = WriteFile( File, root.ToJsonString() );
		_unsaved = problem is not null;
		if ( _unsaved ) Log.Warning( "Commendations weren't saved: " + problem );
	}
}
