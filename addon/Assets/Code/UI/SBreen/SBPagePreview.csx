/// <summary>Studio never runs the draft. Both preview modes use the same native renderers as installed modules.</summary>
public sealed class SBPagePreview : Sandbox.UI.Panel
{
	SuperuserSegmented _mode;
	Sandbox.UI.Panel _body;
	SBProgram _program;
	SuperuserDropdown _picker;
	List<SBViewWire> _views = new List<SBViewWire>();
	Dictionary<string, string> _settings;

	public SBPagePreview()
	{
		StyleSheet.Load( SBPage.Sheet );
		AddClass( "sb-preview" );
		var nav = AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_mode = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_mode.AddClass( "tabs" );
		_mode.Add( "draft", SuperuserLocale.Text( "Preview" ), "", "" );
		_mode.Add( "catalog", SuperuserLocale.Text( "Components" ), "", "" );
		_mode.Set( "draft", false );
		System.Action<string> change = mode => { Draw(); };
		_mode.Changed = change;
		_picker = AddChild( new SuperuserDropdown() );
		_picker.AddClass( "sb-preview-pick hidden" );
		System.Action<string> select = key => { DrawSelected(); };
		_picker.Changed = select;
		_body = AddChild<Sandbox.UI.Panel>( "sb-preview-body superuser-scroll" );
		_body.CanDragScroll = false;
	}

	public void Show( SBProgram program )
	{
		_program = program;
		if ( _mode.Value == "draft" ) Draw();
	}

	void Draw()
	{
		var program = _mode.Value == "catalog" ? Gallery() : _program;
		_views.Clear();
		_picker.ClearChoices();
		var selected = "";
		if ( program is not null )
		{
			var settings = new Dictionary<string, string>();
			foreach ( var item in program.Settings ) settings["settings." + item.Name] = item.Default;
			_views = SBViewWire.Tree( program, settings, true );
			_settings = settings;
			SBViewWire lists = null;
			foreach ( var item in program.Ui )
			{
				if ( SBViewWire.ListSetting( item.Kind ) )
				{
					if ( lists is null )
					{
						lists = new SBViewWire();
						lists.Module = program.Id;
						lists.Id = "list-settings";
						lists.Spec = new SBView();
						lists.Spec.Kind = "ui.page";
						lists.Spec.Args["title"] = "List settings";
						lists.Children = new List<SBViewWire>();
						_views.Add( lists );
					}
					var list = new SBViewWire();
					list.Module = program.Id;
					list.Spec = item;
					lists.Children.Add( list );
					continue;
				}
				if ( item.Kind != "ui.chatbox" && item.Kind != "ui.scoreboard" ) continue;
				var provider = new SBViewWire();
				provider.Id = item.Kind;
				provider.Spec = SBViewWire.Bind( item, settings );
				_views.Add( provider );
			}
			foreach ( var view in _views )
			{
				if ( selected == "" || _picker.Value == view.Id ) selected = view.Id;
				var title = view.Page || SBViewWire.Extension( view.Kind ) ? view.Title : view.Kind == "ui.contextAction" ? view.Label : view.Arg( view.Kind == "ui.playerBadge" ? "text" : "label", 0, view.Kind );
				_picker.AddWithHint( view.Id, title, view.Kind );
			}
		}
		_picker.SetClass( "hidden", _views.Count < 2 );
		_picker.Set( selected, false );
		DrawSelected();
	}

	// Don't build other pages, tables, editors or provider previews while typing in this one.
	void DrawSelected()
	{
 		_body.DeleteChildren( true );
 		_body.ScrollOffset = Vector2.Zero;
		foreach ( var view in _views )
		{
			if ( view.Id != _picker.Value ) continue;
			if ( view.Kind == "ui.chatbox" ) SBChatView.Preview( _body, view.Spec );
			else if ( view.Kind == "ui.scoreboard" ) SBScoreboard.Preview( _body, view.Spec );
			else
			{
				if ( !view.Page ) SuperuserSectionHeader.Add( _body, view.Kind );
				var preview = _body.AddChild( new SBPage( true ) );
				preview.PreviewSettings = _settings;
				preview.PreviewProgram = _program;
				preview.Show( view, "" );
			}
			break;
		}
		if ( _body.ChildrenCount == 0 ) SuperuserEmptyState.Add( _body, "Add a ui declaration or browse Components." );
		foreach ( var panel in _body.Descendants )
			if ( panel.AcceptsFocus && panel is not SuperuserSegmented ) panel.AcceptsFocus = false;
	}

	static void Example( SBProgram program, string kind, string first, string second, string third )
	{
		var spec = new SBView();
		spec.Kind = "ui." + kind;
		if ( first != "" ) spec.Args["0"] = first;
		if ( second != "" ) spec.Args["1"] = second;
		if ( third != "" ) spec.Args["2"] = third;
		program.Ui.Add( spec );
	}

	// A static component sampler, not script source; gallery selection never compiles, installs, or touches the host.
	static SBProgram Gallery()
	{
		var p = new SBProgram();
		p.Id = "ui";
		p.Title = "Components";
		Example( p, "rule_list", "inputs", "Blocked Inputs", "Add an input ID." );
		p.Ui[p.Ui.Count - 1].Args["placeholder"] = "Input ID";
		p.Ui[p.Ui.Count - 1].Args["items"] = "inputs";
		Example( p, "asset_picker", "Blocked Weapons", "weapons", "weapons" );
		Example( p, "page", "Native controls", "", "" );
		Example( p, "card", "Card · Grid · Stat", "", "" );
		Example( p, "grid", "2", "8", "" );
		Example( p, "stat", "Players", "18 / 32", "" );
		Example( p, "stat", "Latency", "26 ms", "" );
		Example( p, "end", "", "", "" );
		Example( p, "row", "8", "center", "" );
		Example( p, "badge", "Online", "ok", "" );
		Example( p, "badge", "Pending", "warn", "" );
		Example( p, "copyChip", "Copy ID", "3581", "" );
		Example( p, "end", "", "", "" );
		Example( p, "end", "", "", "" );
		Example( p, "callout", "info", "Callout", "Keep server notices clear and short." );
		Example( p, "table", "Player,Rank", "Morgan,Admin;Sam,Member", "Table" );
		Example( p, "divider", "", "", "" );
		Example( p, "input", "Input", "Server announcement", "" );
		Example( p, "toggle", "Toggle", "true", "" );
		Example( p, "select", "Players", "All players", "" );
		p.Ui[p.Ui.Count - 1].Args["options"] = "All players,Staff";
		Example( p, "colorPicker", "Color picker", "", "" );
		Example( p, "row", "8", "", "" );
		Example( p, "button", "Primary", "send", "primary" );
		Example( p, "button", "Ghost", "cancel", "ghost" );
		Example( p, "button", "Danger", "remove", "danger" );
		Example( p, "end", "", "", "" );
		Example( p, "page", "HTML and web pages", "", "" );
		Example( p, "html", "<h2>Getting started</h2><ol><li>Pick a <strong>role</strong>.</li><li>Join a team.</li></ol><p>Read the <a href='https://sbox.game'>guide</a>.</p>", "", "" );
		Example( p, "webView", "https://sbox.game", "Community site", "Web links stay inactive in previews." );
		Example( p, "page", "Choices and lists", "", "" );
		Example( p, "rubberSegment", "Access", "All,Members,Staff", "Members" );
		Example( p, "jellyRadio", "Detail", "Low,Medium,High", "Medium" );
		Example( p, "glideSelect", "Players", "All players,Staff,Visitors", "All players" );
		Example( p, "mentionDeck", "Mention", "staff,Staff,Role;mods,Moderators,Role;builders,Builders,Role", "mentions" );
		Example( p, "animatedList", "Views", "logs,Activity,inbox;players,Players,person;settings,Settings,settings;maps,Maps,map", "players" );
		Example( p, "page", "Numbers and keys", "", "" );
		Example( p, "wakeSlider", "Volume", "60", "volume" );
		p.Ui[p.Ui.Count - 1].Args["showValue"] = "true";
		Example( p, "scrubField", "Radius", "24", "radius" );
		Example( p, "cometDial", "Level", "62", "level" );
		Example( p, "codeSlots", "Room code", "172", "room" );
		Example( p, "keyReveal", "Key", "example-value", "" );
		Example( p, "page", "Status and reactions", "", "" );
		Example( p, "statusMark", "Read settings", "done", "" );
		Example( p, "callChip", "Search", "Available maps", "running" );
		Example( p, "latticeLoader", "Loading", "working", "" );
		Example( p, "squishSwitch", "Notify staff", "true", "notify" );
		Example( p, "bellToggle", "Notify me", "false", "updates" );
		Example( p, "pulseHeart", "Favorite", "false", "favorite" );
		p.Ui[p.Ui.Count - 1].Args["count"] = "12";
		Example( p, "peekRating", "Rating", "3", "rating" );
		Example( p, "page", "Actions and navigation", "", "" );
		Example( p, "pillNav", "Map,Players,Rules", "", "" );
		Example( p, "richText", "Current map", "", "" );
		Example( p, "richText", "Online players", "", "" );
		Example( p, "richText", "Server rules", "", "" );
		Example( p, "end", "", "", "" );
		Example( p, "dock", "", "", "" );
		Example( p, "button", "Edit", "edit", "" );
		p.Ui[p.Ui.Count - 1].Args["icon"] = "edit";
		Example( p, "button", "Map", "map", "" );
		p.Ui[p.Ui.Count - 1].Args["icon"] = "map";
		Example( p, "button", "Save", "save", "" );
		p.Ui[p.Ui.Count - 1].Args["icon"] = "check";
		Example( p, "end", "", "", "" );
		Example( p, "holdButton", "Hold to confirm", "confirm", "" );
		Example( p, "slideCommit", "Slide to confirm", "confirm", "" );
		Example( p, "fuseButton", "Archive", "archive", "" );
		Example( p, "overlay", "rules", "Overlay · Tabs", "md" );
		Example( p, "tabs", "Rules,Support", "", "" );
		Example( p, "richText", "## Rich text\n- Respect other players\n- Follow **server rules**", "", "" );
		Example( p, "richText", "Ask a **moderator** for help.", "", "" );
		Example( p, "end", "", "", "" );
		Example( p, "end", "", "", "" );
		Example( p, "drawer", "edit", "Drawer · Split pane", "" );
		Example( p, "splitPane", "0.5", "", "" );
		Example( p, "richTextEditor", "# Example", "draft", "" );
		Example( p, "richText", "# Example", "draft", "" );
		Example( p, "end", "", "", "" );
		Example( p, "end", "", "", "" );
		Example( p, "modal", "Modal · Web view", "", "" );
		Example( p, "webView", "https://sbox.game", "Community site", "" );
		return p;
	}
}
