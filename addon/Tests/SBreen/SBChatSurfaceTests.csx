public static class SBChatSurfaceTests
{
	public static List<string> Preview()
	{
		var failures = new List<string>();
		var source = "module \"conversation\" {} gui.surface(\"design\",layer:\"panel\") ui.chatbox() "
			+ "on(\"gui.open\")(surface:string){gui.schema(\"width:int:264:880=400;media:bool=true;gifs:bool=false;images:bool=true;part.*.ink:text:9=;route.*.permission:text:48=;style.*.target:text:48=\")} "
			+ "on(\"gui.render\")(surface:string){gui.region(\"frame\") gui.region(\"screen\") gui.chatPreview(\"preview\",false,\"Tall\") gui.css(\"position:absolute;width:{width}px\") gui.grip(\"drag\",true) gui.end() gui.end()}";
		var module = SBCompiler.Compile( source );
		var projected = SBCompiler.Compile( module.GuiSource );
		var session = new SBDesignSession( projected.Gui.Designs );
		var run = new SBGuiRun( projected, projected.Gui.Surfaces["design"], new SBGuiState(), new SBGuiReadout() ) { Workbench = true, Designs = session };
		run.Fire( "gui.open", SBDataValue.Text( "design" ) );
		run.Render( 1 );
		var preview = run.Tree.Nodes["preview"];
		if ( preview.Text != "false" || preview.Hint != "Tall" || preview.Inline["width"] != "400px" || preview.Grip != "drag" || !preview.Resize ) failures.Add( "Closed media previews must be movable and use the current draft width." );
		session.Edit( "set", "width", "720" );
		run.Render( 2 );
		if ( run.Tree.Nodes["preview"].Inline["width"] != "720px" || session.Active.Get( "width" ) != "400" ) failures.Add( "A resized draft must refresh the preview without changing live chat." );
		var draft = session.Draft;
		draft.Set( "route.0.permission", "admin.private" );
		draft.Set( "style.0.target", "76561198000000001" );
		draft.Set( "part.1.ink", "#ffaacc" );
		var wire = new JsonObject();
		SBChatSurface.Project( wire, draft );
		var json = wire.ToJsonString();
		if ( json.Contains( "admin.private" ) || json.Contains( "76561198000000001" ) ) failures.Add( "Do not broadcast assignments or channel requirements in chat styles." );
		var layout = new SBChatLayout( SBChatLayout.Read( wire ) );
		if ( layout.Width != 720 || layout.Surface.Get( "part.1.ink" ) != "#ffaacc" || layout.Picker ) failures.Add( "A saved draft lost the name color, width or independent GIF switch." );
		if ( layout.Surface.Columns ) failures.Add( "Changing a name color switched the layout." );
		if ( SBMediaPolicy.Allowed( "https://i.imgur.com/a.gif", layout ) || !SBMediaPolicy.Allowed( "https://i.imgur.com/a.png", layout ) ) failures.Add( "Disabling GIFs must not disable ordinary images." );
		var minimal = new JsonObject();
		var reduced = draft.Copy();
		reduced.Set( "part.1.ink", "" );
		SBChatSurface.Project( minimal, reduced );
		var defaults = new SBChatLayout( SBChatLayout.Read( minimal ) );
		if ( defaults.Surface.Columns || defaults.Surface.Get( "position" ) != "Platform" ) failures.Add( "An unrelated module editing only width or media must keep native row order and placement." );
		reduced.Set( "media", "false" );
		SBChatSurface.Project( minimal, reduced );
		var disabled = new SBChatLayout( SBChatLayout.Read( minimal ) );
		if ( disabled.Picker || SBMediaPolicy.Allowed( "https://i.imgur.com/a.png", disabled ) ) failures.Add( "The media master switch must suppress both the picker and image previews." );
		var before = session.Export();
		if ( session.Import( "{not json" ) == "" || session.Export() != before ) failures.Add( "A broken import must leave the draft untouched." );
		return failures;
	}

	public static List<string> Tracks()
	{
		var failures = new List<string>();
		if ( SBChatSurface.Parse( "5,5,4,3,2,1" ) is not null || SBChatSurface.Parse( "0,1,2,3,4,6" ) is not null ) failures.Add( "Duplicate or out of range parts must be rejected." );
		var spec = SBCompiler.Compile( "module \"gridprobe\" {} ui.chatbox(avatar:true)" ).Ui[0];
		spec.Args["surface"] = "true";
		spec.Args["part.1.size"] = "28";
		spec.Args["part.2.size"] = "10";
		spec.Args["part.3.when"] = "Always";
		spec.Args["part.4.when"] = "Private";
		spec.Args["nameWidth"] = "136";
		foreach ( var avatar in "Left,Right,Above,Hidden,In order".Split( ',' ) )
		foreach ( var flow in "Inline,Stacked".Split( ',' ) )
		foreach ( var align in "Left,Centre,Right".Split( ',' ) )
		foreach ( var order in "4,0,2,1,3,5;5,3,1,0,2,4".Split( ';' ) )
		{
			spec.Args["avatarSide"] = avatar;
			spec.Args["flow"] = flow;
			spec.Args["align"] = align;
			spec.Args["order"] = order;
			for ( int limit = 0; limit < 2; limit++ )
			{
				spec.Args["fontSize"] = limit == 0 ? "11" : "22";
				var layout = new SBChatLayout( spec );
				var width = limit == 0 ? 210 : 826;
				for ( int mirrored = 0; mirrored < 2; mirrored++ )
				{
					var c = new SBChatColumns( layout, width, mirrored == 1 );
					if ( c.Width[5] < 72 || c.Width[1] != 136 || (avatar == "Hidden") != (c.Width[0] == 0) ) failures.Add( "Text, name or avatar allocation is incorrect." );
					for ( int i = 0; i < 6; i++ )
					{
						if ( c.Width[i] == 0 ) continue;
						if ( c.Left[i] < 0 || c.Left[i] + c.Width[i] > width || c.Band[i] >= c.Count ) failures.Add( "A column leaves the message bounds." );
						for ( int j = 0; j < i; j++ )
						{
							if ( c.Width[j] == 0 || c.Band[j] != c.Band[i] ) continue;
							if ( c.Left[i] < c.Left[j] + c.Width[j] && c.Left[j] < c.Left[i] + c.Width[i] ) failures.Add( "Adjacent columns overlap." );
							if ( flow == "Stacked" && i == 5 ) failures.Add( "A stacked message shares an identity track." );
						}
					}
					if ( failures.Count > 0 ) return failures;
				}
			}
		}
		return failures;
	}

	public static List<string> Alignment()
	{
		var failures = new List<string>();
		var spec = SBCompiler.Compile( "module \"rowtest\" {} ui.chatbox(avatar:true,fontSize:13)" ).Ui[0];
		spec.Args["surface"] = "true";
		spec.Args["flow"] = "Stacked";
		spec.Args["avatarSide"] = "Left";
		spec.Args["avatarSize"] = "36";
		var left = new SBChatColumns( new SBChatLayout( spec ), 554, false );
		if ( left.Left[1] != left.Left[5] || left.Width[2] != 0 || left.Width[4] != 0 ) failures.Add( "A missing prefix or channel indents the name rather than collapsing." );
		spec.Args["avatarSide"] = "Above";
		spec.Args["align"] = "Centre";
		var middle = new SBChatColumns( new SBChatLayout( spec ), 554, false );
		if ( Math.Abs( 2 * middle.Left[0] + middle.Width[0] - 554 ) > 1 || Math.Abs( 2 * middle.Left[1] + middle.Width[1] - 554 ) > 1 ) failures.Add( "A centred name and avatar must share the message centre." );
		spec.Args["align"] = "Right";
		var right = new SBChatColumns( new SBChatLayout( spec ), 554, false );
		if ( right.Left[1] + right.Width[1] != 554 || right.Left[0] + right.Width[0] != 554 ) failures.Add( "A right-aligned message leaves the header behind." );
		spec.Args["flow"] = "Inline";
		spec.Args["distribute"] = "true";
		var even = new SBChatColumns( new SBChatLayout( spec ), 554, false );
		if ( even.Width[5] < 300 ) failures.Add( "Even distribution wastes the text column." );
		foreach ( var flow in new string[] { "Inline", "Stacked" } )
		{
			spec.Args["flow"] = flow;
			spec.Args["avatarSide"] = "Left";
			spec.Args["align"] = "Left";
			spec.Args["order"] = "4,0,2,1,3,5";
			spec.Args["nameWidth"] = "120";
			spec.Args["tagWidth"] = "64";
			spec.Args["timeWidth"] = "92";
			spec.Args["channelWidth"] = "76";
			var layout = new SBChatLayout( spec );
			var full = new SBChatColumns( layout, 800, false, 63 );
			if ( full.Width[1] != 120 || full.Width[2] != 64 || full.Width[3] != 92 || full.Width[4] != 76 ) failures.Add( "Explicit widths changed" );
			foreach ( var mask in new int[] { 34, 35, 39, 43, 51, 63 } )
			{
				var current = new SBChatColumns( layout, 800, false, SBChatColumns.Mask( mask, 63, flow == "Stacked" ) );
				if ( current.Left[5] != full.Left[5] || current.Width[5] != full.Width[5] ) failures.Add( flow + " rows with mask " + mask + " lose the shared text edge: " + current.Left[5] + " vs " + full.Left[5] );
				if ( current.Width[0] != 36 ) failures.Add( flow + " loses avatar gutter on system line" );
				if ( flow == "Stacked" && mask == 34 && current.Left[1] != current.Left[5] ) failures.Add( "Stacked empty header parts did not collapse" );
			}
		}
		var corpus = new string[] { "مرحبا بكم في المحادثة", "שלום לכולם בצ׳אט", "مرحبا @Alex من Robin رقم 123٤٥ https://example.com/42", "היי @Alex כאן Robin מספר 123 https://example.com/42" };
		foreach ( var text in corpus )
		{
			var typed = SBChatText.Typed( text, false );
			if ( SBChatText.Body( SBChatText.Validate( typed, "" ) ) != text ) failures.Add( "RTL text or digits changed in chat delivery." );
		}
		return failures;
	}

	public static List<string> Rules()
	{
		var failures = new List<string>();
		var spec = SBCompiler.Compile( "module \"posts\" {} ui.chatbox(media:true,rich:true)" ).Ui[0];
		var layout = new SBChatLayout( spec );
		var allowed = new string[] {
			"[x](https://i.imgur.com/a.png)#", "[https://a.com/](https://i.imgur.com/a.png)",
			"[caption][1]\n[1]: https://i.imgur.com/a.png", "[nested [caption]](https://i.imgur.com/a.png)",
			"@https://q.co/(https://i.imgur.com/a.png", "<https://i.imgur.com/a.png>", "https://i.imgur.com/pic%20one.png", "[mixed](hTTps://I.Imgur.COM/PICTURE.PNG)"
		};
		foreach ( var text in allowed )
			if ( !SBMediaPolicy.HasMedia( SBChatText.Plain( text ), layout ) ) failures.Add( "Posting rules missed an image: " + text );
		foreach ( var text in new string[] { "[https://i.imgur.com/a.png](https://example.org/x)", "`https://i.imgur.com/a.png`", "> https://i.imgur.com/a.png", "https://i.imgur.com/a%0A.png" } )
			if ( SBMediaPolicy.HasMedia( SBChatText.Plain( text ), layout ) ) failures.Add( "Non-preview text consumed a media slot: " + text );
		var claimed = new HashSet<string>();
		foreach ( var text in new string[] { ":)", ":D", ";)", ":(", "=)", "-_-", "+1", "-1", "...ok", "$5 each", "?what", "#1", "^this", "*sigh", "- item", "@offline", ":wave:", "*great*", "#112233 test", "hello" } )
			if ( SBChatText.Shortcut( text, claimed ) ) failures.Add( "Ordinary chat looked like a removed shortcut: " + text );
		var routes = SBCompiler.Compile( "module \"routes\" {} gui.surface(\"design\",layer:\"panel\") on(\"gui.open\")(surface:string){gui.schema(\"route.*.name:text:20=;route.*.prefix:text:1=\")}" ).Gui.Designs.Initial();
		var metadata = new SBDesignMetadata();
		var staff = routes.Copy();
		staff.Set( "route.0.name", "staff" );
		staff.Set( "route.0.prefix", "+" );
		SBChatText.Remember( metadata, null, staff );
		SBChatText.Remember( metadata, staff, routes );
		foreach ( var prefix in metadata.Get( "retired" ) ) claimed.Add( prefix );
		if ( !SBChatText.Shortcut( "+ staff only", claimed ) || SBChatText.Shortcut( "$staff", claimed ) ) failures.Add( "Protect only retired channels." );
		claimed.Add( ":" );
		if ( SBChatText.Shortcut( ":)", claimed ) || SBChatText.Shortcut( "+--", claimed ) || !SBChatText.Shortcut( ":arabic", claimed ) ) failures.Add( "Unseparated punctuation-only text isn't a shortcut" );
		var live = new HashSet<string> { "+" };
		foreach ( var message in new string[] { "+ :)", "+ ???", "+ ❤", "+\t???" } )
		{
			if ( !SBChatText.Shortcut( message, live ) ) failures.Add( "Live channel escaped to public: " + message );
			if ( !SBChatText.Shortcut( message, claimed ) ) failures.Add( "Retired channel escaped to public: " + message );
		}
		SBChatText.Remember( metadata, routes, staff );
		if ( metadata.Get( "retired" ).Count != 0 ) failures.Add( "Reactivated shortcut remained retired" );
		SBChatText.Remember( metadata, staff, routes );
		metadata.Forget( "retired", "+" );
		SBChatText.Remember( metadata, routes, routes );
		if ( metadata.Get( "retired" ).Count != 0 ) failures.Add( "Explicitly released prefix was reclaimed" );
		var doc = SBCompiler.Compile( "module \"styles\" {} gui.surface(\"design\",layer:\"panel\") on(\"gui.open\")(surface:string){gui.schema(\"part.*.when:choice:Default,Always,Never,Open,Closed=Default;part.*.opacity:int:0:100=100;media:bool=false;picker:bool=false;position:choice:Platform,Centre=Centre\")}" ).Gui.Designs.Initial();
		foreach ( var index in new int[] { 5, 6, 9, 10 } )
		{
			doc.Set( SBChatSurface.Key( index ) + "when", "Never" );
			doc.Set( SBChatSurface.Key( index ) + "opacity", "0" );
		}
		var packet = new JsonObject();
		SBChatSurface.Project( packet, doc );
		var view = SBChatLayout.Read( packet );
		var surface = new SBChatSurface( view );
		foreach ( var index in new int[] { 5, 6, 9, 10 } )
		{
			if ( !surface.Show( index, true, false, false, false, true ) || surface.Number( SBChatSurface.Key( index ) + "opacity", 100, 0, 100 ) < 70 )
				failures.Add( "Imported layout hid an essential chat element." );
		}
		view.Args["part.17.when"] = "Never";
		var fallback = new SBChatLayout( SBChatLayout.DefaultLook( view ) );
		if ( fallback.Media || fallback.Picker || fallback.Surface.Get( "position" ) != "Platform" || fallback.Surface.Styled( 6 ) ) failures.Add( "Default look retained a broken style or removed posting limits." );
		if ( fallback.Tabs != "false" || fallback.Counter || fallback.VisibleRows != 16 || fallback.FadeTime != 0.3f || !fallback.RankColor || fallback.Placeholder != "Type a message..." ) failures.Add( "Recovery does not match the default chat layout" );
		if ( fallback.Surface.Get( "part.17.when" ) != "Never" ) failures.Add( "Recovery overrides hidden media" );
		var colors = SBCompiler.Compile( "module \"colors\" {} gui.surface(\"design\",layer:\"panel\") on(\"gui.open\")(surface:string){gui.schema(\"part.*.ink:text:7=;part.*.fill:text:7=;part.*.end:text:7=;style.*.target:text:32=;style.*.ink:text:7=;style.*.fill:text:7=\")}" ).Gui.Designs.Initial();
		colors.Set( "part.5.ink", "#fefefe" );
		colors.Set( "part.6.fill", "#252525" );
		SBChatSurface.Validate( colors );
		foreach ( var key in new string[] { "part.5.fill", "part.6.end", "part.7.ink", "style.0.fill" } )
		{
			var unreadable = colors.Copy();
			if ( key == "part.7.ink" ) unreadable.Set( "part.7.fill", "#ffffff" );
			if ( key == "style.0.fill" ) unreadable.Set( "style.0.target", "staff" );
			unreadable.Set( key, "#ffffff" );
			var blocked = false;
			try { SBChatSurface.Validate( unreadable ); } catch ( Exception problem ) { blocked = problem.Message.Contains( "contrast" ); }
			if ( !blocked ) failures.Add( "Unreadable contrast allowed: " + key );
		}
		var choices = SBWorkbenchChoices.Encode( new Dictionary<string, string> { { "captain", "Team captain" } }, new List<string> { "crew.chat" } );
		var directory = new SBWorkbenchChoices( SuperuserJson.Parse( choices ) );
		if ( directory.Roles[0] != "captain" || directory.Titles[0] != "Team captain" || directory.Permissions[0] != "crew.chat" ) failures.Add( "Role and permission selectors lost the server's actual keys." );
		return failures;
	}

	public static List<string> Run()
	{
		var failures = Preview();
		failures.AddRange( Tracks() );
		failures.AddRange( Alignment() );
		failures.AddRange( Rules() );
		return failures;
	}
}
