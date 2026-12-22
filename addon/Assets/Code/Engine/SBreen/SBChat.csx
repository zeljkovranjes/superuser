/// <summary>One router per Superuser host, not a global. All input still comes through Platform.Chat.Say and the
/// game's IChatEvent; only the host can create a rich line. No client supplies a sender, channel, audience or style.</summary>
public sealed class SBChat
{
	public const string Selector = "chatbox.active";
	const string Default = "Default";
	List<SBChatHook> _hooks = new List<SBChatHook>();
	Dictionary<string, SBChatChannel> _channels = new Dictionary<string, SBChatChannel>();
	HashSet<string> _reserved = new HashSet<string>();
	HashSet<string> _claimed = new HashSet<string>();
	string _providers = "";
	SBInstance _provider;
	SBLabelBinding _label;
	int _version = -1;
	int _catalog = -1;
	string _ranks;
	string _layout = "";
	bool _gui;
	SBChatLayout _options;
	SBChatDesign _design;
	Dictionary<string, float> _posted;
	SBChatQuotes _quotes;

	public void Stop()
	{
		_posted = null;
		_quotes = null;
	}

	public void Forget( string key ) => _posted?.Remove( key );

	static SuperuserModerationRecord Mute( SuperuserHostState state, string id )
	{
		return id is null ? null : state.Data.Ledger.Active( id, SuperuserModerationKind.VoiceGag, SuperuserHostState.Now() );
	}

	public static void Restriction( SuperuserHost host, Connection player, SuperuserModerationRecord record )
	{
		var update = new JsonObject();
		update["muted"] = JsonValue.Create( record is not null );
		update["reason"] = JsonValue.Create( record?.Reason ?? "" );
		using ( Rpc.FilterInclude( player ) ) host.ChatChannels( update.ToJsonString() );
	}

	public bool Blocked( SuperuserHost host, Connection player )
	{
		var mute = Mute( host.State, SuperuserHostState.PlayerId( player ) );
		if ( mute is null ) return false;
		host.State.Notify( host, player, SBChatText.Muted( mute.Reason ) );
		return true;
	}

	bool AcceptMedia( SuperuserHost host, Connection player, SBValue segments )
	{
		if ( player is null || _options is null || (_design is null && _options.MediaCooldown <= 0) || !SBMediaPolicy.HasMedia( segments, _options ) ) return true;
		if ( _design is not null && !_design.MayPost( host.State, SuperuserHostState.PlayerId( player ) ) )
		{
			host.State.Notify( host, player, "You do not have permission to post images or GIFs." );
			return false;
		}
		if ( _options.MediaCooldown <= 0 ) return true;
		_posted ??= new Dictionary<string, float>();
		var key = player.Id.ToString();
		if ( _posted.ContainsKey( key ) && RealTime.Now - _posted[key] < _options.MediaCooldown )
		{
			host.State.Notify( host, player, "Wait before sending another image or GIF." );
			return false;
		}
		_posted[key] = RealTime.Now;
		return true;
	}

	// One core owner-only setting uses the regular Settings rail, validation, persistence and journal. Rebuild its
	// choices without touching the saved value: unavailable providers resolve to Default, never to another module.
	public static void Refresh( SuperuserHostState state )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || host.State is null ) return;
		host.Chatbox.Index( state );
		if ( state.IsReady ) host.Chatbox.Publish( host );
	}

	void Index( SuperuserHostState state )
	{
		_version = -1;
		_hooks.Clear();
		var choices = new List<string> { Default };
		foreach ( var module in state.Modules.Scripts.Active )
		{
			if ( module.Failed ) continue;
			foreach ( var spec in module.Program.Ui )
			{
				if ( spec.Kind != "ui.chatbox" ) continue;
				choices.Add( Choice( module.Program.Id ) );
				break;
			}
			foreach ( var handler in module.Program.Events )
			{
				if ( handler.Name != "chat.send" ) continue;
				var index = _hooks.Count;
				while ( index > 0 && _hooks[index - 1].Handler.Priority < handler.Priority ) index--;
				_hooks.Insert( index, new SBChatHook { Module = module, Handler = handler } );
			}
		}
		var list = string.Join( ",", choices );
		var settings = state.Settings.Registry;
		if ( list == _providers && settings.Definition( Selector ) is not null ) return;
		_providers = list;
		settings.Unregister( "chatbox" );
		settings.Declare( new SuperuserSettingDefinition( "chatbox", Selector, "choice", Default, 0, 0, list, "Chat", "settings",
			"Active Chatbox", "Choose one active module for all players. Default keeps the game's own chat. Unavailable modules fall back to Default.", false ).ForOwners(), state.Data.Settings );
		state.Settings.Changed();
	}

	static string Choice( string id ) => id == "default" ? "module:default" : id;

	public static void Update( SuperuserHost host )
	{
		if ( host.State is null || !host.State.IsReady ) return;
		var router = host.Chatbox;
		if ( router._providers == "" ) router.Index( host.State );
		if ( router._provider is not null && router._provider.Failed ) router.Index( host.State );
		router.Publish( host );
	}

	void Publish( SuperuserHost host )
	{
		var state = host.State;
		var changed = _version != state.Settings.Version;
		if ( changed )
		{
			_version = state.Settings.Version;
			var selected = state.Settings.Registry.Value( Selector );
			var previous = _provider;
			_provider = null;
			_layout = "";
			_options = null;
			_design = null;
			_gui = false;
			var allow = SBOverrides.Allowed( state, "chat" ) && SBOverrides.Allowed( state, "hud" );
			_channels.Clear();
			_label = null;
			var names = new HashSet<string>();
			foreach ( var module in state.Modules.Scripts.Active )
			{
				if ( module.Failed ) continue;
				if ( allow && module.Gui is not null && module.Program.Capabilities.Contains( "events.gui.chat" ) ) _gui = true;
				if ( module.Program.Ui.Count == 0 ) continue;
				var program = module.Program;
				var settings = new Dictionary<string, string>();
				foreach ( var setting in program.Settings )
				{
					var key = program.Id + "." + setting.Name;
					var definition = state.Settings.Registry.Definition( key );
					if ( definition is not null && definition.Module == program.Id ) settings["settings." + setting.Name] = state.Settings.Registry.Value( key );
				}
				foreach ( var spec in program.Ui )
				{
					if ( spec.Kind == "ui.chatbox" && allow && selected == Choice( program.Id ) && _provider is null )
					{
						var layout = SBChatLayout.Project( spec, settings );
						if ( program.Capabilities.Contains( "gui.chatPreview" ) && module.Designs?.Active is not null )
							_design = new SBChatDesign( module.Designs.Active, layout );
						layout["provider"] = JsonValue.Create( program.Id );
						_layout = layout.ToJsonString();
						_options = new SBChatLayout( SBChatLayout.Read( layout ) );
						_provider = module;
						_label = SBLabelBinding.Find( state, spec.Args.ContainsKey( "label" ) ? spec.Args["label"] : "" );
					}
					if ( spec.Kind != "chat.channel" ) continue;
					var view = new SBViewWire { Spec = spec };
					var prefix = view.Arg( "prefix", 1, "" );
					var id = view.Arg( "id", 0, "" );
					if ( !SBChatText.Prefix( prefix ) ) continue;
					_reserved.Add( prefix );
					if ( !SBChatText.Channel( id ) || _channels.Count >= SBChatLayout.MaxChannels || !names.Add( id ) || _channels.ContainsKey( prefix ) )
					{
						module.Fail( "Invalid or conflicting chat channel: " + id );
						break;
					}
					var color = view.Arg( "color", 3, "accent" );
					if ( settings.ContainsKey( color ) ) color = settings[color];
					_channels[prefix] = new SBChatChannel { Module = module, Prefix = prefix, Name = id, Permission = view.Arg( "perm", 2, "" ),
						Color = SBChatLayout.Color( color ) ? color : "accent" };
				}
			}
			if ( _provider is not null && _provider.Failed ) { _layout = ""; _options = null; _label = null; _design = null; }
			if ( _design is not null )
			{
				_claimed.Clear();
				foreach ( var prefix in _reserved ) _claimed.Add( prefix );
				foreach ( var prefix in _provider.Designs.Metadata.Get( "retired" ) ) _claimed.Add( prefix );
				_design.Routes( _provider, _channels, _claimed, names );
			}
			if ( _provider != previous || _options is null || !_options.Media ) Stop();
			host.ChatboxStyle = _layout;
		}
		if ( _layout == "" && !_gui || !changed && _ranks == host.Ranks && _catalog == state.CatalogsSent ) return;
		_ranks = host.Ranks;
		_catalog = state.CatalogsSent;
		foreach ( var player in state.Players() )
		{
			var rows = new JsonArray();
			var id = SuperuserHostState.PlayerId( player );
			foreach ( var route in _channels.Values )
			{
				if ( !route.Allows( state, id ) ) continue;
				var item = new JsonObject();
				item["name"] = JsonValue.Create( route.Name );
				item["prefix"] = JsonValue.Create( route.Prefix );
				if ( route.Permission == "" ) item["public"] = JsonValue.Create( true );
				rows.Add( item );
			}
			using ( Rpc.FilterInclude( player ) ) host.ChatChannels( rows.ToJsonString() );
		}
	}

	static void RejectChannel( SuperuserHost host, Connection sender, string text )
	{
		if ( host is null || sender is null ) return;
		host.State.Notify( host, sender, "That chat channel is unavailable. Check the shortcut or choose another channel." );
		var packet = new JsonObject();
		packet["rejected"] = JsonValue.Create( SBChatText.Message( text, SBChatText.MaxText ) );
		using ( Rpc.FilterInclude( sender ) ) host.ChatChannels( packet.ToJsonString() );
	}

	public SBChatPending Capture( ChatMessageEvent e, string text )
	{
		// A recently removed channel must not turn a private message into a public line.
		var prefix = text.Substring( 0, 1 );
		var claimed = _design is null ? _reserved.Contains( prefix ) : SBChatText.Shortcut( text, _claimed );
		var channel = claimed && _channels.ContainsKey( prefix ) ? _channels[prefix] : null;
		var host = SuperuserHost.Find( Game.ActiveScene );
		var state = host?.State;
		if ( channel is null && claimed )
		{
			e.Suppress = true;
			RejectChannel( host, e.Sender, _options?.Rich == true ? SBChatText.FromRelay( e.Message ) : e.Message );
			return null;
		}
		if ( channel is null && prefix == "@" )
		{
			if ( state is null || _options?.Rich != true || text.Length == 1 || char.IsWhiteSpace( text[1] ) ) return null;
			var online = new SBChatCompletionPlayers();
			var visible = state.Vanish.Count == 0 || state.Vanish.MayFind( state, SuperuserHostState.PlayerId( e.Sender ) );
			foreach ( var player in state.Players() )
			{
				var member = SuperuserHostState.PlayerId( player );
				if ( member is not null && (visible || !state.Vanish.IsVanished( member )) ) online.Add( member, player.DisplayName );
			}
			if ( online.Mention( text, 0 ) == "" ) return null;
		}
		var interactions = state?.Modules.Scripts.Interactions;
		// A player tag alone must never intercept the game's own chat relay.
		var held = channel is not null || _hooks.Count != 0 || _layout != "" || interactions is not null && interactions.PrivateChat() || GuiListener( state );
		if ( held ) e.Suppress = true;
		return new SBChatPending { Event = e, Sender = e.Sender, Raw = _options?.Rich == true ? SBChatText.FromRelay( e.Message ) : e.Message, Channel = channel, Held = held, Group = interactions?.Channel( e.Sender ) };
	}

	bool GuiListener( SuperuserHostState state )
	{
		if ( !_gui || !SBOverrides.Allowed( state, "chat" ) ) return false;
		foreach ( var module in state.Modules.Scripts.Active )
			if ( module.Gui is not null && module.Program.Capabilities.Contains( "events.gui.chat" ) )
				foreach ( var player in Connection.All ) if ( module.Gui.Allowed( player ) ) return true;
		return false;
	}

	public void Finish( SuperuserHost host, SBChatPending pending )
	{
		var e = pending.Event;
		if ( !SBChatText.Available( pending.Held, e.Suppress, e.RecipientFilter is not null ) ) return;
		// Later listeners may filter or edit text, but cannot transfer a queued message to another player.
		var sender = pending.Sender;
		var text = e.Message ?? "";
		if ( _options?.Rich == true && text.Contains( '\\' ) ) text = SBChatText.FromRelay( text );
		if ( e.Sender != sender && text != pending.Raw ) return;
		var state = host.State;
		var id = SuperuserHostState.PlayerId( sender );
		if ( id is null || Blocked( host, sender ) ) return;
		var route = pending.Channel;
		if ( pending.Group != state.Modules.Scripts.Interactions?.Channel( sender ) ) return;
		var raw = pending.Raw.Trim();
		var quoted = "";
		if ( raw.StartsWith( SBChatQuotes.Marker ) )
		{
			if ( route is not null || pending.Group is not null || _options?.Rich != true ) return;
			quoted = _quotes?.Resolve( sender.Id, raw ) ?? "";
			if ( quoted == "" )
			{
				state.Notify( host, sender, "That message is no longer available to quote." );
				return;
			}
			raw = raw.Substring( SBChatQuotes.HeaderLength ).Trim();
			if ( !SBChatText.CanQuote( raw ) ) return;
		}
		if ( pending.Group is null && SBChatText.Public( raw, route is null ? "public" : route.Name, route is null ? "" : route.Permission ) )
			state.Activity.Write( state, "chat", sender, quoted == "" ? pending.Raw : raw, null, "" );
		if ( !pending.Held ) return;
		if ( route is not null && (!route.Allows( state, id ) || !_channels.ContainsKey( route.Prefix )
			|| _channels[route.Prefix].Module.Program.Id != route.Module.Program.Id || _channels[route.Prefix].Permission != route.Permission
			|| _channels[route.Prefix].Name != route.Name || !_channels[route.Prefix].Allows( state, id )) )
		{
			RejectChannel( host, sender, pending.Raw );
			return;
		}
		text = text.Trim();
		if ( quoted != "" )
		{
			if ( _quotes.Resolve( sender.Id, text ) != quoted ) return;
			text = text.Substring( SBChatQuotes.HeaderLength ).Trim();
			if ( !SBChatText.CanQuote( text ) ) return;
		}
		if ( route is not null )
		{
			if ( !text.StartsWith( route.Prefix ) ) return;
			text = text.Substring( 1 ).Trim();
		}
		text = SBChatText.Message( text, SBChatText.MaxText ).Trim();
		if ( text == "" ) return;
		var color = text[0] == '#' && state.Has( id, "chatbox.color" );
		var msg = new SBChatMessage { Sender = id, Text = text, Route = route, Channel = route is null ? "public" : route.Name, Segments = SBChatText.Typed( text, color ) };
		foreach ( var hook in _hooks )
		{
			var module = hook.Module;
			// A module cannot use the public pipeline to eavesdrop on another module's restricted channel.
			if ( pending.Group is not null || !module.Enabled( hook.Handler.Gate ) || (route is not null && route.Permission != "" && route.Module.Program.Id != module.Program.Id) ) continue;
			var before = msg.Segments;
			module.Chat = msg;
			try { module.ChatEvent( hook.Handler, sender ); }
			finally { module.Chat = null; }
			if ( module.Failed )
			{
				msg.Segments = before;
				msg.Cancelled = false;
				if ( _provider is not null && _provider.Failed ) host.ChatboxStyle = "";
			}
			if ( msg.Cancelled ) return;
		}
		if ( AcceptMedia( host, sender, msg.Segments ) ) Deliver( host, route, sender, "", msg.Segments, null, false, quoted );
	}

	public static SBValue Call( SBInstance module, string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		var msg = module.Chat;
		if ( name.StartsWith( "msg." ) && msg is null ) throw new Exception( "No chat event is active." );
		switch ( name )
		{
			case "msg.sender": return new SBValue( "player", msg.Sender );
			case "msg.text": return new SBValue( "string", msg.Text );
			case "msg.channel": return new SBValue( "string", msg.Channel );
			case "msg.segments": return msg.Segments;
			case "msg.cancel": msg.Cancelled = true; break;
			case "msg.setSegments": msg.Segments = SBChatText.Validate( args[0], msg.Sender ); break;
			case "chat.timestamp":
				var format = named.ContainsKey( "format" ) ? named["format"].Text : "HH:mm";
				return SBChatText.Segment( "timestamp", SBChatText.Clock( format, DateTime.UtcNow ), null );
			case "chat.avatar":
				if ( args[0].Kind != "player" || module.State.FindPlayer( args[0].Text ) is null ) throw new Exception( "An avatar requires an online player." );
				return SBChatText.Segment( "avatar", args[0].Text, null );
			case "chat.span": case "chat.badge": case "chat.gradient": return SBChatText.Segment( name.Substring( 5 ), args[0].Text, named );
			case "chat.muted": return SBDataValue.Bool( Mute( module.State, args[0].Text ) is not null );
			case "chat.broadcast": case "chat.sendTo": case "chat.private":
				module.SpendMessage();
				var host = SuperuserHost.Find( Game.ActiveScene );
				if ( host is null || !SuperuserHost.IsHostMachine() ) throw new Exception( "Chat host is unavailable." );
				var caller = module.Caller;
				var id = SuperuserHostState.PlayerId( caller );
				var mute = Mute( module.State, id );
				if ( mute is not null )
				{
					if ( module.IsCommand ) Superuser.Refuse( "denied", SBChatText.Muted( mute.Reason ) );
					break;
				}
				var direct = name == "chat.private";
				var recipients = name == "chat.broadcast" ? null : Players( args[0] );
				if ( direct )
				{
					if ( !module.IsCommand || id is null || args[0].Kind != "player" || !module.Named( args[0] ) )
						throw new Exception( "A private message requires a caller and an explicit player." );
					var target = module.State.FindPlayer( args[0].Text );
					var sessions = module.State.Modules.Scripts.Interactions;
					if ( target is null || sessions?.Channel( target ) != sessions?.Channel( caller ) )
					{
						Superuser.Refuse( "denied", "That player is not available." );
						break;
					}
					recipients.Add( id );
				}
				var segments = SBChatText.Validate( args[args.Count - 1], direct ? id : "" );
				if ( host.Chatbox.AcceptMedia( host, caller, segments ) )
					Deliver( host, msg?.Route, direct ? caller : null, module.Program.Id, segments, recipients, direct );
				break;
			default: throw new Exception( "Unsupported chat operation." );
		}
		return new SBValue( "nil", "" );
	}

	static HashSet<string> Players( SBValue arg )
	{
		var ids = new HashSet<string>();
		if ( arg.Kind == "player" ) ids.Add( arg.Text );
		else
		{
			if ( arg.Kind != "array" || arg.Items is null || arg.Items.Count > SuperuserArgumentParser.MaximumOnlinePlayers ) throw new Exception( "Expected a list of players." );
			foreach ( var value in arg.Items )
			{
				if ( value.Kind != "player" ) throw new Exception( "Expected a player handle." );
				ids.Add( value.Text );
			}
		}
		return ids;
	}

	static void Deliver( SuperuserHost host, SBChatChannel route, Connection sender, string source, SBValue segments, HashSet<string> recipients, bool direct = false, string quoted = "" )
	{
		var packet = new JsonObject();
		var id = SuperuserHostState.PlayerId( sender ) ?? "";
		packet["sender"] = JsonValue.Create( id );
		if ( id != "" )
		{
			if ( host.Chatbox._design is not null ) host.Chatbox._design.Decorate( host.State, id, packet );
			var tag = host.Chatbox._label?.Resolve( id ) ?? "";
			if ( tag != "" ) packet["tag"] = JsonValue.Create( tag );
			if ( tag != "" || host.Chatbox._options?.RankColor == true )
				packet["ink"] = JsonValue.Create( SBStyles.Color( host.State, host.State.Resolver.RankGroup( id ) ) );
		}
		packet["name"] = JsonValue.Create( sender is null ? source : SBChatText.Clean( sender.DisplayName, 64 ) );
		packet["channel"] = JsonValue.Create( direct ? "private" : route is null ? "" : route.Name );
		if ( route is not null && route.Permission != "" ) packet["restricted"] = JsonValue.Create( true );
		packet["color"] = JsonValue.Create( route is null ? "" : route.Color );
		packet["segments"] = SBChatText.Pack( segments );
		var interactions = host.State.Modules.Scripts.Interactions;
		var isolate = sender is not null && interactions is not null && interactions.PrivateChat();
		var group = isolate ? interactions.Channel( sender ) : null;
		if ( host.Chatbox._design is not null && (group is not null || recipients is not null) ) packet["restricted"] = JsonValue.Create( true );
		if ( id != "" && !direct && !isolate && recipients is null && (route is null || route.Permission == "") && !host.State.Vanish.IsVanished( id ) && SBOverrides.Allowed( host.State, "chat" ) )
			packet["public"] = JsonValue.Create( true );
		if ( id != "" && !direct && route is null && recipients is null && !isolate && host.Chatbox._options?.Rich == true )
		{
			var book = host.Chatbox._quotes ??= new SBChatQuotes();
			packet["quoteId"] = JsonValue.Create( book.Record( sender.DisplayName, segments ) );
			foreach ( var player in host.State.Players() ) book.Include( player.Id );
			if ( quoted != "" ) packet["reply"] = JsonValue.Create( quoted );
		}
		var json = packet.ToJsonString();
		if ( json.Length > SBChatText.MaxPacket ) throw new Exception( "Chat message is too large." );
		if ( !isolate && recipients is null && route is null ) { host.ChatLine( json ); return; }
		foreach ( var target in host.State.Players() )
		{
			var recipient = SuperuserHostState.PlayerId( target );
			if ( isolate && interactions.Channel( target ) != group ) continue;
			if ( recipients is not null && !recipients.Contains( recipient ) ) continue;
			if ( route is not null && !route.Allows( host.State, recipient ) ) continue;
			using ( Rpc.FilterInclude( target ) ) host.ChatLine( json );
		}
	}
}
