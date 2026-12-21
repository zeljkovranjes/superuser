public static class SBChatLayoutTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var source = "module \"conversation\" {} settings { rows:int=6 hosts:string=\"\" } "
			+ "ui.chatbox(visibleRows:settings.rows,fade:9,fadeTime:1.5,groupSeconds:45,movable:true,rich:true,completion:true,"
			+ "media:true,mediaHosts:settings.hosts,mediaMB:4,mediaCooldown:2.5,wheelKey:\"F6\",rankColor:true)";
		var provider = SBCompiler.Compile( source );
		if ( provider.Requires != "" ) failures.Add( "Following the active player tag must not require its module to be installed." );
		var hosts = "media.giphy.com,media.discordapp.net,i.imgur.com,steamuserimages-a.akamaihd.net";
		var values = new Dictionary<string, string>();
		values["settings.rows"] = "8";
		values["settings.hosts"] = hosts;
		var spec = provider.Ui[0];
		var layout = new SBChatLayout( SBChatLayout.Read( SBChatLayout.Project( spec, values ) ) );
		if ( layout.VisibleRows != 8 || layout.MediaHosts != hosts || layout.MediaMB != 4 || layout.MediaCooldown != 2.5f || layout.WheelKey != "f6"
			|| !layout.Media || !layout.Movable || !layout.Rich || !layout.Completion || !layout.RankColor )
			failures.Add( "A bound chatbox must retain user settings, including approved host lists longer than 64 characters, across the wire." );
		if ( layout.Expired( 9f ) || layout.Expired( 10.49f ) || !layout.Expired( 10.5f ) )
			failures.Add( "Each closed chat row must survive both its hold and its fade interval." );
		if ( !layout.Group( "A", "A", "", "", 45f, true ) || layout.Group( "A", "A", "", "", 45.1f, true ) || layout.Group( "A", "B", "", "", 1f, false )
			|| layout.Group( "A", "A", "private", "", 1f, false ) || layout.Group( "", "", "", "", 1f, true ) )
			failures.Add( "A new sender, channel, system notice or elapsed time must restore the chat identity header." );
		if ( !layout.Group( "A", "A", "", "", 8.9f, false ) || layout.Group( "A", "A", "", "", 9f, false )
			|| layout.Group( "A", "A", "", "", 12f, false ) || !layout.Group( "A", "A", "", "", 12f, true ) )
			failures.Add( "Passive chat must keep a group together without reviving faded messages. History keeps its longer grouping interval." );

		values["settings.hosts"] = new string( 'a', 257 );
		values["settings.rows"] = "10000";
		spec.Args["wheelKey"] = "escape";
		spec.Args["mediaMB"] = "200";
		spec.Args["mediaCooldown"] = "-99";
		spec.Args["fade"] = "0";
		spec.Args["groupSeconds"] = "0";
		var bounded = new SBChatLayout( SBChatLayout.Read( SBChatLayout.Project( spec, values ) ) );
		if ( bounded.MediaHosts != "" || bounded.VisibleRows > 16 || bounded.MediaMB > 10 || bounded.MediaCooldown < 0 || bounded.WheelKey != "" )
			failures.Add( "An oversized allowlist must fail closed and cannot bypass media, hotkey or row limits." );
		if ( bounded.Expired( 1000f ) || bounded.Group( "A", "A", "", "", 0f, false ) )
			failures.Add( "Zero hold and grouping intervals must disable expiry and grouping independently." );
		var platform = SBCompiler.Compile( "module \"docked\" {} ui.chatbox(anchor:\"platform\",maxHeight:400,fade:8,fadeTime:0.3)" ).Ui[0];
		var docked = new SBChatLayout( SBChatLayout.Read( SBChatLayout.Project( platform, values ) ) );
		if ( !docked.PlatformAnchor || docked.Height != 400f || docked.Expired( 8.2f ) || !docked.Expired( 8.4f ) )
			failures.Add( "The platform dock must retain its history cap and fractional fade interval over the wire." );
		platform.Args["movable"] = "true";
		var movable = new SBChatLayout( SBChatLayout.Read( SBChatLayout.Project( platform, values ) ) );
		if ( !movable.PlatformAnchor || !movable.Movable || bounded.PlatformAnchor ) failures.Add( "A resizable chat must retain its platform anchor." );
		Reject( failures, "ui.chatbox(visibleRows:true)" );
		Reject( failures, "ui.chatbox(wheelKey:1)" );
		Reject( failures, "chat.channel(\"private\",\"$\")" );
		return failures;
	}

	static void Reject( List<string> failures, string declaration )
	{
		try { SBCompiler.Compile( "module \"conversation\" {} " + declaration ); }
		catch ( Exception ) { return; }
		failures.Add( "Accepted an unsafe chat declaration: " + declaration );
	}
}
