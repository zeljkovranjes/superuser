/// <summary>
/// The host's areas: the saved ones (<see cref="SuperuserAreasSet"/>), the drafts being drawn (one per staff member,
/// sent only to them) and who is in which area. Only saved areas show their message; a draft never does, and an area
/// being edited keeps its saved shape until the draft is saved.
/// </summary>
public sealed class SuperuserAreas
{
	const float MapCheckSeconds = 2f;
	const float Reach = 16384f;
	SuperuserAreasSet _set = new SuperuserAreasSet();
	string _file;
	bool _mapRead;
	bool _legacyRead;
	bool _legacyFailed;
	float _checkAt;
	Dictionary<Guid, SuperuserAreaVolume> _drafts = new Dictionary<Guid, SuperuserAreaVolume>();
	Dictionary<Guid, float> _next = new Dictionary<Guid, float>();
	Dictionary<Guid, string> _inside = new Dictionary<Guid, string>();

	/// <summary>Nothing to do this frame: no areas and no map check due. Read before anything else each frame.</summary>
	public bool Idle() => _set.Count == 0 && RealTime.Now < _checkAt;

	/// <summary>The loaded map's name, as the map files are keyed.</summary>
	public static string MapKey( Scene scene )
	{
		var name = "";
		foreach ( var map in scene.GetAllComponents<MapInstance>() )
		{
			if ( string.IsNullOrEmpty( map.MapName ) ) continue;
			if ( name == "" || map.UseMapFromLaunch ) name = map.MapName;
			if ( map.UseMapFromLaunch ) break;
		}
		if ( name == "" && scene.Source is SceneFile source ) name = source.ResourcePath ?? "";
		var hash = name.IndexOf( '#' );
		return (hash < 0 ? name : name.Substring( 0, hash )).Trim().ToLowerInvariant();
	}

	public void Load( Scene scene )
	{
		_checkAt = RealTime.Now + MapCheckSeconds;
		if ( !_legacyRead ) ReadLegacy();
		var map = MapKey( scene );
		if ( _mapRead && map == _set.Map ) return;
		_mapRead = true;
		foreach ( var player in Connection.All )
			if ( _drafts.ContainsKey( player.Id ) ) Close( player );
		_drafts.Clear();
		_next.Clear();
		_inside.Clear();
		_file = null;
		var areas = new List<SuperuserAreaVolume>();
		if ( map != "" )
		{
			try
			{
				var key = SuperuserAreasSet.MapFile( map );
				areas = SuperuserAreasSet.ReadMap( Superuser.ModuleRead( key ), map );
				_file = key;
			}
			catch ( Exception e )
			{
				areas = new List<SuperuserAreaVolume>();
				Log.Error( "Superuser: cannot load the areas of " + map + ": " + e.Message );
			}
		}
		_set.UseMap( map, areas );
		UpdateNames( scene );
	}

	void ReadLegacy()
	{
		_legacyRead = true;
		try
		{
			_set.UseLegacy( SuperuserAreasSet.ReadLegacy( Superuser.ModuleRead( SuperuserAreasSet.LegacyFile ) ) );
		}
		catch ( Exception e )
		{
			_legacyFailed = true;
			_set.UseLegacy( new List<SuperuserAreaVolume>() );
			Log.Warning( "Areas: couldn't read volumes: " + e.Message );
		}
	}

	// Only players who can run /area get its catalog entry. Never send draft names or coordinates.
	void UpdateNames( Scene scene )
	{
		var host = SuperuserHost.Find( scene );
		if ( host is null || host.State is null ) return;
		var command = host.State.Dispatcher.Find( "area" );
		if ( command is null ) return;
		command.Arguments[1].SuggestText( _set.Names() );
		host.State.Menu.Changed();
	}

	/// <summary>The host, each frame unless <see cref="Idle"/>: follows map changes and shows enter messages.</summary>
	public void Tick( Scene scene )
	{
		if ( RealTime.Now >= _checkAt )
		{
			Load( scene );
			Recheck();
		}
		if ( _set.Count > 0 ) Enter( scene );
	}

	void Recheck()
	{
		if ( _drafts.Count == 0 ) return;
		foreach ( var player in Connection.All )
			if ( _drafts.ContainsKey( player.Id ) && !Superuser.Has( player, SuperuserAreasModule.Manage ) ) Close( player );
	}

	void Enter( Scene scene )
	{
		var host = SuperuserHost.Find( scene );
		if ( host is null ) return;
		var adapter = host.Adapter;
		if ( adapter is null ) return;
		foreach ( var connection in Connection.All )
		{
			var player = adapter.Body( connection );
			if ( player is null || !player.IsValid() || !player.Enabled ) continue;
			var id = connection.Id;
			var at = player.WorldPosition;
			var volume = _set.At( at.x, at.y, at.z );
			var name = volume is null ? "" : volume.Name;
			var previous = _inside.ContainsKey( id ) ? _inside[id] : "";
			if ( name == previous ) continue;
			if ( name == "" ) _inside.Remove( id );
			else _inside[id] = name;
			if ( volume is not null && volume.Message != "" ) Superuser.Notify( connection, volume.Message );
		}
	}

	/// <summary>The module's /area command.</summary>
	public static void Run( Connection caller )
	{
		var net = SuperuserAreasNet.Find( Game.ActiveScene );
		if ( net is null )
		{
			Superuser.Refuse( "unavailable", "Areas is not running." );
			return;
		}
		var areas = net.Areas;
		areas.Load( net.Scene );
		var action = Superuser.ArgText( "action" );
		var name = Superuser.HasArg( "name" ) ? Superuser.ArgText( "name" ).Trim() : "";
		var detail = Superuser.HasArg( "detail" ) ? Superuser.ArgText( "detail" ) : "";
		if ( action != "add" ) name = areas.Resolve( name );
		areas.Dispatch( caller, action, name, detail );
	}

	// Names are lowercase as /propzone's are; an older area typed with capitals still answers to its exact name
	string Resolve( string name )
	{
		if ( _set.Named( name ) is not null || Drafted( name ) is not null ) return name;
		return name.ToLowerInvariant();
	}

	// /propzone's colour words ("red", "39DCAC", "#39dcac") as #RRGGBB for the area's options; null when one isn't a colour
	static string ColourWords( string detail )
	{
		var parts = (detail ?? "").Split( ' ', StringSplitOptions.RemoveEmptyEntries );
		for ( var i = 0; i < parts.Length; i++ )
		{
			if ( SuperuserArgumentParser.IsNumber( parts[i] ) ) continue;
			var colour = SuperuserColours.Parse( parts[i] );
			if ( !colour.HasValue ) return null;
			parts[i] = SuperuserColours.Hex( colour.Value );
		}
		return string.Join( " ", parts );
	}

	void Dispatch( Connection caller, string action, string name, string detail )
	{
		if ( action == "list" ) { Listing(); return; }
		if ( action == "save" || action == "cancel" ) { Finish( caller, action == "save" ); return; }
		if ( name == "" )
		{
			Superuser.Refuse( "invalid", "Give the area's name, for example /area " + action + " spawn." );
			return;
		}
		if ( action == "add" ) Add( name, detail );
		else if ( action == "remove" ) Remove( name );
		else if ( action == "message" ) SetMessage( name, detail );
		else if ( action == "edit" ) Edit( caller, name, detail );
	}

	void Add( string name, string detail )
	{
		SuperuserAreaVolume volume;
		try { volume = SuperuserAreaVolume.Parse( name, detail ); }
		catch ( Exception e )
		{
			Superuser.Refuse( "invalid", e.Message );
			return;
		}
		if ( Busy( volume.Name ) ) return;
		if ( _set.IsLocal( volume.Name ) )
		{
			Superuser.Refuse( "conflict", "An area drawn on this map already has that name. Pick another name." );
			return;
		}
		if ( SaveLegacy( volume.Name, volume, false ) ) Superuser.Reply( $"Added area {volume.Name}." );
	}

	void Remove( string name )
	{
		if ( Busy( name ) ) return;
		if ( _set.IsLocal( name ) )
		{
			if ( SaveMap( name, null, false ) ) Superuser.Reply( "Removed " + name + " from " + _set.Map + "." );
			return;
		}
		if ( !_legacyFailed && SuperuserAreasSet.Index( _set.Legacy, name ) < 0 )
		{
			Superuser.Refuse( "notfound", "No such area on this map." );
			return;
		}
		if ( SaveLegacy( name, null, false ) ) Superuser.Reply( $"Removed area {name}." );
	}

	// Refused while someone draws this area: their save would bring it back
	bool Busy( string name )
	{
		if ( Drafted( name ) is null ) return false;
		Superuser.Refuse( "conflict", "This area is being edited. Save or cancel first." );
		return true;
	}

	SuperuserAreaVolume Drafted( string name )
	{
		foreach ( var draft in _drafts.Values ) if ( draft.Name == name ) return draft;
		return null;
	}

	void SetMessage( string name, string text )
	{
		var message = (text ?? "").Trim();
		var problem = SuperuserAreaVolume.MessageProblem( message );
		if ( problem is not null ) { Superuser.Refuse( "invalid", problem ); return; }
		var existing = _set.Named( name );
		var draft = Drafted( name );
		if ( existing is null && draft is null ) { Superuser.Refuse( "notfound", "No such area on this map." ); return; }
		if ( existing is not null )
		{
			var copy = SuperuserAreaVolume.Read( SuperuserJson.Parse( existing.Write().ToJsonString() ) );
			copy.Message = message;
			var saved = _set.IsLocal( name ) ? SaveMap( name, copy, true ) : SaveLegacy( name, copy, true );
			if ( !saved ) return;
		}
		if ( draft is not null )
		{
			draft.Message = message;
			SendDraft( name );
		}
		var what = message == "" ? "Cleared the enter message of " : "Set the enter message of ";
		Superuser.Reply( what + name + (existing is null ? ". It is kept when the draft is saved." : ".") );
	}

	void SendDraft( string name )
	{
		foreach ( var player in Connection.All )
			if ( _drafts.ContainsKey( player.Id ) && _drafts[player.Id].Name == name ) Send( player, _drafts[player.Id] );
	}

	bool SaveLegacy( string name, SuperuserAreaVolume replacement, bool inPlace )
	{
		if ( _legacyFailed )
		{
			Superuser.Refuse( "conflict", "Repair the saved areas and reload the module before editing." );
			return false;
		}
		var next = SuperuserAreasSet.Replace( _set.Legacy, name, replacement, inPlace );
		if ( next.Count > SuperuserAreasSet.MaxLegacy )
		{
			Superuser.Refuse( "conflict", $"There are already {SuperuserAreasSet.MaxLegacy} areas." );
			return false;
		}
		var problem = Superuser.ModuleWrite( SuperuserAreasSet.LegacyFile, SuperuserAreasSet.PackLegacy( next ) );
		if ( problem is not null )
		{
			Superuser.Refuse( "conflict", problem );
			return false;
		}
		_set.UseLegacy( next );
		Saved();
		return true;
	}

	bool SaveMap( string name, SuperuserAreaVolume replacement, bool inPlace )
	{
		if ( _file is null )
		{
			Superuser.Refuse( "conflict", "No usable map or area file. Check the server log." );
			return false;
		}
		var next = SuperuserAreasSet.Replace( _set.Local, name, replacement, inPlace );
		if ( next.Count > SuperuserAreasSet.MaxPerMap )
		{
			Superuser.Refuse( "conflict", $"This map already has {SuperuserAreasSet.MaxPerMap} areas." );
			return false;
		}
		var problem = Superuser.ModuleWrite( _file, SuperuserAreasSet.PackMap( _set.Map, next ) );
		if ( problem is not null )
		{
			Superuser.Refuse( "conflict", problem );
			return false;
		}
		_set.UseMap( _set.Map, next );
		Saved();
		return true;
	}

	void Saved()
	{
		if ( _set.Count == 0 ) _inside.Clear();
		UpdateNames( Game.ActiveScene );
	}

	void Listing()
	{
		var listing = new JsonObject();
		listing["command"] = JsonValue.Create( "area" );
		listing["title"] = JsonValue.Create( "Areas" );
		listing["search"] = JsonValue.Create( "Search areas" );
		listing["create"] = JsonValue.Create( "New area" );
		listing["empty"] = JsonValue.Create( "No areas on this map. Choose New area to draw one." );
		listing["nomatch"] = JsonValue.Create( "No matching areas." );
		listing["map"] = JsonValue.Create( _set.Map );
		var items = new JsonArray();
		var names = new List<string>();
		for ( var i = 0; i < _set.Local.Count + _set.Legacy.Count; i++ )
		{
			var local = i < _set.Local.Count;
			SuperuserAreaVolume volume = local ? _set.Local[i] : _set.Legacy[i - _set.Local.Count];
			names.Add( volume.Name );
			if ( items.Count < SuperuserCompletion.MaximumZones ) items.Add( Row( volume, local ) );
		}
		listing["zones"] = items;
		SuperuserHost.Find( Game.ActiveScene ).State.Invocation.Listing = listing;
		var shown = names.Count > 64 ? string.Join( ", ", names.Take( 64 ) ) + $" and {names.Count - 64} more" : string.Join( ", ", names );
		Superuser.Reply( (_set.Map == "" ? "No map" : _set.Map) + ": " + (names.Count == 0 ? "No areas." : shown) );
	}

	// The prop-zone row's words (colour, points, height), then what is only an area's: every map, and the message
	static JsonObject Row( SuperuserAreaVolume volume, bool local )
	{
		var points = volume.IsBox ? 4 : volume.Count;
		var height = (int)MathF.Round( volume.Ceiling - volume.Floor );
		var item = new JsonObject();
		item["name"] = JsonValue.Create( volume.Name );
		item["color"] = JsonValue.Create( volume.Colour );
		item["detail"] = JsonValue.Create( volume.Colour + "    " + points + " points    " + height + " units high" + (local ? "" : "    every map")
			+ (volume.Message == "" ? "" : "    " + volume.Message) );
		return item;
	}

	void Edit( Connection caller, string name, string detail )
	{
		if ( caller is null ) { Superuser.Refuse( "invalid", "Enter the editor in game." ); return; }
		if ( _drafts.ContainsKey( caller.Id ) )
		{
			Adjust( caller, name, detail );
			return;
		}
		if ( Busy( name ) ) return;
		var existing = _set.Named( name );
		string problem = null;
		SuperuserAreaVolume draft;
		if ( existing is not null ) draft = existing.Editable();
		else
		{
			problem = SuperuserAreaVolume.NameProblem( name );
			if ( problem is null && _file is null ) problem = "No usable map or area file. Check the server log.";
			draft = SuperuserAreaVolume.Draft( name );
		}
		var options = ColourWords( detail );
		if ( problem is null && options is null ) problem = "Choose a color, e.g. #39DCAC.";
		if ( problem is null ) problem = draft.Options( options );
		if ( problem is not null ) { Superuser.Refuse( "invalid", problem ); return; }
		_drafts[caller.Id] = draft;
		Send( caller, draft );
		Superuser.Reply( "Editing " + name + ". Left click: point. Right click: undo. Use: color. Reload: save. /area cancel discards." );
	}

	// /area edit again on the area being drawn changes its colour, height or depth
	void Adjust( Connection caller, string name, string detail )
	{
		var draft = _drafts[caller.Id];
		if ( draft.Name != name ) { Superuser.Refuse( "invalid", "Save or cancel your current area first." ); return; }
		var options = ColourWords( detail );
		var problem = options is null ? "Choose a color, e.g. #39DCAC." : draft.Options( options );
		if ( problem is not null ) { Superuser.Refuse( "invalid", problem ); return; }
		Send( caller, draft );
		Superuser.Reply( "Updated the draft of " + name + "." );
	}

	void Finish( Connection caller, bool save )
	{
		if ( caller is null || !_drafts.ContainsKey( caller.Id ) ) { Superuser.Refuse( "invalid", "Start with /area edit spawn." ); return; }
		var draft = _drafts[caller.Id];
		if ( save )
		{
			var problem = draft.Problem();
			if ( problem is not null ) { Superuser.Refuse( "invalid", problem ); return; }
			// An area saved without a map stays on every map
			var legacy = !_set.IsLocal( draft.Name ) && SuperuserAreasSet.Index( _set.Legacy, draft.Name ) >= 0;
			var saved = legacy ? SaveLegacy( draft.Name, draft, false ) : SaveMap( draft.Name, draft, false );
			if ( !saved ) return;
			Superuser.Reply( "Saved " + draft.Name + (legacy ? " for every map." : " on " + _set.Map + ".") );
		}
		else Superuser.Reply( "Discarded the draft." );
		Close( caller );
	}

	public void Left( Connection caller )
	{
		_drafts.Remove( caller.Id );
		_next.Remove( caller.Id );
		_inside.Remove( caller.Id );
	}

	void Close( Connection caller )
	{
		_drafts.Remove( caller.Id );
		_next.Remove( caller.Id );
		Send( caller, null );
	}

	static void Send( Connection caller, SuperuserAreaVolume draft )
	{
		var net = SuperuserAreasNet.Find( Game.ActiveScene );
		if ( net is null ) return;
		using ( Rpc.FilterInclude( caller ) ) net.AreaView( draft is null ? "" : draft.Write().ToJsonString() );
	}

	/// <summary>A key the editing player pressed in the builder (point, undo, color, save, cancel).</summary>
	public void InputAction( Connection caller, string action, Vector3 point )
	{
		if ( caller is null || !_drafts.ContainsKey( caller.Id ) ) return;
		// Escape must still close the draft immediately after a point, undo or color change.
		if ( action != "cancel" && _next.ContainsKey( caller.Id ) && _next[caller.Id] > RealTime.Now ) return;
		_next[caller.Id] = RealTime.Now + 0.06f;
		if ( !Superuser.Has( caller, SuperuserAreasModule.Manage ) ) { Close( caller ); return; }
		var draft = _drafts[caller.Id];
		if ( action == "save" || action == "cancel" )
		{
			var result = SuperuserJson.Parse( Superuser.RunAnswer( caller, "area " + action ) );
			Superuser.Notify( caller, result["text"].GetValue<string>() );
			return;
		}
		if ( action == "undo" ) draft.Undo();
		else if ( action == "color" ) draft.NextColour();
		else if ( action == "point" )
		{
			if ( !Reaches( caller, point ) ) return;
			var problem = draft.Add( MathF.Round( point.x ), MathF.Round( point.y ), MathF.Round( point.z ) );
			if ( problem is not null ) { Superuser.Notify( caller, problem ); return; }
		}
		else return;
		Send( caller, draft );
	}

	// A point the player could have aimed at: within the editor's trace length of their body
	static bool Reaches( Connection caller, Vector3 point )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		var adapter = host is null ? null : host.Adapter;
		var body = adapter is null ? null : adapter.Body( caller );
		if ( body is null || !body.IsValid() ) return false;
		return body.WorldPosition.Distance( point ) <= Reach + 256f;
	}

	/// <summary>The module stopped: drafts are dropped (the object goes, and with it each editor's view).</summary>
	public void Halt()
	{
		_drafts.Clear();
		_next.Clear();
		_inside.Clear();
		_set.UseLegacy( new List<SuperuserAreaVolume>() );
		_set.UseMap( "", new List<SuperuserAreaVolume>() );
	}
}
