/// <summary>Private session projection. Actions are local command references, never command lines.</summary>
public sealed class SBSessionHud
{
	SBSessionPanel _panel;
	string _module = "";
	string _title;
	string _actions;
	string _people;
	float _started;

	public static SBValue Call( SBInstance instance, string name, List<SBValue> args, SBSession session )
	{
		if ( name != "session.hud" || session is null || !instance.IsCommand || session.Script != instance
			|| session.Owner != instance.Caller || !instance.Enabled( session.Gate ) || args.Count != 2
			|| !SBHudPacket.Plain( args[0].Text, 42 ) || args[1].Text.Length > 320 ) throw new Exception( "Invalid session HUD." );
		var count = 0;
		foreach ( var action in args[1].Text.Split( ',' ) )
		{
			var parts = action.Split( ':' );
			if ( ++count > 6 || parts.Length < 3 || parts.Length > 4 || !SBHudPacket.Plain( parts[0], 16 )
				|| (parts[2] != "member" && parts[2] != "add" && parts[2] != "none") ) throw new Exception( "Expected label:command:mode[:setting]." );
			if ( parts.Length == 4 )
			{
				var setting = instance.State.Settings.Registry.Definition( instance.Program.Id + "." + parts[3] );
				if ( setting is null || setting.Module != instance.Program.Id || setting.Kind != "bool" ) throw new Exception( "Expected a local toggle." );
			}
			var rule = Command( instance, parts[1] );
			if ( rule is null || !Matches( rule, parts[2] ) ) throw new Exception( "Bind the matching local group or log command." );
		}
		session.Title = args[0].Text;
		session.Buttons = args[1].Text;
		Refresh( session );
		return null;
	}

	// A script cannot relabel a ban or unrelated command as a group control.
	static bool Matches( SBHandler rule, string mode )
	{
		if ( mode == "none" ) return rule.SessionAction == "session.end";
		if ( rule.Args.Count != 1 || rule.Args[0].Type != "player" || rule.Args[0].Optional ) return false;
		if ( mode == "add" ) return rule.SessionAction == "session.add";
		return rule.SessionAction == "session.remove" || rule.OpensLogs;
	}

	static SBHandler Command( SBInstance script, string local )
	{
		foreach ( var entry in script.Program.Commands ) if ( entry.Name == local ) return entry;
		return null;
	}

	public static void Refresh( SBSession session )
	{
		if ( session.Title == "" ) return;
		var script = session.Script;
		var state = script.State;
		var actor = SuperuserHostState.PlayerId( session.Owner );
		if ( actor is null || !SBOverrides.Allowed( state, "hud" ) || !script.Enabled( session.Gate ) || !state.Has( actor, session.Permission ) )
		{
			Stop( session );
			return;
		}
		var people = new List<string>();
		foreach ( var person in session.Members )
		{
			var id = SuperuserHostState.PlayerId( person );
			if ( id is not null && person != session.Owner ) people.Add( id );
		}
		var allowed = new List<string>();
		foreach ( var action in session.Buttons.Split( ',' ) )
		{
			var parts = action.Split( ':' );
			var command = Command( script, parts[1] );
			if ( command is null || !script.Enabled( command.Gate ) || !state.Has( actor, command.Perm )
				|| parts.Length == 4 && !script.Enabled( parts[3] ) || state.Dispatcher.OwnerOf( command.QualifiedName ) != script.Program.Id ) continue;
			if ( command.OpensLogs && !state.Has( actor, SuperuserPermissions.AuditRead ) ) continue;
			allowed.Add( parts[0] + ":" + command.QualifiedName + ":" + parts[2] );
		}
		Send( session, session.Title, string.Join( ",", people ), string.Join( ",", allowed ) );
	}

	public static void Stop( SBSession session )
	{
		if ( session.Title != "" ) Send( session, "", "", "" );
	}

	static void Send( SBSession session, string title, string people, string actions )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || host.State != session.Script.State || !SuperuserHost.IsHostMachine() ) return;
		var player = session.Owner;
		if ( player is null || Connection.Find( player.Id ) != player ) return;
		var hub = title == "" ? SBHub.Find() : SBHub.Ensure( host );
		if ( hub is null ) return;
		var id = session.Script.Program.Id;
		var elapsed = RealTime.Now - session.Started;
		if ( player == Connection.Local ) hub.Session.Receive( hub, id, title, people, actions, elapsed );
		else using ( Rpc.FilterInclude( player ) ) hub.SessionInfo( id, title, people, actions, elapsed );
	}

	public void Receive( SBHub hub, string module, string title, string people, string actions, float elapsed )
	{
		if ( hub != SBHub.Find() || !SuperuserHost.HasLocalPlayer() ) return;
		if ( title == "" && _module != module ) return;
		Reset();
		if ( title == "" ) return;
		_module = module;
		_title = title;
		_actions = actions;
		_people = people;
		_started = RealTime.Now - elapsed;
	}

	public void Reset()
	{
		if ( _panel is not null && _panel.IsValid() ) _panel.Close();
		_panel = null;
		_module = "";
		_people = "";
		_actions = "";
	}

	public void Frame( SBHub hub )
	{
		if ( _module == "" ) return;
		if ( SBGuiPreferences.Hidden() )
		{
			if ( _panel is not null && _panel.IsValid() ) _panel.Close();
			_panel = null;
			return;
		}
		if ( _panel is not null && _panel.IsValid() ) return;
		foreach ( var menu in hub.Scene.GetAllComponents<SuperuserMenu>() )
		{
			if ( menu.Root is null || !menu.Root.IsValid() || !menu.Data.IsAdmin() ) continue;
			_panel = menu.Root.AddChild( new SBSessionPanel() );
			_panel.Build( menu.Root, _module, _title, _people, _actions, _started );
			return;
		}
	}
}
