/// <summary>Operates on the host's command catalog and join policy. The strip stays live on both Server tabs.</summary>
public sealed class SuperuserMapsSession : Sandbox.UI.Panel
{
	SuperuserMapsCurrent _current;
	SuperuserPlayerCommandsNet _net;
	float _findAt;
	int _version = -1;
	string _mode = "";
	bool _ready;
	bool _countdown;
	Sandbox.UI.Panel _column;
	Sandbox.UI.Panel _cleanup;
	Sandbox.UI.Panel _world;
	Sandbox.UI.Panel _player;
	Sandbox.UI.Panel _access;
	Sandbox.UI.Panel _broadcast;
	Sandbox.UI.Panel _lifecycle;
	SuperuserButton _quickCleanup;
	SuperuserButton _quickAnnounce;
	SuperuserButton _quickLock;
	SuperuserButton _props;
	SuperuserButton _npcs;
	SuperuserButton _reset;
	SuperuserButton _undo;
	SuperuserButton _ownProps;
	SuperuserButton _ownSpawns;
	SuperuserButton _lock;
	SuperuserButton _whitelist;
	SuperuserButton _restart;
	Sandbox.UI.Label _accessHint;
	Sandbox.UI.Label _restartHint;
	SuperuserTextField _message;
	SuperuserStatusMark _empty;

	SuperuserModal _dialog;
	string _required;
	int _accessVersion;
	string _expectedMode;

	public void Build( SuperuserMapsCurrent current, System.Action restart )
	{
		_current = current;
		AddClass( "maps-session superuser-scroll" );
		_column = AddChild<Sandbox.UI.Panel>( "session-column" );
		System.Action dismiss = () => { Dismiss(); };
		current.Dismiss = dismiss;
		System.Action clean = () => { Cleanup( "" ); };
		System.Action announce = () => { Announce(); };
		System.Action gate = () => { Access( false ); };
		_quickCleanup = current.Quick( "Cleanup World", "delete", clean );
		_quickAnnounce = current.Quick( "Announce", "message", announce );
		_quickLock = LockButton( current, gate );
		_quickLock.AddClass( "maps-quick hidden" );

		_cleanup = Card( "World Cleanup" );
		_world = Row( _cleanup, "Whole map" );
		Hint( _world, "Remove a category or reset the world." );
		System.Action props = () => { Cleanup( "props" ); };
		System.Action npcs = () => { Cleanup( "npcs" ); };
		_props = Button( _world, "Clear Props", props );
		_npcs = Button( _world, "Clear NPCs", npcs );
		_reset = Button( _world, "Cleanup World", clean );
		_player = Row( _cleanup, "One player" );
		Hint( _player, "Choose a player by name or Steam ID." );
		System.Action undo = () => { Target( "undospawns", "Undo Last Spawn", "Remove the player's most recent spawn?" ); };
		System.Action owned = () => { Target( "cleanprops", "Clear Props", "Remove this player's props, including after they leave?" ); };
		System.Action all = () => { Target( "cleanup", "Clear Spawns", "Remove everything this online player spawned?" ); };
		_undo = Button( _player, "Undo Last Spawn", undo );
		_ownProps = Button( _player, "Clear Props", owned );
		_ownSpawns = Button( _player, "Clear Spawns", all );

		_access = Card( "Access Control" );
		var joins = Row( _access, "Who can join" );
		_accessHint = Hint( joins, "" );
		System.Action listed = () => { Access( true ); };
		_whitelist = Button( joins, "Enable Whitelist", listed );
		_lock = LockButton( joins, gate );

		_broadcast = Card( "Announcements" );
		var send = Row( _broadcast, "Broadcast" );
		Hint( send, "Chat and center screen for everyone." );
		_message = Message( send, null );

		_lifecycle = Card( "Lifecycle" );
		_lifecycle.AddClass( "session-danger" );
		var reload = Row( _lifecycle, "Restart current map" );
		_restartHint = Hint( reload, "" );
		System.Action confirm = () =>
		{
			if ( _current.Ready && Command( SuperuserMenuSections.Data( this ), "restart" ) is not null ) restart();
		};
		_restart = reload.AddChild( new SuperuserButton( SuperuserLocale.Text( "Restart Map" ), "destructive", confirm ) );
		_empty = EmptyState.Add( _column, SuperuserLocale.Text( "No session controls are available." ) );
	}

	Sandbox.UI.Panel Card( string title )
	{
		var card = _column.AddChild<Sandbox.UI.Panel>( "session-card" );
		SectionHeader.Add( card, SuperuserLocale.Text( title ) );
		return card;
	}

	static Sandbox.UI.Panel Row( Sandbox.UI.Panel card, string title )
	{
		var row = card.AddChild( new SuperuserPropertyRow( SuperuserLocale.Text( title ), "session" ) );
		row.GetChild( 0, false ).Tooltip = "";
		return row;
	}

	static Sandbox.UI.Label Hint( Sandbox.UI.Panel row, string text )
	{
		var label = row.GetChild( 0, false ).AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( text ) ) );
		SuperuserText.Clip( label ).AddClass( "session-hint" );
		return label;
	}

	static SuperuserButton Button( Sandbox.UI.Panel parent, string title, System.Action click )
	{
		return parent.AddChild( new SuperuserButton( SuperuserLocale.Text( title ), "secondary", click ) );
	}

	static SuperuserButton LockButton( Sandbox.UI.Panel parent, System.Action click )
	{
		var button = FilterChip.Add( parent, SuperuserLocale.Text( "Lock Server" ), "", click );
		button.AddClass( "session-lock" );
		button.SetChildIndex( SuperuserIcons.Add( button, "lock" ), 0 );
		return button;
	}

	/// <summary>The host supplies only permitted commands. Check ownership too: an optional module may be off.</summary>
	public static SuperuserCommandDescriptor Command( SuperuserMenuData data, string name )
	{
		var owner = name == "cleancategory" || name == "cleanprops" ? "propprotection" : "playercommands";
		if ( data.CommandInfo( name ).Module != owner ) return null;
		var module = SuperuserModulesRules.Find( data, owner );
		if ( module is null || !module.Running ) return null;
		var commands = data.Commands();
		for ( int i = 0; i < commands.Count; i++ )
		{
			var command = commands[i];
			if ( command.Name == name && data.Has( command.Permission ) ) return command;
		}
		return null;
	}

	string JoinMode()
	{
		if ( _net is null || !_net.IsValid() || _net.GameObject.IsDestroyed )
		{
			if ( RealTime.Now < _findAt ) return "";
			_findAt = RealTime.Now + 1f;
			_net = SuperuserPlayerCommandsNet.Find( Game.ActiveScene );
			if ( _net is null ) return "";
		}
		return _net.JoinMode;
	}

	public void Pulse( SuperuserMenuData data )
	{
		var mode = data.Has( "playercommands.lock" ) ? JoinMode() : "";
		if ( _version == data.Version() && _mode == mode && _ready == _current.Ready && _countdown == _current.Countdown ) return;
		_version = data.Version();
		_mode = mode;
		_ready = _current.Ready;
		_countdown = _current.Countdown;
		if ( _dialog is not null && !Valid( data ) ) Dismiss();

		var category = Command( data, "cleancategory" ) is not null;
		var clean = Command( data, "cleanup" ) is not null;
		var own = Command( data, "cleanprops" ) is not null;
		var undo = Command( data, "undospawns" ) is not null;
		_quickCleanup.SetClass( "hidden", !clean );
		_props.SetClass( "hidden", !category );
		_npcs.SetClass( "hidden", !category );
		_reset.SetClass( "hidden", !clean );
		_undo.SetClass( "hidden", !undo );
		_ownProps.SetClass( "hidden", !own );
		_ownSpawns.SetClass( "hidden", !clean );
		_world.SetClass( "hidden", !category && !clean );
		_player.SetClass( "hidden", !undo && !own && !clean );
		var cleanup = category || clean || own || undo;
		_cleanup.SetClass( "hidden", !cleanup );

		var locked = mode == SuperuserPlayerCommandsGate.Locked;
		var listed = mode == SuperuserPlayerCommandsGate.Whitelist;
		var known = locked || listed || mode == SuperuserPlayerCommandsGate.Open;
		var toggle = Command( data, locked ? "unlock" : "lock" ) is not null;
		var whitelist = Command( data, "whitelist" ) is not null;
		_access.SetClass( "hidden", !toggle && !whitelist );
		_accessHint.Text = SuperuserLocale.Text( !known ? "Checking server access…" : locked ? "Locked. Only staff with bypass can join." : listed ? "Whitelist active. Only listed players or staff with bypass." : "Open to everyone." );
		ShowLock( _lock, toggle && known, locked );
		ShowLock( _quickLock, toggle && known, locked );
		_whitelist.SetClass( "hidden", !known || !whitelist );
		_whitelist.Text = SuperuserLocale.Text( listed ? "Disable Whitelist" : "Enable Whitelist" );

		var announce = Command( data, "announce" ) is not null;
		_quickAnnounce.SetClass( "hidden", !announce );
		_broadcast.SetClass( "hidden", !announce );
		if ( !announce ) _message.Text = "";
		var restart = Command( data, "restart" ) is not null;
		_lifecycle.SetClass( "hidden", !restart );
		_restart.SetEnabled( _ready, "" );
		_restartHint.Text = SuperuserLocale.Text( !_ready ? "Waiting for the current map to be ready." : _countdown ? "Everyone reloads. Choose a countdown first." : "Everyone reloads after confirmation." );
		_empty.SetClass( "hidden", cleanup || toggle || whitelist || announce || restart );
	}

	static void ShowLock( SuperuserButton button, bool visible, bool locked )
	{
		button.SetClass( "hidden", !visible );
		button.SetClass( "locked", locked );
		button.Text = SuperuserLocale.Text( locked ? "Unlock Server" : "Lock Server" );
	}

	// A dialog belongs to one viewer and command. Never reinterpret a stale Unlock as Lock or vice versa.
	bool Valid( SuperuserMenuData data )
	{
		var root = SuperuserMenuSections.Root( this );
		return root is not null && root.IsOpen && root.Allowed( "server" )
			&& _accessVersion == data.LogAccessVersion && Command( data, _required ) is not null
			&& (_expectedMode == "" || _expectedMode == JoinMode());
	}

	void Dismiss()
	{
		if ( _dialog is not null ) _dialog.Close();
		_dialog = null;
	}

	SuperuserModal Dialog( string command, string title, string explanation, string expectedMode )
	{
		var data = SuperuserMenuSections.Data( this );
		if ( _dialog is not null || Command( data, command ) is null ) return null;
		_required = command;
		_accessVersion = data.LogAccessVersion;
		_expectedMode = expectedMode;
		var modal = SuperuserModal.Open( this, "sm", SuperuserLocale.Text( title ), "" );
		_dialog = modal;
		modal.CloseButton.Tooltip = "";
		modal.Body.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( explanation ) ) ).AddClass( "modal-text" );
		System.Action cancel = () => { modal.Close(); };
		System.Action closed = () => { _dialog = null; };
		modal.Layer.Closed = closed;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		return modal;
	}

	void Submit( SuperuserModal modal, string line )
	{
		if ( _dialog != modal || modal.Layer.IsClosing ) return;
		if ( !Valid( SuperuserMenuSections.Data( this ) ) || SuperuserMenuSections.Change( this, line, "", "" ) != 0 ) modal.Close();
	}

	void Cleanup( string category )
	{
		var world = category == "";
		var action = world ? "Cleanup World" : category == "props" ? "Clear Props" : "Clear NPCs";
		var text = world ? "Restore the map and remove everyone's spawned objects? This can't be undone."
			: category == "props" ? "Remove player-spawned props, including yours? Map objects and protected players' props stay. This can't be undone."
			: "Remove player-spawned NPCs, including yours? Map NPCs and protected players' NPCs stay. This can't be undone.";
		var modal = Dialog( world ? "cleanup" : "cleancategory", action, text, "" );
		if ( modal is null ) return;
		System.Action confirm = () => { Submit( modal, world ? "cleanup" : "cleancategory " + category + " confirm" ); };
		modal.AddAction( SuperuserLocale.Text( action ), "destructive danger", confirm );
	}

	void Target( string name, string title, string explanation )
	{
		var command = Command( SuperuserMenuSections.Data( this ), name );
		if ( command is null ) return;
		var modal = Dialog( name, title, explanation, "" );
		if ( modal is null ) return;
		modal.StyleSheet.Load( SuperuserMapsSection.StyleSheetPath );
		modal.AddClass( "session-target" );
		var argument = command.Arguments[0];
		var state = modal.Body.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "This can't be undone." ) ) );
		state.AddClass( "modal-text" );
		SuperuserCommandField field = null;
		System.Action changed = () =>
		{
			var id = field.Typed();
			state.Text = (SuperuserSteamId.IsValid( id ) ? SuperuserLocale.Text( "Steam ID" ) + ": " + id + "\n" : "") + SuperuserLocale.Text( "This can't be undone." );
		};
		field = modal.Body.AddChild( new SuperuserCommandField( name, argument, changed, changed ) );
		modal.Body.SetChildIndex( field, 1 );
		System.Action close = () => { field.Close(); _dialog = null; };
		modal.Layer.Closed = close;
		System.Action confirm = () =>
		{
			var data = SuperuserMenuSections.Data( this );
			var id = field.Typed();
			var player = SuperuserLogActions.Online( data, id );
			var refusal = SuperuserCommandField.Refusal( argument, data, id, player );
			if ( !SuperuserSteamId.IsValid( id ) || (name == "cleanup" && player is null) || refusal != "" )
			{
				state.Text = refusal != "" ? refusal : SuperuserLocale.Text( name == "cleanup" ? "Choose an online player." : "Choose a player or enter a valid Steam ID." );
				field.FocusFirst();
				return;
			}
			Submit( modal, name + " " + id );
		};
		modal.AddAction( SuperuserLocale.Text( title ), "destructive danger", confirm );
		field.FocusFirst();
	}

	void Access( bool whitelist )
	{
		if ( _mode == "" || _mode != JoinMode() ) return;
		var locked = _mode == SuperuserPlayerCommandsGate.Locked;
		var listed = _mode == SuperuserPlayerCommandsGate.Whitelist;
		var action = whitelist ? listed ? "Disable Whitelist" : "Enable Whitelist" : locked ? "Unlock Server" : "Lock Server";
		var command = whitelist ? "whitelist" : locked ? "unlock" : "lock";
		var text = whitelist && !listed ? (locked ? "Replace the lock with the whitelist? Only listed players and staff with bypass can join." : "Only listed players and staff with bypass will be able to join. Players here stay.")
			: command == "lock" ? (listed ? "Replace the whitelist with a lock? Only staff with bypass can join. Players here stay." : "Block new joins except staff with bypass? Players here stay. The lock stays until changed.")
			: "Anyone will be able to join again.";
		var modal = Dialog( command, action, text, _mode );
		if ( modal is null ) return;
		SuperuserTextField reason = null;
		if ( command == "lock" ) reason = SearchInput.Plain( modal.Body, SuperuserLocale.Text( "Reason shown to joining players (optional)" ), "", SuperuserPlayerCommandsGate.MaximumReasonLength );
		System.Action confirm = () =>
		{
			var line = whitelist ? (listed ? "whitelist off" : "whitelist on") : command;
			if ( reason is not null && !string.IsNullOrWhiteSpace( reason.Text ) ) line += " " + SuperuserMenuLines.Quote( reason.Text.Trim() );
			Submit( modal, line );
		};
		modal.AddAction( SuperuserLocale.Text( action ), "primary", confirm );
	}

	void Announce()
	{
		var modal = Dialog( "announce", "Announce", "Send to everyone in chat and across the center of the screen.", "" );
		if ( modal is not null ) Message( modal.Body, modal ).Focus();
	}

	SuperuserTextField Message( Sandbox.UI.Panel parent, SuperuserModal modal )
	{
		var field = SearchInput.Plain( parent, SuperuserLocale.Text( "Message to everyone" ), "", SuperuserPlayerCommandsWorld.MaximumAnnouncement );
		field.AllowEmojiReplace = false;
		System.Action send = () =>
		{
			if ( Command( SuperuserMenuSections.Data( this ), "announce" ) is null ) return;
			var text = (field.Text ?? "").Trim();
			if ( text == "" ) { field.Focus(); return; }
			var line = "announce " + SuperuserMenuLines.Quote( text );
			if ( modal is not null ) Submit( modal, line );
			else if ( SuperuserMenuSections.Change( this, line, "", "" ) != 0 ) field.Text = "";
		};
		System.Func<string, bool> keys = key =>
		{
			if ( key != "enter" && key != "pad_enter" ) return false;
			send();
			return true;
		};
		field.Keys = keys;
		if ( modal is not null ) modal.AddAction( SuperuserLocale.Text( "Send" ), "primary", send );
		else parent.AddChild( new SuperuserButton( SuperuserLocale.Text( "Send" ), "primary", send ) );
		return field;
	}
}
