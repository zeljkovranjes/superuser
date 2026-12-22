/// <summary>Own the local overlay only while a working replacement is mounted. Never disable the transport or save project settings.</summary>
public sealed class SBChatClient
{
	SBChatScreen _screen;
	// A reloaded script can retain the overlay and rows but not their interpreted event handlers.
	System.Action _canary;
	float _checked;
	string _style = "";
	string _channels = "[]";
	SBHub _routed;
	string _applied;
	string _rejected;
	bool _muted;
	string _reason = "";

	public void Stop()
	{
		Unmount();
		_channels = "[]";
		_routed = null;
	}

	void Unmount()
	{
		if ( _screen is not null && _screen.IsValid() )
		{
			if ( Ready() && _screen.View.Typing ) _screen.View.Dismiss();
			_screen.GameObject.Destroy();
		}
		_screen = null;
		_style = "";
		_applied = null;
	}

	public void SetMuted( bool muted, string reason )
	{
		_muted = muted;
		_reason = muted ? reason ?? "" : "";
		if ( Ready() ) _screen.View.SetMuted( _muted, _reason );
	}

	public void Channels( string json )
	{
		if ( string.IsNullOrEmpty( json ) || json.Length > (json[0] == '{' ? SBChatText.MaxPacket : 2048) ) return;
		if ( json[0] == '[' )
		{
			_channels = json;
			_routed = null;
			Route( SBHub.Find() );
			return;
		}
		if ( json[0] != '{' ) return;
		try
		{
			var packet = SuperuserJson.Parse( json );
			if ( packet.ContainsKey( "rejected" ) && Ready() ) _screen.View.Rejected( SuperuserJson.Text( packet, "rejected", SBChatText.MaxText, "chat" ) );
			if ( packet.ContainsKey( "muted" ) )
				SetMuted( packet["muted"].GetValue<bool>(), SuperuserJson.Text( packet, "reason", SuperuserModerationRecord.MaximumReasonLength, "chat" ) );
		}
		catch ( Exception ) { Log.Warning( "Superuser: invalid chat control packet." ); }
	}

	void Route( SBHub hub )
	{
		if ( hub is null || hub == _routed ) return;
		try { hub.Gui.Routes( ReadRoutes( true ) ); }
		catch ( Exception )
		{
			_channels = "[]";
			hub.Gui.Routes( new Dictionary<string, string>() );
			Log.Warning( "Superuser: invalid channel list." );
		}
		_routed = hub;
	}

	Dictionary<string, string> ReadRoutes( bool publicOnly )
	{
		var routes = new Dictionary<string, string>();
		var rows = SuperuserJson.Array( SuperuserJson.Parse( "{\"routes\":" + _channels + "}" ), "routes", SBChatLayout.MaxChannels, "chat" );
		for ( int i = 0; i < rows.Count; i++ )
		{
			var row = SuperuserJson.Item( rows, i, "chat" );
			if ( publicOnly && (!row.ContainsKey( "public" ) || !row["public"].GetValue<bool>()) ) continue;
			var id = SuperuserJson.Text( row, "name", 20, "chat" );
			var prefix = SuperuserJson.Text( row, "prefix", 1, "chat" );
			if ( SBChatText.Channel( id ) && SBChatText.Prefix( prefix ) ) routes[id] = prefix;
		}
		return routes;
	}

	public void Update( SuperuserHost host )
	{
		var style = SBGuiPreferences.Hidden() ? "" : host.ChatboxStyle ?? "";
		var gui = host.Scene.Get<SBGuiScreen>();
		if ( gui is not null && gui.Hub.IsValid() )
		{
			Route( gui.Hub );
			if ( gui.Hub.Gui.Replaces( "chat" ) ) style = "";
		}
		if ( !Sandbox.Platform.Chat.Enabled || style == "" )
		{
			if ( _screen is not null ) Unmount();
			_rejected = null;
			return;
		}
		if ( style == _rejected ) return;
		if ( Ready() && _style == style && _applied == _channels )
		{
			if ( !_screen.View.Typing && RealTime.Now < _checked ) return;
			_checked = RealTime.Now + 0.5f;
			if ( SuperuserUiSystem.CurrentCallback( _canary ) ) return;
		}
		if ( !SuperuserHost.HasLocalPlayer() || SuperuserHost.IsEditing( host.Scene ) ) return;
		if ( _screen is null || !_screen.IsValid() ) _screen = SBChatScreen.CreateIn( host.Scene );
		if ( _screen.View is null ) return;
		try
		{
			if ( Ready() && _style == style && SuperuserUiSystem.CurrentCallback( _canary ) )
				_screen.View.Routes( ReadRoutes( false ) );
			else
				_screen.View.Configure( SBChatLayout.Read( SuperuserJson.Parse( style ) ), ReadRoutes( false ), false );
			_screen.View.SetMuted( _muted, _reason );
			_canary = () => { };
			_applied = _channels;
			_style = style;
			_rejected = null;
		}
		catch ( Exception error )
		{
			Stop();
			_rejected = style;
			Log.Warning( "Chatbox rejected: " + error.Message );
		}
	}

	bool Ready() => _style != "" && _screen is not null && _screen.IsValid() && _screen.View is not null && _screen.View.IsValid();

	// AddText (private notices, replies and PMs) is a *local* event. Only draw it, never send it back to the host
	// or enter the VM. The same applies to a client receiving a native game broadcast.
	public void Native( SuperuserHost host, ChatMessageEvent e )
	{
		if ( string.IsNullOrEmpty( e.Message ) ) return;
		Update( host );
		if ( !Ready() ) return;
		var id = SuperuserHostState.PlayerId( e.Sender ) ?? "";
		var name = e.Sender is null ? "" : SBChatText.Clean( e.Sender.DisplayName, 64 );
		_screen.View.Line( id, name, "", "", SBChatText.Plain( SBChatText.Message( e.Message, SBChatText.MaxText ) ) );
		e.Suppress = true;
	}

	public void Receive( SuperuserHost host, string json )
	{
		if ( json is null || json.Length > SBChatText.MaxPacket || !SuperuserHost.HasLocalPlayer() || !Sandbox.Platform.Chat.Enabled ) return;
		try
		{
			var root = SuperuserJson.Parse( json );
			var sender = SuperuserJson.Text( root, "sender", 20, "chat" );
			var name = SBChatText.Clean( SuperuserJson.Text( root, "name", 64, "chat" ), 64 );
			var channel = SuperuserJson.Text( root, "channel", 20, "chat" );
			var color = SuperuserJson.Text( root, "color", 16, "chat" );
			if ( sender != "" && !SuperuserSteamId.IsValid( sender ) ) return;
			if ( channel == "private" ? sender == "" : channel != "" && !SBChatText.Channel( channel ) ) return;
			var segments = SBChatText.Read( root, sender );
			if ( sender != "" && channel != "private" && root.ContainsKey( "public" ) && root["public"].GetValue<bool>() )
			{
				var hub = SBHub.Find();
				if ( hub is not null && hub.Gui.Chat( sender, name, channel, SBChatText.Body( segments ) ) ) return;
			}
			Update( host );
			if ( Ready() )
			{
				var tag = sender != "" && root.ContainsKey( "tag" ) ? SuperuserJson.Text( root, "tag", SBStyleBook.Limit, "chat" ) : "";
				var ink = root.ContainsKey( "ink" ) ? SuperuserJson.Text( root, "ink", 7, "chat" ) : "";
				var reference = sender != "" && channel == "" && root.ContainsKey( "quoteId" ) ? SuperuserJson.Text( root, "quoteId", 32, "chat" ) : "";
				var reply = reference != "" && root.ContainsKey( "reply" ) ? SuperuserJson.Text( root, "reply", 128, "chat" ) : "";
				var style = sender != "" && root.ContainsKey( "rankTitle" ) ? new SBChatSenderStyle( root ) : null;
				_screen.View.Line( sender, name, channel, color, segments, tag, ink, reference, reply, style, "", root.ContainsKey( "restricted" ) );
				return;
			}
			// Keep routed and module messages in the same native history as ordinary chat.
			var line = new StringBuilder();
			if ( channel != "" ) line.Append( "[" + channel + "] " );
			line.Append( sender == "" ? "[Module: " + name + "] " : name + ": " );
			foreach ( var item in segments.Items )
			{
				var kind = SBChatText.Field( item, "type" );
				if ( kind != "avatar" ) line.Append( kind == "badge" ? "[" + item.Text + "] " : item.Text );
			}
			Sandbox.Platform.Chat.AddText( line.ToString() );
		}
		catch ( Exception error ) { Log.Warning( "Invalid chat line: " + error.Message ); }
	}
}
