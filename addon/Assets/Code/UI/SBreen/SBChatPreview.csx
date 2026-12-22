/// <summary>A passive native chat render. No live history, channel subscriptions, input, private data or media requests.</summary>
public sealed class SBChatPreview : Sandbox.UI.Panel
{
	int _revision = -1;
	string _sample;
	bool _expanded;

	public static void Apply( SBGuiWidget widget, SBGuiView view, SBDesign draft, bool open, string sample )
	{
		if ( draft is null ) return;
		SBChatPreview preview = null;
		foreach ( var child in widget.Children ) if ( child is SBChatPreview existing ) { preview = existing; break; }
		if ( preview is null ) preview = widget.AddChild( new SBChatPreview() );
		var revision = view.Mount.Run.Designs.Revision;
		if ( preview._revision == revision && preview._expanded == open && preview._sample == sample ) return;
		preview._revision = revision;
		preview._sample = sample;
		preview._expanded = open;
		preview.Render( draft, sample.ToLowerInvariant() );
	}

	void Render( SBDesign draft, string sample )
	{
		DeleteChildren( true );
		Style.PointerEvents = Sandbox.UI.PointerEvents.None;
		Style.FlexDirection = Sandbox.UI.FlexDirection.Column;
		Style.Width = Sandbox.UI.Length.Percent( 100 );
		Style.Height = Sandbox.UI.Length.Percent( 100 );
		var wire = new JsonObject();
		SBChatSurface.Project( wire, draft );
		var routes = new Dictionary<string, string>();
		for ( int i = 0; i < SBChatLayout.MaxChannels; i++ )
		{
			var key = "route." + i + ".";
			var name = draft.Get( key + "name" );
			var prefix = draft.Get( key + "prefix" );
			if ( SBChatText.Channel( name ) && SBChatText.Prefix( prefix ) ) routes[name] = prefix;
		}
		var view = AddChild( new SBChatView() );
		view.Configure( SBChatLayout.Read( wire ), routes, true, _expanded );
		var alex = SuperuserHostState.PlayerId( Connection.Local ) ?? "";
		var kai = alex;
		var tag = "[gradient:#61ddfb:#9cecc9]Guide[/]";
		var style = Role( draft, "admin", alex );
		if ( sample == "roles" )
		{
			view.Line( kai, "Kai", "", "", SBChatText.Plain( SuperuserLocale.Text( "Any tips for getting started?" ) ), "", "#acbdce", "", "", Role( draft, "player", kai ) );
			view.Line( alex, "Alex", "", "", SBChatText.Plain( SuperuserLocale.Text( "Try the training room." ) ), tag, "#c7b7ef", "", "", style );
			return;
		}
		if ( sample == "media" || sample == "wide" || sample == "tall" || sample == "small" || sample == "loading" || sample == "failed" )
		{
			if ( sample == "media" ) sample = "wide";
			var enabled = view.Layout.Media && view.Layout.Surface.Get( "part.17.when" ) != "Never";
			view.Line( alex, "Alex", "", "", SBChatText.Plain( enabled ? SuperuserLocale.Text( "Look at this!" ) : "https://example.com/image.png" ), tag, "#c7b7ef", "", "", style, enabled ? sample : "" );
			return;
		}
		view.Line( "", "", "", "", SBChatText.Plain( SuperuserLocale.Text( "Kai joined the server." ) ) );
		view.Line( kai, "Kai", "", "", SBChatText.Plain( SuperuserLocale.Text( "Hello!" ) ) );
		view.Line( kai, "Kai", "", "", SBChatText.Plain( SuperuserLocale.Text( "We're meeting on the other side of the harbour. Follow the path down to the old wooden bridge and take the first left." ) ) );
		view.Line( alex, "Alex", "", "", SBChatText.Plain( SuperuserLocale.Text( "On my way. :wave:" ) ), tag, "#c7b7ef", "", "", style );
		view.Line( kai, "Kai", "private", "info", SBChatText.Plain( SuperuserLocale.Text( "@Alex Need directions?" ) ) );
		view.Line( alex, "Alex", "", "", SBChatText.Plain( SuperuserLocale.Text( "Found you! :heart:" ) ), tag, "#c7b7ef", "", "", style );
	}

	static SBChatSenderStyle Role( SBDesign draft, string role, string id )
	{
		var packet = new JsonObject();
		packet["rankTitle"] = JsonValue.Create( role == "admin" ? "Admin" : "Player" );
		var result = new SBChatSenderStyle( packet );
		for ( int pass = 0; pass < 2; pass++ ) for ( int i = 0; i < 32; i++ )
		{
			var key = "style." + i + ".";
			var target = draft.Get( key + "target" );
			if ( target == "" || target != (pass == 0 ? role : id) ) continue;
			var ink = SBChatPaint.Hex( draft.Get( key + "ink" ) );
			var fill = SBChatPaint.Hex( draft.Get( key + "fill" ) );
			var glow = SBChatPaint.Hex( draft.Get( key + "glow" ) );
			var badge = draft.Get( key + "badge" );
			if ( ink != "" ) result.Ink = ink;
			if ( fill != "" ) result.Fill = fill;
			if ( glow != "" ) result.Glow = glow;
			if ( badge != "" ) result.Badge = SBChatText.Clean( badge, 32 );
		}
		return result;
	}

	public static void Picture( Sandbox.UI.Panel parent, SBChatSurface design, string sample )
	{
		var frame = parent.AddChild<Sandbox.UI.Panel>( "sb-chat-sample" );
		var collapsed = design.Get( "collapse" ) == "true";
		frame.Style.Width = Sandbox.UI.Length.Percent( 100 );
		frame.Style.Height = Sandbox.UI.Length.Pixels( collapsed ? 28 : design.ImageHeight );
		SBChatPaint.Apply( frame, design, SBChatSurface.Picture );
		if ( collapsed || sample == "loading" || sample == "failed" )
		{
			SBChatRow.Literal( frame, collapsed ? SuperuserLocale.Text( "Show image" ) : sample == "loading" ? SuperuserLocale.Text( "Loading image..." ) : SuperuserLocale.Text( "Image unavailable" ), "sb-chat-time" );
			return;
		}
		var art = frame.AddChild<Sandbox.UI.Panel>( "sample-sky" );
		var ratio = sample == "tall" ? 0.5f : sample == "wide" ? 2.5f : 1f;
		var crop = design.Get( "imageFit" ) == "Crop";
		var width = crop ? MathF.Max( design.ImageWidth, design.ImageHeight * ratio ) : MathF.Min( design.ImageWidth, design.ImageHeight * ratio );
		if ( sample == "small" && !crop ) width = MathF.Min( 56, width );
		art.Style.Width = Sandbox.UI.Length.Pixels( width );
		art.Style.Height = Sandbox.UI.Length.Pixels( width / ratio );
		art.Style.FlexShrink = 0;
		SuperuserIcons.Add( art, "star" );
	}
}
