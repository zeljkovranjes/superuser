/// <summary>All review and install actions refer to the same immutable bytes, never the latest version by ID.</summary>
public sealed class SBRegistryDetail : Sandbox.UI.Panel
{
	SBRegistry _owner;
	SBRegistryEntry _entry;
	JsonObject _installed;
	string _state;
 	SuperuserSegmented _tabs;
 	Sandbox.UI.Label _reviewTab;
 	Sandbox.UI.Panel _analytics;
 	Sandbox.UI.Panel _scroll;
 	Sandbox.UI.Panel _footer;
 	Sandbox.UI.Label _notice;
 	SuperuserButton _action;
	SuperuserIconButton _up;
	SuperuserIconButton _down;
	SuperuserIconButton _favorite;
	SuperuserChip _visibility;
 	SuperuserButton _subscribe;
 	SuperuserButton _here;
 	Sandbox.UI.Label _message;
 	SBRegistryTrust _trust;
 	SBRegistryFeed _feed;
 	string _pending = "";
 	string _error = "";
 	string _accountError = "";
 	string _statsError = "";
 	string _historyError = "";
 	string _problem = "";
 	bool _compatible;
 	Dictionary<string, string> _files;
 	Dictionary<string, string> _old;
 	string _path = "main.sbreen";
 	SuperuserButton _selectedFile;
 	SuperuserCodeEntry _reader;
 	bool _diff;
 	bool _reviewed;
 	bool _compared;
 	int _historyPage;
 	JsonObject _history;
 	bool _narrow;
 	bool _stack;
 
 	public bool Idle => _pending == "";
	public bool PublicCatalog => _owner.PublicCatalog;
	public SBRegistry Owner => _owner;
	JsonObject _request;

	public static void Disable( SBRegistry owner, JsonObject installed )
	{
		if ( installed is null || !SBClient.Allowed( owner ) ) return;
		var query = new JsonObject();
		var id = SuperuserMenuHostRows.Text( installed, "id" );
		query["id"] = JsonValue.Create( id );
		query["hash"] = JsonValue.Create( SuperuserMenuHostRows.Text( installed, "hash" ) );
		System.Action<string> done = text =>
		{
			if ( owner.Parent is null || owner.IsDeleting ) return;
			var reply = SuperuserJson.Parse( text );
			if ( !SuperuserMenuHostRows.Bool( reply, "ok" ) ) SuperuserToasts.Show( owner, SuperuserMenuHostRows.Text( reply, "error" ), "error", "", null );
			else owner.RefreshInstalled();
		};
		System.Action disable = () => SBClient.Send( "disable", query.ToJsonString(), done );
		SuperuserModal.Confirm( owner, "Disable " + id + "?", "The module will stop. Saved data will be kept.", "Disable", disable );
	}

	void Identity( JsonObject input )
	{
		input["hash"] = JsonValue.Create( _entry.Hash );
		input["version"] = JsonValue.Create( _entry.Version );
		input["publisher"] = JsonValue.Create( _entry.Publisher );
		input["legacy"] = JsonValue.Create( _entry.Legacy );
		input["previous"] = JsonValue.Create( SuperuserMenuHostRows.Text( _installed, "hash" ) );
	}

	public void ReviewPlan( string op, JsonObject reply )
	{
		_pending = "";
		var request = _request;
		System.Action approve = () =>
		{
			if ( Parent is null || IsDeleting || !Idle || !SBClient.Allowed( this ) || request != _request ) return;
			request["approval"] = JsonValue.Create( SuperuserMenuHostRows.Text( reply, "approval" ) );
			Send( op, request );
		};
		SuperuserModal.Confirm( this, "Apply these changes?", SuperuserMenuHostRows.Text( reply, "review" ), "Apply", approve );
		Account();
		Footer();
	}
 
 	public SBRegistryDetail( SBRegistry owner, SBRegistryEntry entry, JsonObject installed )
 	{
 		_owner = owner;
 		_entry = entry;
 		_installed = installed;
 		_state = SBRegistryRow.State( entry, installed );
		_compatible = !entry.Security && !SBRegistryWire.Newer( entry.MinSuperuser, SuperuserMenuParts.SuperuserVersion );
 		AddClass( "player-profile modules-detail registry-detail" );
 		Hero();
 		var columns = AddChild<Sandbox.UI.Panel>( "registry-columns" );
 		var main = columns.AddChild<Sandbox.UI.Panel>( "registry-main" );
 		_tabs = main.AddChild<Sandbox.UI.Panel>( "ui-nav" ).AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
 		_tabs.AddClass( "tabs" );
 		_tabs.Add( "overview", SuperuserLocale.Text( "Overview" ), "", "" );
 		var reviews = _tabs.Add( "reviews", "Reviews", "", "" );
 		_reviewTab = reviews.GetChild( 0, false ) as Sandbox.UI.Label;
 		_tabs.Add( "versions", SuperuserLocale.Text( "Versions" ), "", "" );
 		_tabs.Add( "source", SuperuserLocale.Text( "Source" ), "", "" );
 		_tabs.Set( "overview", false );
 		System.Action<string> changed = tab =>
 		{
 			if ( tab == "reviews" ) _feed.Open();
 			Display();
 		};
 		_tabs.Changed = changed;
 		_scroll = main.AddChild<Sandbox.UI.Panel>( "superuser-scroll module-scroll" );
 		_scroll.CanDragScroll = false;
 		_footer = main.AddChild<Sandbox.UI.Panel>( "registry-footer" );
 		_notice = SBRegistryRow.Plain( _footer, "registry-notice", "" );
 		System.Action act = Act;
 		_action = _footer.AddChild( new SuperuserButton( "", "secondary", act ) );
 		System.Action show = () => _tabs.Set( "reviews", true );
 		_trust = columns.AddChild( new SBRegistryTrust( owner.Listing, show ) );
 		_trust.Facts( entry, null );
 		_feed = new SBRegistryFeed( this, owner.Listing, entry );
 		Display();
 	}
 
 	public override void Tick()
 	{
 		base.Tick();
 		_feed.Tick();
 		var width = Box.Rect.Width * ScaleFromScreen;
 		if ( _narrow != (width < 835f) ) { _narrow = width < 835f; SetClass( "registry-narrow", _narrow ); }
 		if ( _stack != (width < 680f) ) { _stack = width < 680f; SetClass( "registry-stack", _stack ); }
 	}
 
	bool Local() => _state == "Local version";
	bool Repair() => SuperuserMenuHostRows.Text( _installed, "error" ) != "" && _state != "Pin conflict";
	bool Updating() => !Repair() && (_state == "Update available" || _state == "Older version" || Local() && SuperuserMenuHostRows.Text( _installed, "hash" ) != _entry.Hash);
	bool Installable() => Repair() || Updating() || Local() || _state == "Not installed";
 
 	bool Following() => SuperuserMenuHostRows.Bool( _installed, "follow" );
 
 	void Hero()
 	{
 		var header = AddChild<Sandbox.UI.Panel>( "player-header module-header" );
 		var identity = header.AddChild<Sandbox.UI.Panel>( "registry-identity" );
 		SuperuserIcons.Add( identity.AddChild<Sandbox.UI.Panel>( "registry-glyph" ), "module" );
 		var words = identity.AddChild<Sandbox.UI.Panel>( "registry-words" );
 		var title = words.AddChild<Sandbox.UI.Panel>( "registry-title" );
 		SuperuserText.Clip( SBRegistryRow.Plain( title, "profile-name", _entry.Title == "" ? _entry.Id : _entry.Title ) );
 		if ( _entry.Verified ) SuperuserStatusBadge.Add( title, SuperuserLocale.Text( "Verified" ), "ok" );
		if ( _owner.Staff )
		{
			_visibility = SuperuserStatusBadge.Add( title, "Unlisted", "warn" );
			Listed( !_owner.Unlisted );
		}
 		var by = words.AddChild<Sandbox.UI.Panel>( "registry-by" );
 		System.Action profile = () => _owner.Profile( _entry );
 		SBRegistryRow.ShowAuthor( SBRegistryRow.Author( by, profile ), _entry );
 		SuperuserStatusBadge.Add( by, "v" + _entry.Version, "muted" );
 		var actions = header.AddChild<Sandbox.UI.Panel>( "ui-action-row registry-actions" );
 		var listing = _owner.Listing;
 		System.Action subscribe = () => Subscribe( !Following() && !listing.Subscribed );
 		_subscribe = Reaction( actions, "registry-subscribe", "add", subscribe );
		if ( !PublicCatalog ) AccountActions( actions, listing );
		System.Action close = _owner.Dismiss;
		header.AddChild( new SuperuserIconButton( "close", "Close", "", close ) ).AddClass( "inline-remove" );
		_message = SBRegistryRow.Plain( this, "registry-secondary error hidden", "" );
	}

	void AccountActions( Sandbox.UI.Panel actions, SBRegistryEntry listing )
	{
 		System.Action favorite = () => Rate( listing.Vote, !listing.Favorite );
		_favorite = actions.AddChild( new SuperuserIconButton( "star", "Favorite", "", favorite ) );
		_favorite.AddClass( "registry-reaction registry-favorite" );
 		var split = actions.AddChild<Sandbox.UI.Panel>( "registry-vote" );
 		System.Action up = () => Rate( listing.Vote == 1 ? 0 : 1, listing.Favorite );
 		System.Action down = () => Rate( listing.Vote == -1 ? 0 : -1, listing.Favorite );
		_up = split.AddChild( new SuperuserIconButton( "thumbs-up", "Like", "", up ) );
		_up.AddClass( "registry-reaction registry-up" );
		_down = split.AddChild( new SuperuserIconButton( "thumbs-down", "Dislike", "", down ) );
		_down.AddClass( "registry-reaction registry-down" );
		_owner.HeroActions( actions );
 	}
 
	public void Listed( bool visible )
	{
		_visibility.SetClass( "hidden", visible );
	}

 	static SuperuserButton Reaction( Sandbox.UI.Panel parent, string kind, string icon, System.Action click )
 	{
 		var button = parent.AddChild( new SuperuserButton( "", "registry-reaction " + kind, click ) );
 		button.LeadingIcon( icon );
 		return button;
 	}
 
 	void Account()
 	{
 		var listing = _owner.Listing;
 		var subscribed = Following() || listing.Subscribed;
 		var historical = _entry.Hash != listing.Hash;
 		_subscribe.Text = subscribed ? "Subscribed" : historical ? "Latest v" + listing.Version : "Subscribe";
 		_subscribe.SetClass( "active", subscribed );
 		SuperuserIcons.Set( _subscribe.GetChild( 0, false ) as Sandbox.UI.Label, subscribed ? "check" : historical ? "chevron-right" : "add" );
 		_subscribe.SetEnabled( Idle && (subscribed || historical || CanSubscribe()), "" );
		SuperuserLatticeLoader.SetBusy( _subscribe, _pending == "registry.subscribe" );
 		_subscribe.Tooltip = subscribed ? "Unsubscribe and keep the installed version" : SubscriptionNotice( Following(), historical );
 		if ( _here is not null ) _here.SetEnabled( Idle && (historical || CanSubscribe()), "" );
		_message.Text = _accountError;
		_message.SetClass( "hidden", _accountError == "" );
		_reviewTab.Text = "Reviews (" + listing.Reviews + ")";
		_trust.Totals( listing );
		if ( PublicCatalog ) return;
		_favorite.Active = listing.Favorite;
		_favorite.SetIcon( listing.Favorite ? "star-filled" : "star" );
 		_favorite.SetEnabled( Idle, "" );
 		_favorite.Tooltip = listing.Favorite ? "Remove favorite" : "Favorite";
		_up.Active = listing.Vote == 1;
		_down.Active = listing.Vote == -1;
 		_up.SetEnabled( Idle && !listing.Mine, "" );
 		_down.SetEnabled( Idle && !listing.Mine, "" );
 		_up.Tooltip = listing.Mine ? "You can’t vote on your own module." : listing.Vote == 1 ? "Remove like" : "Like";
 		_down.Tooltip = listing.Mine ? _up.Tooltip : listing.Vote == -1 ? "Remove dislike" : "Dislike";
 	}
 
 	void AnalyticsAccess()
 	{
 		var allowed = _owner.Listing.Analytics;
 		if ( _analytics is null && allowed ) _analytics = _tabs.Add( "analytics", SuperuserLocale.Text( "Analytics" ), "", "" );
 		if ( _analytics is null ) return;
 		_analytics.SetClass( "hidden", !allowed );
 		_analytics.SetClass( "disabled", !allowed );
 		if ( !allowed && _tabs.Value == "analytics" ) _tabs.Set( "overview", false );
 	}
 
 	public void Visited( bool authorChanged, bool subscriptionChanged )
 	{
 		if ( !_owner.Listing.Analytics && _pending == "registry.stats" ) _pending = "";
 		if ( _tabs.Value == "analytics" && !_owner.Listing.Analytics || _tabs.Value == "overview" && subscriptionChanged || _tabs.Value == "reviews" && authorChanged )
 		{
 			Redraw();
 			return;
 		}
 		AnalyticsAccess();
 		Account();
 	}
 
 	public void Send( string op, JsonObject input )
 	{
 		input["id"] = JsonValue.Create( _entry.Id );
 		_pending = op;
		if ( op == "registry.install" || op == "registry.subscribe" ) _request = input;
 		_owner.Queue( op, input.ToJsonString() );
 		Account();
 		Footer();
 	}
 
 	void Analytics()
 	{
 		if ( !_owner.Listing.Analytics ) return;
		if ( _owner.Stats is not null ) { SBRegistryStats.Add( _scroll, _owner.Stats ); return; }
		if ( _statsError != "" )
		{
			SBRegistryRow.Plain( _scroll, "module-error", _statsError );
 			System.Action retry = () => { _statsError = ""; Display(); };
			SuperuserEmptyState.Action( _scroll, SuperuserLocale.Text( "Retry" ), retry );
			return;
		}
 		if ( Idle ) Send( "registry.stats", new JsonObject() );
		SuperuserEmptyState.Add( _scroll, SuperuserLocale.Text( "Loading…" ) ).Loading( true );
	}

	void History()
	{
 		if ( _historyError != "" )
 		{
 			SBRegistryRow.Plain( _scroll, "module-error", _historyError );
 			System.Action retry = () => { _historyError = ""; Display(); };
 			SuperuserEmptyState.Action( _scroll, "Retry", retry );
 			return;
 		}
		if ( _history is null )
		{
			if ( _pending == "" )
			{
				var query = new JsonObject();
 				query["page"] = JsonValue.Create( _historyPage );
 				Send( "registry.history", query );
			}
			SuperuserEmptyState.Add( _scroll, "Loading versions..." ).Loading( true );
			return;
		}
		var items = _history["items"] as JsonArray;
		var count = _history["count"].GetValue<int>();
 		SuperuserSectionHeader.Add( _scroll, "Release history" );
		for ( int i = 0; i < items.Count; i++ )
			Release( new SBRegistryEntry( items[i] as JsonObject ), _historyPage == 0 && i == 0 );
		if ( items.Count == 0 ) SuperuserEmptyState.Add( _scroll, "No releases found" );
		if ( count <= SBRegistryWire.PageSize ) return;
		var pager = _scroll.AddChild( new SuperuserPager() );
		pager.Set( _historyPage, (count + SBRegistryWire.PageSize - 1) / SBRegistryWire.PageSize );
 		System.Action<int> turn = page => { _historyPage = page; _history = null; Display(); };
		pager.Changed = turn;
	}

	void Release( SBRegistryEntry entry, bool latest )
	{
 		var card = _scroll.AddChild<Sandbox.UI.Panel>( "registry-card registry-release" );
 		var row = card.AddChild<Sandbox.UI.Panel>( "registry-tools registry-version-row" );
 		var selected = entry.Hash == _entry.Hash;
 		var installed = entry.Hash == SuperuserMenuHostRows.Text( _installed, "hash" );
 		var expanded = latest || selected;
 		var notes = card.AddChild<Sandbox.UI.Panel>( "registry-notes" );
 		notes.SetClass( "hidden", !expanded );
 		SuperuserButton toggle = null;
 		System.Action expand = () =>
 		{
 			expanded = !expanded;
 			notes.SetClass( "hidden", !expanded );
 			SuperuserIcons.Set( toggle.GetChild( 0, false ) as Sandbox.UI.Label, expanded ? "chevron-down" : "chevron-right" );
 		};
 		toggle = Reaction( row, "ghost registry-expand", expanded ? "chevron-down" : "chevron-right", expand );
 		toggle.Text = "v" + entry.Version;
 		if ( latest ) SuperuserStatusBadge.Add( row, "Latest", "info" );
 		if ( installed ) SuperuserStatusBadge.Add( row, "Installed", "ok" );
 		else if ( selected ) SuperuserStatusBadge.Add( row, "Selected", "muted" );
 		if ( entry.Published > 0 ) SBRegistryRow.Plain( row, "registry-date", SuperuserUtc.Day( entry.Published / 1000 ) );
 		var newer = SBRegistryWire.Newer( entry.MinSuperuser, SuperuserMenuParts.SuperuserVersion );
 		System.Action select = () => { if ( selected ) OpenSource(); else _owner.SelectRelease( entry, true ); };
 		var sourceOnly = installed && !Local() || _state == "Pin conflict";
 		var action = SuperuserModulesParts.Link( row, newer ? "Needs v" + entry.MinSuperuser : sourceOnly ? "Source" : "Review & install", sourceOnly ? "code" : "download", select );
 		action.AddClass( "registry-install-release" );
 		action.SetEnabled( !newer, "Update Superuser before installing this release." );
 		SBRegistryRow.Plain( notes, "registry-prose", entry.Changelog == "" ? "No changes listed for this release." : entry.Changelog ).Selectable = true;
 		var info = notes.AddChild<Sandbox.UI.Panel>( "registry-tools" );
 		SBRegistryRow.Plain( info, "registry-secondary", "Superuser " + entry.MinSuperuser + "+  ·  SHA-256 " + entry.Hash.Substring( 0, 12 ) );
 		System.Action overview = () => { if ( selected ) _tabs.Set( "overview", true ); else _owner.SelectRelease( entry, false ); };
 		SuperuserModulesParts.Link( info, "Overview", "chevron-right", overview );
 	}
 
 	void Redraw()
 	{
 		var offset = _scroll.ScrollOffset;
 		Display();
 		_scroll.ScrollOffset = offset;
 	}
 
 	public void Display()
 	{
 		_feed.Detach();
 		_here = null;
 		_reader = null;
 		_selectedFile = null;
 		_scroll.DeleteChildren( true );
 		_scroll.ScrollOffset = Vector2.Zero;
 		AnalyticsAccess();
 		var tab = _tabs.Value;
 		_footer.SetClass( "hidden", tab != "overview" && tab != "source" );
 		Account();
 		if ( tab == "analytics" ) Analytics();
 		else if ( tab == "versions" ) History();
 		else if ( tab == "reviews" ) _feed.Draw( _scroll );
 		else
 		{
 			if ( Idle && _compatible && _files is null && _error == "" )
 			{
 				var input = new JsonObject();
 				input["hash"] = JsonValue.Create( _entry.Hash );
 				Send( "registry.get", input );
 			}
 			if ( tab == "overview" ) Overview();
 			else if ( !_compatible ) SuperuserEmptyState.Add( _scroll, "This release requires Superuser " + _entry.MinSuperuser + "." );
 			else if ( _files is null )
 			{
 				if ( _error == "" ) SuperuserEmptyState.Add( _scroll, "Loading source…" ).Loading( true );
 				else SBRegistryRow.Plain( _scroll, "module-error", _error );
 			}
 			else Source();
 		}
 		Footer();
 	}
 
 	void Overview()
 	{
		SBRegistryTrust.RemovalNotice( _scroll, _entry, _installed, this );
		if ( !_compatible && _entry.Compatible != "" && _entry.CompatibleHash != _entry.Hash )
		{
			System.Action open = () =>
			{
				var query = new JsonObject();
				query["hash"] = JsonValue.Create( _entry.CompatibleHash );
				if ( Idle ) Send( "registry.get", query );
			};
			SuperuserModulesParts.Link( _scroll, "Review compatible version " + _entry.Compatible, "download", open );
		}
 		var heading = SuperuserSectionHeader.Add( _scroll, "Description" );
 		SuperuserStatusBadge.Add( heading, SuperuserLocale.Text( _state ), Updating() ? "warn" : _state == "Installed" ? "ok" : "muted" );
 		var empty = string.IsNullOrWhiteSpace( _entry.Description );
 		var description = SBRegistryRow.Plain( _scroll, "registry-prose", empty ? "No description provided." : _entry.Description );
 		description.SetClass( "muted", empty );
 		description.Selectable = !empty;
 		if ( _pending == "registry.get" ) SuperuserEmptyState.Add( _scroll, "Checking release…" ).Loading( true );
 		var latest = _owner.Listing;
 		var changes = _scroll.AddChild<Sandbox.UI.Panel>( "registry-card registry-changes" );
 		var title = SuperuserSectionHeader.Add( changes, "Latest Changes  ·  v" + latest.Version );
 		System.Action versions = () => { _historyPage = 0; _history = null; _tabs.Set( "versions", true ); };
 		SuperuserModulesParts.Link( title, "Versions", "chevron-right", versions );
 		SBRegistryRow.Plain( changes, "registry-prose", latest.Changelog == "" ? "No changes listed for this release." : latest.Changelog ).Selectable = true;
 		var updates = _scroll.AddChild<Sandbox.UI.Panel>( "modules-part" );
 		var status = SuperuserSectionHeader.Add( updates, "Automatic updates" );
 		if ( !Following() && latest.Subscribed )
 		{
 			System.Action here = () => Subscribe( true );
 			_here = SuperuserModulesParts.Link( status, _entry.Hash == latest.Hash ? "Subscribe here" : "Latest v" + latest.Version, "download", here );
 			_here.SetEnabled( Idle && (_entry.Hash != latest.Hash || CanSubscribe()), "" );
 		}
 		SBRegistryRow.Plain( updates, "registry-secondary", SubscriptionNotice( Following(), _entry.Hash != latest.Hash ) );
 		var paused = SuperuserMenuHostRows.Text( _installed, "updateError" );
		if ( Following() && paused != "" )
		{
			SBRegistryRow.Plain( updates, "registry-secondary error", "Automatic updates paused: " + paused );
			SuperuserModulesParts.Link( updates, "Choose another version", "chevron-right", versions );
		}
 		Pin( "Registry SHA-256", _entry.Hash );
 		if ( _installed is not null && _state != "Installed" )
 			Pin( "Installed v" + SuperuserMenuHostRows.Text( _installed, "version" ) + " SHA-256", SuperuserMenuHostRows.Text( _installed, "hash" ) );
 	}
 
 	string SubscriptionNotice( bool following, bool historical )
 	{
		if ( following ) return "Changes to access or sensitive behavior pause automatic updates for review. Unsubscribing keeps the installed version.";
		if ( historical ) return "Open the latest release to subscribe on this server.";
		if ( _problem != "" ) return _problem;
		if ( !CanSubscribe() ) return "Automatic updates need a compatible registry release.";
		var warning = _installed is null ? "Subscribing installs v" + _entry.Version + " now and enables automatic updates."
			: Local() ? "Subscribing replaces your local copy with v" + _entry.Version + " and enables automatic updates. Settings stay." : "Subscribing enables automatic updates on this server.";
		return warning + " Review the source and permissions in Trust & Stats first. Changes to access or sensitive behavior require manual approval.";
	}

 	bool CanSubscribe() => _compatible && _files is not null && _problem == "" && _state != "Pin conflict";

	bool Reviewed()
	{
		if ( !_reviewed ) { OpenSource(); return false; }
		if ( Updating() && !_compared ) { OpenDiff(); return false; }
		return true;
	}

	void Subscribe( bool enabled )
	{
		if ( _pending != "" || !SBClient.Allowed( this ) ) return;
 		if ( enabled && _entry.Hash != _owner.Listing.Hash ) { _owner.SelectRelease( _owner.Listing, false ); return; }
		if ( enabled && (!CanSubscribe() || !Reviewed()) ) return;
 		var input = new JsonObject();
		input["enabled"] = JsonValue.Create( enabled );
		Identity( input );
 		_accountError = "";
 		Send( "registry.subscribe", input );
	}

 	void Rate( int vote, bool favorite )
 	{
 		if ( !Idle || !SBClient.Allowed( this ) || _owner.Listing.Mine && vote != _owner.Listing.Vote ) return;
 		var input = new JsonObject();
 		input["vote"] = JsonValue.Create( vote );
 		input["favorite"] = JsonValue.Create( favorite );
 		_accountError = "";
 		Send( "registry.rate", input );
 	}
 
 	static Sandbox.UI.Panel Heading( Sandbox.UI.Panel parent, string text )
	{
		var heading = SuperuserSectionHeader.Add( parent, "" );
		SBRegistryRow.SetPlain( heading.GetChild( 0, false ) as Sandbox.UI.Label, text );
		return heading;
	}

	void Pin( string title, string hash )
	{
		var part = _scroll.AddChild<Sandbox.UI.Panel>( "modules-part" );
		var heading = Heading( part, title );
		System.Action copy = () => SuperuserPlayerMenu.Copy( this, "SHA-256", hash );
		SuperuserModulesParts.Link( heading, SuperuserLocale.Text( "Copy" ), "copy", copy );
		SBRegistryRow.Plain( part, "registry-pin", hash );
	}

 	public void OpenSource()
 	{
 		_diff = false;
 		_tabs.Set( "source", false );
 		Display();
 	}
 
 	void OpenDiff()
 	{
 		_diff = true;
 		_tabs.Set( "source", false );
 		Display();
 	}
 
 	void Source()
 	{
 		var title = _scroll.AddChild<Sandbox.UI.Panel>( "registry-tools" );
 		if ( Updating() )
 		{
 			var mode = title.AddChild( new SuperuserSegmented() );
 			mode.Add( "files", "Files", "code", "" );
 			mode.Add( "diff", "Diff", "", "" );
 			mode.Set( _diff ? "diff" : "files", false );
 			System.Action<string> select = value => { _diff = value == "diff"; Display(); };
 			mode.Changed = select;
 		}
 		SuperuserStatusBadge.Add( title, SuperuserLocale.Text( "SHA-256 matched" ), "ok" );
 		if ( _diff && Updating() )
 		{
 			if ( _old is not null ) Diff();
 			else if ( _error != "" ) SBRegistryRow.Plain( _scroll, "module-error", _error );
 			else
 			{
 				if ( Idle ) Send( "projects", new JsonObject() );
 				SuperuserEmptyState.Add( _scroll, "Checking installed files…" ).Loading( true );
 			}
 			return;
 		}
 		System.Action copy = () => SuperuserPlayerMenu.Copy( this, _path, _files[_path] );
 		SuperuserModulesParts.Link( title, "Copy file", "copy", copy );
 		var files = _scroll.AddChild<Sandbox.UI.Panel>( "registry-browser" );
 		var tree = files.AddChild<Sandbox.UI.Panel>( "registry-tree superuser-scroll" );
 		tree.CanDragScroll = false;
 		foreach ( var path in _files.Keys ) FileLink( tree, path );
 		_reader = files.AddChild( new SuperuserCodeEntry() );
 		_reader.AddClass( "registry-reader superuser-scroll" );
 		_reader.MakeCode();
 		_reader.MostLength = SBCompiler.MaximumBytes;
 		_reader.ReadOnly = true;
 		LoadFile();
 		_reviewed = true;
 	}
 
 	void LoadFile()
 	{
 		_reader.LoadText( _files[_path] );
 		_reader.ScrollOffset = Vector2.Zero;
 		_reader.Paint( SBStudioHints.Highlight( _reader.Source ), 0 );
 	}
 
 	void FileLink( Sandbox.UI.Panel tree, string path )
 	{
 		SuperuserButton button = null;
 		System.Action pick = () =>
 		{
 			if ( _path == path ) return;
 			_selectedFile.RemoveClass( "active" );
 			_selectedFile = button;
 			_selectedFile.AddClass( "active" );
 			_path = path;
 			LoadFile();
 		};
 		button = tree.AddChild( new SuperuserButton( "", "ghost registry-file", pick ) );
 		SBRegistryRow.SetPlain( button.GetChild( 0, false ) as Sandbox.UI.Label, path );
 		if ( path == _path ) { _selectedFile = button; button.AddClass( "active" ); }
 	}

	public static void Files( Sandbox.UI.Panel parent, Dictionary<string, string> files )
	{
		foreach ( var path in files.Keys ) FilePart( parent, path, files[path] );
	}

	static void FilePart( Sandbox.UI.Panel parent, string path, string text )
	{
		var part = parent.AddChild<Sandbox.UI.Panel>( "modules-part" );
		var heading = Heading( part, path );
		System.Action copy = () => SuperuserPlayerMenu.Copy( parent, path, text );
		SuperuserModulesParts.Link( heading, SuperuserLocale.Text( "Copy" ), "copy", copy );
		Code( part, text );
	}

	void Diff()
	{
		var oldVersion = SuperuserMenuHostRows.Text( _installed, "version" );
		Heading( _scroll, "v" + oldVersion + " → v" + _entry.Version );
		foreach ( var name in _old.Keys ) if ( !_files.ContainsKey( name ) ) Change( name, "Removed", _old[name], "" );
		foreach ( var name in _files.Keys )
		{
			if ( !_old.ContainsKey( name ) ) Change( name, "Added", "", _files[name] );
			else if ( _old[name] != _files[name] ) Change( name, "Changed", _old[name], _files[name] );
		}
		_compared = true;
	}

	void Change( string name, string kind, string before, string after )
	{
		var part = _scroll.AddChild<Sandbox.UI.Panel>( "modules-part" );
		var heading = Heading( part, name );
		SuperuserStatusBadge.Add( heading, SuperuserLocale.Text( kind ), kind == "Added" ? "ok" : kind == "Removed" ? "error" : "warn" );
		Code( part, SBRegistryDiff.Compare( before, after ) );
	}

	static void Code( Sandbox.UI.Panel part, string text )
	{
		var code = SBRegistryRow.Plain( part, "registry-code", text );
		code.Selectable = true;
	}

	void Footer()
	{
		var canInstall = Installable();
		var waiting = _pending != "";
		var failed = _error != "";
		SuperuserLatticeLoader.SetBusy( _action, _pending == "registry.install" );
		_notice.SetClass( "error", failed );
		var blocked = !failed && (!_compatible || _problem != "");
		_notice.SetClass( "warning", blocked );
		if ( blocked )
		{
			_notice.Text = _entry.Security ? "This version was removed for security reasons." : _problem != "" ? _problem : "Update Superuser to " + _entry.MinSuperuser + " or choose a compatible release.";
			_action.RemoveClass( "hidden" );
			_action.Text = "Versions";
			_action.SetEnabled( !waiting, "" );
			return;
		}
		_notice.Text = failed ? _error : waiting ? "" : SuperuserLocale.Text( _state == "Installed" ? "Pinned to this version" : Local() ? "Replaces your local copy. Settings stay." : Updating() ? "Review changes before replacing the installed version" : "Check permissions in Trust & Stats before installing" );
		if ( !failed && !waiting && Repair() ) _notice.Text = "The installed copy cannot load. Review the full source before reinstalling.";
		if ( !failed && canInstall && Following() && _reviewed && (!Updating() || _compared) )
		{
			_notice.Text = "Unsubscribe in Overview before changing the installed version manually.";
			_action.Text = SuperuserLocale.Text( "Overview" );
			_action.SetClass( "hidden", _tabs.Value == "overview" );
			_action.SetEnabled( !waiting, "" );
			return;
		}
		_action.SetClass( "hidden", !failed && _reviewed && !canInstall );
		var action = Local() ? "Replace with v" : Repair() ? "Reinstall v" : _state == "Older version" ? "Roll back to v" : Updating() ? "Update to v" : "Install v";
		_action.Text = failed ? "Retry" : !_reviewed ? "Review source" : Updating() && !_compared ? "Review diff" : action + _entry.Version;
		_action.SetEnabled( !waiting, "" );
	}

	void Act()
	{
		if ( _pending != "" || !SBClient.Allowed( this ) ) return;
 		if ( _error != "" ) { _error = ""; Display(); return; }
 		if ( !_compatible || _problem != "" ) { _tabs.Set( "versions", true ); return; }
		if ( !Reviewed() ) return;
		if ( Following() ) { _tabs.Set( "overview", true ); return; }
		if ( !Installable() ) return;
		var input = new JsonObject();
		Identity( input );
 		Send( "registry.install", input );
	}

	public void Failed( string message )
	{
 		if ( _pending == "registry.stats" ) _statsError = message;
 		else if ( _pending == "registry.history" ) _historyError = message;
 		else if ( _pending == "registry.reviews" || _pending == "registry.review" || _pending == "registry.helpful" ) _feed.Failed( message );
 		else if ( _pending == "registry.rate" || _pending == "registry.subscribe" ) _accountError = message;
 		else _error = message;
 		_pending = "";
 		Display();
 	}
 
 	public void Receive( string op, JsonObject result )
 	{
 		_pending = "";
 		if ( op == "registry.stats" )
 		{
 			if ( _owner.Listing.Analytics ) _owner.Stats = result;
 		}
 		else if ( op == "registry.reviews" || op == "registry.review" || op == "registry.helpful" )
 		{
 			if ( op == "registry.review" ) _owner.UpdateAccount( result );
 			_feed.Receive( op, result );
 		}
 		else if ( op == "registry.rate" )
 		{
 			var wasFavorite = _owner.Listing.Favorite;
 			_owner.UpdateAccount( result );
 			if ( wasFavorite != _owner.Listing.Favorite ) SuperuserMotion.Pulse( _favorite, !wasFavorite );
 		}
 		else if ( op == "registry.subscribe" )
		{
			_owner.UpdateAccount( result );
			if ( result["project"] is JsonObject project )
			{
				var changed = SuperuserMenuHostRows.Text( _installed, "hash" ) != SuperuserMenuHostRows.Text( project, "hash" );
				_installed = project;
				_state = SBRegistryRow.State( _entry, project );
 				if ( changed ) { _owner.SelectRelease( _entry, false ); return; }
			}
		}
		else if ( op == "registry.history" )
		{
			_history = result;
			var items = result["items"] as JsonArray;
			if ( items.Count > 0 ) _owner.UpdateAccount( items[0] as JsonObject );
		}
		else if ( op == "registry.get" )
		{
			var fetched = new SBRegistryEntry( result );
			var source = SuperuserJson.Text( result, "source", SBRegistryWire.MaxSource, "registry" );
			if ( !_compatible && !fetched.Security && fetched.Id == _entry.Id && fetched.Hash == _entry.CompatibleHash && fetched.Version == _entry.Compatible )
			{
				_owner.SelectRelease( fetched, false );
				return;
			}
			if ( fetched.Id != _entry.Id || fetched.Hash != _entry.Hash || fetched.Version != _entry.Version || fetched.Security
				|| fetched.MinSuperuser != _entry.MinSuperuser || fetched.Legacy != _entry.Legacy || fetched.Verified != _entry.Verified
				|| fetched.Author != _entry.Author || fetched.Publisher != _entry.Publisher || SBRegistryHost.Hash( source ) != _entry.Hash )
			{
				Failed( "The publisher or version changed. Reopen the registry to review it again." );
				return;
			}
			var files = SBRegistryWire.Unpack( result, source );
			var program = SBCompiler.Compile( source );
			_problem = _owner.Problem( program );
			_trust.Facts( fetched, program );
			_entry = fetched;
			_files = files;
			_owner.UpdateAccount( result );
		}
		else if ( op == "projects" )
		{
			var projects = result["projects"] as JsonArray;
			var local = projects.Count == 1 ? projects[0] as JsonObject : null;
			var previous = SuperuserMenuHostRows.Text( _installed, "hash" );
			if ( SuperuserMenuHostRows.Text( local, "id" ) != _entry.Id || SuperuserMenuHostRows.Text( local, "hash" ) != previous || local["files"] is not JsonObject map )
			{
				Failed( "The installed project changed. Reopen the registry to review it again." );
				return;
			}
			var files = Json.Deserialize<Dictionary<string, string>>( map.ToJsonString() );
			if ( SBRegistryHost.Hash( SBCompiler.Join( files ) ) != previous ) { Failed( "Local source does not match the installed pin." ); return; }
			_old = files;
			// A broken previous release still has a useful source diff, just no trusted capability list.
			SBProgram installed = null;
			try { installed = SBCompiler.Compile( SBCompiler.Join( files ) ); }
			catch ( Exception ) { _notice.Text = "Can't read permissions from the installed version. Review all permissions."; }
			_trust.Installed( installed );
		}
		else
		{
			_installed = result;
			_state = "Installed";
			_tabs.Set( "overview", false );
		}
 		if ( op == "registry.rate" || op == "registry.helpful" || op == "registry.subscribe" ) Redraw();
 		else Display();
 	}
 }
