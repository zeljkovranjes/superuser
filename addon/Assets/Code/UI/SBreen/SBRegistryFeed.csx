/// <summary>One drawer, one pinned release. Draft text survives tab changes and rejected requests, never a change of release.</summary>
public sealed class SBRegistryFeed
{
	SBRegistryDetail _detail;
	SBRegistryEntry _listing;
	SBRegistryEntry _release;
	JsonObject _page;
	int _index;
	string _filter = "all";
	string _sort = "helpful";
	string _error = "";
	bool _writing;
	string _recommend = "";
	string _draft = "";
	SuperuserTextField _input;
	SuperuserButton _submit;
	Sandbox.UI.Label _count;
	string _last;

	public SBRegistryFeed( SBRegistryDetail detail, SBRegistryEntry listing, SBRegistryEntry release )
	{
		_detail = detail;
		_listing = listing;
		_release = release;
	}

 	public void Open()
 	{
 		if ( !_writing && _error == "" ) _page = null;
 	}
 
	public void Detach()
	{
		if ( _input is null ) return;
		if ( _writing ) _draft = _input.Text ?? "";
		_input = null;
		_submit = null;
		_count = null;
	}

	public void Tick()
	{
		if ( _input is null || _input.Text == _last ) return;
		Validate();
	}

	void Validate()
	{
		_last = _input.Text ?? "";
		_count.Text = _last.Length + " / " + SBRegistryWire.ReviewLimit;
		var valid = SBRegistryWire.ReviewText( _last, true );
		_count.SetClass( "error", !valid && _last.Length > 0 );
		_submit.SetEnabled( _detail.Idle && _recommend != "" && valid, "Choose a recommendation and enter your review." );
	}

	void Refresh( int page )
	{
		_index = page;
		_page = null;
		_error = "";
		_detail.Display();
	}

	public void Draw( Sandbox.UI.Panel parent )
	{
		if ( _page is null )
		{
			if ( _error != "" )
			{
				SBRegistryRow.Plain( parent, "module-error", _error );
				System.Action retry = () => Refresh( _index );
				SuperuserEmptyState.Action( parent, "Retry", retry );
				return;
			}
			if ( _detail.Idle )
			{
				var query = new JsonObject();
				query["filter"] = JsonValue.Create( _filter );
				query["sort"] = JsonValue.Create( _sort );
				query["page"] = JsonValue.Create( _index );
				_detail.Send( "registry.reviews", query );
			}
			SuperuserEmptyState.Add( parent, "Loading reviews…" ).Loading( true );
			return;
		}
		var bar = parent.AddChild<Sandbox.UI.Panel>( "ui-action-row review-tools" );
		Filter( bar, "all", "All" );
		Filter( bar, "up", "Recommended" );
		Filter( bar, "down", "Not Recommended" );
		var sort = bar.AddChild( new SuperuserDropdown() );
		sort.AddClass( "review-sort ui-compact" );
		sort.Add( "helpful", "Most Helpful" );
		sort.Add( "newest", "Newest" );
		sort.Set( _sort, false );
		System.Action<string> order = value => { _sort = value; Refresh( 0 ); };
		sort.Changed = order;
		var own = _page["own"] as JsonObject;
		if ( !_detail.PublicCatalog && !_listing.Mine )
		{
			System.Action compose = () =>
			{
				if ( !_detail.Idle || !SBClient.Allowed( _detail ) ) return;
				_writing = !_writing;
				_error = "";
				_draft = own is null ? "" : own["text"].GetValue<string>();
				_recommend = own is not null ? (own["positive"].GetValue<bool>() ? "up" : "down") : _listing.Vote == 0 ? "" : _listing.Vote > 0 ? "up" : "down";
				_detail.Display();
				if ( _input is not null ) _input.Focus();
			};
			var write = bar.AddChild( new SuperuserButton( _writing ? "Cancel" : own is null ? "Write a Review" : "Edit Review", "secondary review-write ui-compact", compose ) );
			write.SetEnabled( _detail.Idle, "" );
			if ( _writing ) Compose( parent, own );
		}
		else if ( _listing.Mine ) SBRegistryRow.Plain( parent, "registry-secondary", "You can’t review your own module." );
		if ( _error != "" ) SBRegistryRow.Plain( parent, "registry-secondary error", _error );
		var items = _page["items"] as JsonArray;
		for ( var i = 0; i < items.Count; i++ ) Card( parent, items[i] as JsonObject );
		if ( items.Count == 0 ) SuperuserEmptyState.Add( parent, _listing.Reviews == 0 ? "No reviews yet" : "No reviews match this filter" );
		var count = _page["count"].GetValue<int>();
		if ( count <= SBRegistryWire.ReviewPageSize ) return;
		var pager = parent.AddChild( new SuperuserPager() );
		pager.Set( _index, 1 + (count - 1) / SBRegistryWire.ReviewPageSize );
		System.Action<int> turn = page => Refresh( page );
		pager.Changed = turn;
	}

	void Filter( Sandbox.UI.Panel bar, string key, string label )
	{
		System.Action pick = () => { if ( key == _filter ) return; _filter = key; Refresh( 0 ); };
		SuperuserFilterChip.SetActive( SuperuserFilterChip.Add( bar, label, "", pick ), key == _filter );
	}

	void Compose( Sandbox.UI.Panel parent, JsonObject own )
	{
		var card = parent.AddChild<Sandbox.UI.Panel>( "registry-card review-composer" );
		var header = card.AddChild<Sandbox.UI.Panel>( "registry-tools" );
		var choice = header.AddChild( new SuperuserSegmented() );
		choice.Add( "up", "Recommend", "thumbs-up", "" );
		choice.Add( "down", "Not Recommend", "thumbs-down", "" );
		choice.Set( _recommend, false );
		System.Action<string> change = value => { _recommend = value; Validate(); };
		choice.Changed = change;
		SuperuserStatusBadge.Add( header, "v" + _release.Version, "muted" );
		if ( own is not null && own["version"].GetValue<string>() != _release.Version )
			SBRegistryRow.Plain( card, "registry-secondary", "This replaces your review of v" + own["version"].GetValue<string>() + "." );
		_input = card.AddChild( new SuperuserTextField() );
		_input.AddClass( "superuser-field superuser-scroll review-input" );
		_input.Multiline = true;
		_input.MaxLength = SBRegistryWire.ReviewLimit;
 		foreach ( var child in _input.Children )
 			if ( child is Sandbox.UI.Label label && child.HasClass( "content-label" ) ) { label.Tokenize = false; label.IsRich = false; }
 		_input.ReadOnly = !_detail.Idle;
 		choice.SetClass( "locked", !_detail.Idle );
		_input.Placeholder = "What worked well? What should others know?";
		_input.Text = _draft;
		var footer = card.AddChild<Sandbox.UI.Panel>( "registry-tools" );
		_count = SBRegistryRow.Plain( footer, "registry-secondary", "" );
		System.Action submit = () =>
		{
			if ( !_detail.Idle || _listing.Mine || !SBClient.Allowed( _detail ) || _recommend == "" || !SBRegistryWire.ReviewText( _input.Text, true ) ) return;
			var query = new JsonObject();
			query["hash"] = JsonValue.Create( _release.Hash );
			query["text"] = JsonValue.Create( _input.Text.Trim() );
			query["vote"] = JsonValue.Create( _recommend );
			_error = "";
			_detail.Send( "registry.review", query );
			_input.ReadOnly = true;
			choice.AddClass( "locked" );
			SuperuserLatticeLoader.SetBusy( _submit, true );
			_submit.SetEnabled( false, "" );
		};
		_submit = footer.AddChild( new SuperuserButton( own is null ? "Submit review" : "Update review", "primary review-submit", submit ) );
		Validate();
	}

	void Card( Sandbox.UI.Panel parent, JsonObject item )
	{
		var mine = item["mine"].GetValue<bool>();
		var positive = item["positive"].GetValue<bool>();
		var voted = item["voted"].GetValue<bool>();
		var version = item["version"].GetValue<string>();
		var older = SBRegistryWire.Newer( _listing.Version, version );
		var card = parent.AddChild<Sandbox.UI.Panel>( "registry-card review-card" );
		var header = card.AddChild<Sandbox.UI.Panel>( "registry-tools" );
		SuperuserStatusBadge.Add( header, positive ? "Recommended" : "Not Recommended", positive ? "ok" : "error" );
		SuperuserText.Clip( SBRegistryRow.Plain( header, "review-author", item["author"].GetValue<string>() ) );
		if ( mine ) SuperuserStatusBadge.Add( header, "You", "muted" );
		SBRegistryRow.Plain( header, "registry-date", SuperuserUtc.Text( item["at"].GetValue<long>() / 1000 ) );
		SBRegistryRow.Plain( card, older ? "review-version older" : "review-version", "Reviewed on v" + version + (older ? "  ·  Older version" : "") );
		SBRegistryRow.Plain( card, "registry-prose", item["text"].GetValue<string>() ).Selectable = true;
		if ( _detail.PublicCatalog ) return;
		System.Action toggle = () =>
		{
			if ( mine || !_detail.Idle || !SBClient.Allowed( _detail ) ) return;
			var query = new JsonObject();
			query["key"] = JsonValue.Create( item["key"].GetValue<string>() );
			query["enabled"] = JsonValue.Create( !voted );
			_error = "";
			_detail.Send( "registry.helpful", query );
		};
		var button = SuperuserModulesParts.Link( card, "Helpful (" + item["helpful"].GetValue<int>() + ")", voted ? "check" : "thumbs-up", toggle );
		button.AddClass( "review-helpful" );
		button.SetClass( "active", voted );
		button.SetEnabled( !mine && _detail.Idle, mine ? "You can’t vote on your own review." : "" );
	}

	public void Failed( string message ) => _error = message;

	public void Receive( string op, JsonObject result )
	{
		_error = "";
		if ( op == "registry.reviews" )
		{
			_listing.Reviews = result["total"].GetValue<int>();
			var last = Math.Max( 0, (result["count"].GetValue<int>() - 1) / SBRegistryWire.ReviewPageSize );
			if ( _index > last ) { _index = last; return; }
			_page = result;
		}
		else if ( op == "registry.review" )
		{
			_writing = false;
			_draft = "";
			_filter = "all";
			_sort = "newest";
			_index = 0;
			_page = null;
		}
		else if ( _page is not null )
		{
			var items = _page["items"] as JsonArray;
			for ( var i = 0; i < items.Count; i++ )
			{
				if ( items[i]["key"].GetValue<string>() != result["key"].GetValue<string>() ) continue;
				items[i]["voted"] = JsonValue.Create( result["voted"].GetValue<bool>() );
				items[i]["helpful"] = JsonValue.Create( result["helpful"].GetValue<int>() );
				break;
			}
		}
	}
}
