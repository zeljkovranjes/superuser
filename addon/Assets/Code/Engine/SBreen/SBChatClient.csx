/// <summary>Own the local overlay only while a working replacement is mounted. Never disable the transport or save project settings.</summary>
public sealed class SBChatClient
{
	SBChatScreen _screen;
	// A reloaded script can retain the overlay and rows but not their interpreted event handlers.
	System.Action _canary;
	float _checked;
	string _style = "";
	string _channels = "[]";
	string _applied;
	string _rejected;
	float _passiveUntil;
	bool _muted;
	string _reason = "";
	List<SBChatRow> _waiting = new List<SBChatRow>();

	public void Stop()
	{
		if ( _screen is not null && _screen.IsValid() ) _screen.GameObject.Destroy();
		_screen = null;
		_style = "";
		_channels = "[]";
		_applied = null;
		_passiveUntil = 0;
		_waiting.Clear();
	}

	public void SetMuted( bool muted, string reason )
	{
		_muted = muted;
		_reason = muted ? reason ?? "" : "";
		if ( Ready() ) _screen.View.SetMuted( _muted, _reason );
	}

	public void Channels( string json )
	{
		if ( string.IsNullOrEmpty( json ) || json.Length > SBMediaClient.MaxReply ) return;
		if ( json[0] == '[' )
		{
			if ( json.Length <= 2048 ) _channels = json;
			return;
		}
		if ( json[0] != '{' ) return;
		try
		{
			var packet = SuperuserJson.Parse( json );
			if ( packet.ContainsKey( "muted" ) )
				SetMuted( packet["muted"].GetValue<bool>(), SuperuserJson.Text( packet, "reason", SuperuserModerationRecord.MaximumReasonLength, "chat" ) );
			else if ( Ready() && packet.ContainsKey( "provider" ) ) _screen.View.MediaReply( json );
		}
		catch ( Exception ) { Log.Warning( "Superuser: invalid chat control packet." ); }
	}

	public void Update( SuperuserHost host )
	{
		var style = host.ChatboxStyle ?? "";
		if ( !Sandbox.Platform.Chat.Enabled || style == "" )
		{
			if ( _screen is not null && _screen.IsValid() && _screen.Passive && Sandbox.Platform.Chat.Enabled && RealTime.Now < _passiveUntil )
			{
				if ( _waiting.Count > 0 && _screen.View is not null )
				{
					var spec = new SBView();
					spec.Args["anchor"] = "top-left";
					spec.Args["compact"] = "true";
					_screen.View.Configure( spec, new Dictionary<string, string>(), false );
					foreach ( var line in _waiting ) _screen.View.Line( line.Sender, line.Name, line.Channel, line.ColorKey, line.Segments, line.Tag, line.Ink );
					_waiting.Clear();
				}
				return;
			}
			if ( _screen is not null ) Stop();
			_rejected = null;
			return;
		}
		if ( style == _rejected ) return;
		if ( _screen is not null && _screen.IsValid() && _screen.Passive )
		{
			_screen.GameObject.Destroy();
			_screen = null;
			_waiting.Clear();
		}
		if ( Ready() && _style == style && _applied == _channels )
		{
			if ( !_screen.View.Typing && RealTime.Now < _checked ) return;
			_checked = RealTime.Now + 0.5f;
			if ( SuperuserUiSystem.CurrentCallback( _canary ) ) return;
		}
		if ( Connection.Local is null || Connection.Local.IsDedicatedServer || SuperuserHost.IsEditing( host.Scene ) ) return;
		if ( _screen is null || !_screen.IsValid() ) _screen = SBChatScreen.CreateIn( host.Scene );
		if ( _screen.View is null ) return;
		try
		{
			var root = SuperuserJson.Parse( style );
			var spec = SBChatLayout.Read( root );
			var routes = new Dictionary<string, string>();
			var rows = SuperuserJson.Array( SuperuserJson.Parse( "{\"routes\":" + _channels + "}" ), "routes", SBChatLayout.MaxChannels, "chat" );
			for ( int i = 0; i < rows.Count; i++ )
			{
				var row = SuperuserJson.Item( rows, i, "chat" );
				var id = SuperuserJson.Text( row, "name", 20, "chat" );
				var prefix = SuperuserJson.Text( row, "prefix", 1, "chat" );
				if ( SBChatText.Channel( id ) && SBChatText.Prefix( prefix ) ) routes[id] = prefix;
			}
			_screen.View.Configure( spec, routes, false );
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
	public void Native( ChatMessageEvent e )
	{
		if ( !Ready() || string.IsNullOrEmpty( e.Message ) ) return;
		var id = SuperuserHostState.PlayerId( e.Sender ) ?? "";
		var name = e.Sender is null ? "" : SBChatText.Clean( e.Sender.DisplayName, 64 );
		_screen.View.Line( id, name, "", "", SBChatText.Plain( SBChatText.Message( e.Message, SBChatText.MaxText ) ) );
		e.Suppress = true;
	}

	public void Receive( SuperuserHost host, string json )
	{
		if ( json is null || json.Length > SBChatText.MaxPacket || Connection.Local is null || Connection.Local.IsDedicatedServer || !Sandbox.Platform.Chat.Enabled ) return;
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
			var tag = sender != "" && root.ContainsKey( "tag" ) ? SuperuserJson.Text( root, "tag", SBStyleBook.Limit, "chat" ) : "";
			var ink = root.ContainsKey( "ink" ) ? SuperuserJson.Text( root, "ink", 7, "chat" ) : "";
			Update( host );
			if ( Ready() )
			{
				var reference = sender != "" && channel == "" && root.ContainsKey( "quoteId" ) ? SuperuserJson.Text( root, "quoteId", 32, "chat" ) : "";
				var reply = reference != "" && root.ContainsKey( "reply" ) ? SuperuserJson.Text( root, "reply", 128, "chat" ) : "";
				_screen.View.Line( sender, name, channel, color, segments, tag, ink, reference, reply );
				return;
			}
			// Without a selected provider the game owns the input. Its overlay cannot display spans; use a
			// non-interactive notification only for rich lines. Drop the entire surface once the last one fades.
			if ( string.IsNullOrEmpty( host.ChatboxStyle ) && (tag != "" || channel != "" || SBChatText.Styled( segments )) )
			{
				if ( _screen is null || !_screen.IsValid() )
				{
					_screen = SBChatScreen.CreateIn( host.Scene );
					_screen.Passive = true;
				}
				_passiveUntil = RealTime.Now + 8.25f;
				if ( _screen.View is not null && _screen.View.Configured ) _screen.View.Line( sender, name, channel, color, segments, tag, ink );
				else if ( _waiting.Count < 48 ) _waiting.Add( new SBChatRow { Sender = sender, Name = name, Channel = channel, ColorKey = color, Segments = segments, Tag = tag, Ink = ink } );
				return;
			}
			// Always keep a plain representation if a replacement is unavailable during startup or teardown.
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
