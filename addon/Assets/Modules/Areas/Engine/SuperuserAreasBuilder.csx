/// <summary>
/// The drafts being drawn on the host, one per staff member, sent only to them: the prop-zone builder's flow (edit,
/// points, undo, colour, save or cancel). Only saved areas apply; an area being edited keeps its saved shape until the
/// draft is saved. A draft remembers the command it was opened with (/area or /propzone) and that command's permission.
/// </summary>
public sealed class SuperuserAreasBuilder
{
	const float Reach = 16384f;
	Dictionary<Guid, SuperuserAreaVolume> _drafts = new Dictionary<Guid, SuperuserAreaVolume>();
	Dictionary<Guid, float> _next = new Dictionary<Guid, float>();
	Dictionary<Guid, string> _commands = new Dictionary<Guid, string>();

	public bool Any => _drafts.Count > 0;

	public SuperuserAreaVolume Drafted( string name )
	{
		foreach ( var draft in _drafts.Values ) if ( draft.Name == name ) return draft;
		return null;
	}

	/// <summary>Refused (with a reply) while someone draws this area: their save would bring it back.</summary>
	public bool Busy( string name )
	{
		if ( Drafted( name ) is null ) return false;
		Superuser.Refuse( "conflict", "This area is being edited. Save or cancel first." );
		return true;
	}

	static string Permission( string command ) => command == "propzone" ? SuperuserAreasCommands.ZonePermission : SuperuserAreasModule.Manage;

	public void Edit( SuperuserAreas areas, Connection caller, string command, string name, string detail )
	{
		if ( caller is null ) { Superuser.Refuse( "invalid", "Enter the editor in game." ); return; }
		if ( _drafts.ContainsKey( caller.Id ) )
		{
			Adjust( caller, name, detail );
			return;
		}
		if ( Busy( name ) ) return;
		var existing = areas.Set.Named( name );
		string problem = null;
		SuperuserAreaVolume draft;
		if ( existing is not null ) draft = existing.Editable();
		else
		{
			problem = SuperuserAreaVolume.NameProblem( name );
			if ( problem is null && areas.File is null ) problem = "No usable map or area file. Check the server log.";
			draft = SuperuserAreaVolume.Draft( name );
			if ( command == "propzone" ) SuperuserAreasImport.PropFree( draft );
		}
		var options = SuperuserAreasCommands.ColourWords( detail );
		if ( problem is null && options is null ) problem = "Choose a color, e.g. #39DCAC.";
		if ( problem is null ) problem = draft.Options( options );
		if ( problem is not null ) { Superuser.Refuse( "invalid", problem ); return; }
		_drafts[caller.Id] = draft;
		_commands[caller.Id] = command;
		Send( caller, draft );
		Superuser.Reply( "Editing " + name + ". Left click: point. Right click: undo. Use: color. Reload: save. /" + command + " cancel discards." );
	}

	// Edit again on the area being drawn changes its colour, height or depth
	void Adjust( Connection caller, string name, string detail )
	{
		var draft = _drafts[caller.Id];
		if ( draft.Name != name ) { Superuser.Refuse( "invalid", "Save or cancel your current area first." ); return; }
		var options = SuperuserAreasCommands.ColourWords( detail );
		var problem = options is null ? "Choose a color, e.g. #39DCAC." : draft.Options( options );
		if ( problem is not null ) { Superuser.Refuse( "invalid", problem ); return; }
		Send( caller, draft );
		Superuser.Reply( "Updated the draft of " + name + "." );
	}

	public void Finish( SuperuserAreas areas, Connection caller, string command, bool save )
	{
		if ( caller is null || !_drafts.ContainsKey( caller.Id ) ) { Superuser.Refuse( "invalid", "Start with /" + command + " edit spawn." ); return; }
		var draft = _drafts[caller.Id];
		if ( save )
		{
			var problem = draft.Problem();
			if ( problem is not null ) { Superuser.Refuse( "invalid", problem ); return; }
			// The rules and texts as saved now (the menu may have changed them while the shape was drawn)
			var saved = areas.Set.Named( draft.Name );
			if ( saved is not null ) draft.CopyFrom( saved );
			var legacy = !areas.Set.IsLocal( draft.Name ) && SuperuserAreasSet.Index( areas.Set.Legacy, draft.Name ) >= 0;
			problem = areas.Save( draft.Name, draft, false );
			if ( problem is not null ) { Superuser.Refuse( "conflict", problem ); return; }
			Superuser.Reply( "Saved " + draft.Name + (legacy ? " for every map." : " on " + areas.Set.Map + ".") );
		}
		else Superuser.Reply( "Discarded the draft." );
		Close( caller );
	}

	/// <summary>The host, every couple of seconds: drafts of players who lost the permission end.</summary>
	public void Recheck()
	{
		if ( _drafts.Count == 0 ) return;
		foreach ( var player in Connection.All )
			if ( _drafts.ContainsKey( player.Id ) && !Superuser.Has( player, Permission( _commands[player.Id] ) ) ) Close( player );
	}

	public void Left( Connection caller )
	{
		_drafts.Remove( caller.Id );
		_next.Remove( caller.Id );
		_commands.Remove( caller.Id );
	}

	void Close( Connection caller )
	{
		Left( caller );
		Send( caller, null );
	}

	/// <summary>Every draft ends (the map changed or the areas stop).</summary>
	public void CloseAll()
	{
		foreach ( var player in Connection.All )
			if ( _drafts.ContainsKey( player.Id ) ) Close( player );
		_drafts.Clear();
		_next.Clear();
		_commands.Clear();
	}

	/// <summary>Sends a changed draft again to whoever draws it (its texts or rules changed elsewhere).</summary>
	public void Refresh( string name )
	{
		foreach ( var player in Connection.All )
		{
			if ( !_drafts.ContainsKey( player.Id ) ) continue;
			var draft = _drafts[player.Id];
			if ( draft.Name == name ) Send( player, draft );
		}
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
		var command = _commands[caller.Id];
		if ( !Superuser.Has( caller, Permission( command ) ) ) { Close( caller ); return; }
		var draft = _drafts[caller.Id];
		if ( action == "save" || action == "cancel" )
		{
			var result = SuperuserJson.Parse( Superuser.RunAnswer( caller, command + " " + action ) );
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
}
