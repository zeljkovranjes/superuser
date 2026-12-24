/// <summary>One scroll surface for the role and the host-paged permission cards. Only the selected page is requested.</summary>
public sealed class SuperuserRanksPermissions : Sandbox.UI.Panel
{
	SuperuserRanksContext _context;
	SuperuserRanksSettings _settings;
	Sandbox.UI.Panel _scroll;
	Sandbox.UI.Panel _toolbar;
	SuperuserTextField _search;
	SuperuserSegmented _scope;
	SuperuserPager _pager;
	SuperuserStatusMark _state;
	Sandbox.UI.Panel _cards;
	List<SuperuserRanksPermissionRow> _rows = new List<SuperuserRanksPermissionRow>();
	SuperuserMenuRank _rank;
	SuperuserMenuRank _definition;
	SuperuserMenuQuery _query = new SuperuserMenuQuery();
	string _typed = "";
	int _version = -1;
	int _stamp = -1;

	public SuperuserRanksPermissions( SuperuserRanksContext context )
	{
		_context = context;
		AddClass( "ranks-permissions" );
		_scroll = AddChild<Sandbox.UI.Panel>( "rank-permission-scroll superuser-scroll" );
		_scroll.CanDragScroll = false;
		_settings = _scroll.AddChild( new SuperuserRanksSettings( context ) );
		_toolbar = _scroll.AddChild<Sandbox.UI.Panel>( "ranks-toolbar" );
		_search = SuperuserRanksUi.Search( _toolbar, SuperuserLocale.Text( "Search permissions" ) );
		_scope = _toolbar.AddChild( new SuperuserSegmented() );
		_scope.AddClass( "ranks-scope" );
		_scope.Add( "permissions", SuperuserLocale.Text( "All" ), "", "" );
		_scope.Add( "granted", SuperuserLocale.Text( "Granted" ), "", "" );
		_scope.Set( "permissions", false );
		System.Action<string> scoped = value => { Ask( 0 ); };
		_scope.Changed = scoped;
		_state = SuperuserEmptyState.Add( _scroll, "" );
		_cards = _scroll.AddChild<Sandbox.UI.Panel>( "rank-permission-cards" );
		_pager = AddChild( new SuperuserPager() );
		System.Action<int> turned = number =>
		{
			// Start the next page at its search field, not at the last row of the previous page.
			var offset = _scroll.ScrollOffset;
			offset.y += MathF.Min( 0f, _toolbar.Box.Rect.Top - _scroll.Box.Rect.Top );
			_scroll.ScrollOffset = offset;
			Ask( number );
		};
		_pager.Changed = turned;
	}

	public void TakeIn( SuperuserMenuRank rank, bool fresh )
	{
		fresh = fresh || _rank is null || _rank.Id != rank.Id;
		_rank = rank;
		_settings.TakeIn( rank, fresh );
		if ( !fresh )
		{
			// Titles in a source badge can change without the permission key or its effect changing.
			RefreshEffects();
			return;
		}
		_definition = null;
		_search.Text = "";
		_typed = "";
		_scope.Set( "permissions", false );
		_scroll.ScrollOffset = Vector2.Zero;
		ClearCards();
		_pager.Set( 0, 1 );
		Ask( 0 );
	}

	public void TakeDefinition( SuperuserMenuRank definition )
	{
		if ( definition is null || _rank is null || definition.Id != _rank.Id ) return;
		_definition = definition;
		_settings.TakeDefinition( definition );
		RefreshEffects();
	}

	void Ask( int page )
	{
		if ( _rank is null ) return;
		_query = SuperuserRanksRules.Query( _scope.Value, _rank.Id, _typed, page );
		_stamp = -1;
		_version = -1;
	}

	void ClearCards()
	{
		_rows.Clear();
		_cards.DeleteChildren( true );
	}

	public void Pulse()
	{
		if ( _rank is null || !SuperuserRanksRules.MayEdit( _context.Data ) || _rank.Id == SuperuserRanksRules.Owner ) return;
		_settings.Pulse();
		var typed = _search.Text ?? "";
		if ( typed != _typed )
		{
			_typed = typed;
			Ask( 0 );
		}
		var data = _context.Data;
		if ( _version == data.Version() ) return;
		_version = data.Version();
		var page = data.Page( _query );
		if ( page.Stamp == _stamp ) return;
		_stamp = page.Stamp;
		if ( page.State == "pending" )
		{
			if ( _rows.Count == 0 ) Message( SuperuserLocale.Text( "Loading" ), true, false );
			return;
		}
		if ( page.State == "failed" )
		{
			ClearCards();
			_pager.Set( 0, 1 );
			Message( page.Problem != "" ? page.Problem : SuperuserLocale.Text( "The server couldn't send this list." ), false, true );
			return;
		}
		_pager.Set( _query.Page, page.Pages );
		if ( _query.Page != _pager.Page )
		{
			// Clearing the last grant on the last page can remove that page entirely.
			Ask( _pager.Page );
			return;
		}
		var empty = _scope.Value == "granted" && _query.Search == "" ? "This rank grants nothing yet: show All to allow one" : "No permissions match";
		Message( page.Items.Count == 0 ? SuperuserLocale.Text( empty ) : "", false, false );
		Show( page );
	}

	void Message( string text, bool loading, bool error )
	{
		_state.Text = text;
		_state.Loading( loading );
		_state.SetClass( "hidden", text == "" );
		_state.SetClass( "error", error );
	}

	string Group( SuperuserMenuPermission permission )
	{
		var module = permission.Module;
		var category = SuperuserLocale.Text( permission.Category );
		// A stopped module leaves explicit keys behind but no registered owner. Don't label those as Core.
		if ( module == "" && !permission.Key.StartsWith( "admin." ) )
			return category == "" ? SuperuserLocale.Text( "Other" ) : category;
		var title = SuperuserLocale.Text( "Core" );
		if ( module != "" )
		{
			title = module;
			var installed = _context.Data.Modules();
			for ( int i = 0; i < installed.Count; i++ )
			{
				if ( installed[i].Id != module ) continue;
				if ( installed[i].Title != "" ) title = SuperuserLocale.Text( installed[i].Title );
				title = SuperuserAddonMark.Named( installed[i], title );
				break;
			}
		}
		return category == "" || category == title ? title : title + " / " + category;
	}

	// The host groups before paging. Keep focused controls and expanded descriptions when just effects change.
	void Show( SuperuserMenuPage page )
	{
		var rebuild = page.Items.Count != _rows.Count;
		for ( int i = 0; !rebuild && i < _rows.Count; i++ )
		{
			var next = page.Items[i] as SuperuserMenuPermission;
			var current = _rows[i].Permission;
			rebuild = current.Key != next.Key || current.Category != next.Category || current.Module != next.Module
				|| current.Title != next.Title || current.Description != next.Description;
		}
		if ( rebuild ) ClearCards();
		Sandbox.UI.Panel card = null;
		SuperuserMenuPermission previous = null;
		for ( int i = 0; i < page.Items.Count; i++ )
		{
			var permission = page.Items[i] as SuperuserMenuPermission;
			if ( rebuild )
			{
				if ( previous is null || previous.Module != permission.Module || previous.Category != permission.Category )
				{
					card = _cards.AddChild<Sandbox.UI.Panel>( "rank-permission-card" );
					SuperuserSectionHeader.Add( card, Group( permission ) );
				}
				var row = card.AddChild( new SuperuserRanksPermissionRow( _context, _rank.Id, permission ) );
				_rows.Add( row );
				previous = permission;
			}
			_rows[i].Show( permission, _definition );
		}
	}

	void RefreshEffects()
	{
		for ( int i = 0; i < _rows.Count; i++ ) _rows[i].Show( _rows[i].Permission, _definition );
	}

	public bool Back()
	{
		if ( (_search.Text ?? "") == "" ) return false;
		_search.Text = "";
		return true;
	}
}

/// <summary>The radio group edits only the local entry. An inherited denial can still defeat a local grant.</summary>
public sealed class SuperuserRanksPermissionRow : Sandbox.UI.Panel
{
	SuperuserRanksContext _context;
	string _id;
	string _direct = "";
	string _source = "";
	string _inherited = "";
	SuperuserJellyRadio _choice;
	Sandbox.UI.Panel _words;
	Sandbox.UI.Panel _origin;
	Sandbox.UI.Label _via;

	public SuperuserMenuPermission Permission { get; private set; }

	public SuperuserRanksPermissionRow( SuperuserRanksContext context, string id, SuperuserMenuPermission permission )
	{
		_context = context;
		_id = id;
		AddClass( "rank-permission-row" );
		var line = AddChild<Sandbox.UI.Panel>( "permission-line" );
		_words = line.AddChild<Sandbox.UI.Panel>( "permission-words" );
		var title = permission.Title;
		if ( title != "" && title != permission.Key )
			SuperuserText.Clip( _words.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( title ), "permission-title" ) ) );
		var key = _words.AddChild( new Sandbox.UI.Label( permission.Key, "permission-key" ) );
		System.Action flip = () => { Set( _direct == "allow" ? "unset" : "allow" ); };
		key.AddEventListener( "ondoubleclick", flip );
		var description = SuperuserLocale.Text( permission.Description );
		if ( permission.Key.StartsWith( "native." ) )
			description += " " + SuperuserLocale.Text( "Allow requests this Sandbox permission. The dedicated server's permission helper and operator allowlist control the native grant." );
		if ( description != "" )
		{
			var details = AddChild( new Sandbox.UI.Label( description.Trim(), "permission-description hidden" ) );
			System.Action reveal = () => { details.SetClass( "hidden", !details.HasClass( "hidden" ) ); };
			line.AddChild( new SuperuserIconButton( "help", SuperuserLocale.Text( "Description" ), "", reveal ) );
		}
		_choice = line.AddChild( new SuperuserJellyRadio() );
		_choice.AddClass( "permission-choice" );
		_choice.Choices( new List<string> { "allow", "deny", "unset" },
			new List<string> { SuperuserLocale.Text( "Allow" ), SuperuserLocale.Text( "Deny" ), SuperuserLocale.Text( "Clear" ) }, "unset", false );
		System.Action<string> change = how => { Set( how ); };
		_choice.Changed = change;
		SUNetGate.Over( _choice, context.Data, "group" );
	}

	public void Show( SuperuserMenuPermission permission, SuperuserMenuRank definition )
	{
		Permission = permission;
		var effect = permission.Effect;
		var deny = effect.StartsWith( "deny:" );
		var allow = effect.StartsWith( "allow:" );
		// Only an inherited deny can mask a direct entry. Don't guess its Undo while the full definition is loading.
		var direct = effect == "allow" || effect == "deny" ? effect : "unset";
		if ( deny && definition is null ) direct = "";
		else if ( deny && definition.Allowed.Contains( permission.Key ) ) direct = "allow";
		_choice.SetClass( "disabled", direct == "" );
		_choice.AcceptsFocus = direct != "";
		_choice.Set( direct, false );
		_direct = direct;
		if ( !deny && !allow )
		{
			if ( _origin is not null ) _origin.AddClass( "hidden" );
			_inherited = "";
			return;
		}
		var source = _context.Title( effect.Substring( deny ? 5 : 6 ) );
		if ( _source == source && _inherited == effect ) return;
		_source = source;
		_inherited = effect;
		if ( _origin is null )
		{
			_origin = _words.AddChild<Sandbox.UI.Panel>( "permission-origin" );
			SuperuserStatusBadge.Add( _origin, SuperuserLocale.Text( "Inherited" ), "muted" );
			_via = _origin.AddChild( new Sandbox.UI.Label( "", "permission-via" ) );
		}
		_origin.RemoveClass( "hidden" );
		_via.SetClass( "denied", deny );
		_via.Text = SuperuserLocale.Format( deny ? "Denied by {0}" : "Allowed by {0}", source, null, null );
	}

	bool Editable()
	{
		if ( !_choice.IsValid() || _direct == "" || !SuperuserRanksRules.MayEdit( _context.Data ) ) return false;
		var rank = _context.Find( _id );
		return rank is not null && _id != SuperuserRanksRules.Owner && rank.EffectiveImmunity < _context.Data.Immunity();
	}

	void Set( string how )
	{
		if ( !_choice.IsValid() ) return;
		// The live host answer, not the click, moves the selection. Refusals never leave an optimistic grant behind.
		_choice.Set( _direct, false );
		if ( !Editable() || how == _direct ) return;
		var args = " " + _id + " " + SuperuserMenuLines.Quote( Permission.Key );
		var text = how == "allow" ? "{0} allows {1}" : how == "deny" ? "{0} denies {1}" : "{0} no longer sets {1}";
		SuperuserMenuSections.Change( this, "group " + how + args, SuperuserLocale.Format( text, _context.Title( _id ), Permission.Key, null ), "group " + _direct + args );
	}

	protected override void OnRightClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnRightClick( e );
		e.StopPropagation();
		if ( !Editable() ) return;
		var menu = SuperuserContextMenu.OpenAt( this, Mouse.Position );
		menu.AddHeading( Permission.Key );
		System.Action allow = () => { Set( "allow" ); };
		System.Action deny = () => { Set( "deny" ); };
		System.Action clear = () => { Set( "unset" ); };
		menu.Add( "check", SuperuserLocale.Text( "Allow" ), "", _direct != "allow", "", allow );
		menu.Add( "ban", SuperuserLocale.Text( "Deny" ), "", _direct != "deny", "", deny );
		menu.Add( "reset", SuperuserLocale.Text( "Clear" ), "", _direct != "unset", "", clear );
	}
}
