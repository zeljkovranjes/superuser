/// <summary>Inspect a registry snapshot, never an installed project. Submission actions bind to the selected ticket.</summary>
public sealed class SBRegistryReview : Sandbox.UI.Panel
{
	SBRegistry _owner;
	Sandbox.UI.Panel _selected;
	Sandbox.UI.Panel _inspector;
	Sandbox.UI.Panel _drawer;
	Sandbox.UI.Panel _preview;
	Sandbox.UI.Panel _bulk;
	Sandbox.UI.Label _count;
	SuperuserButton _unlist;
	SuperuserIconButton _pickAll;
	Dictionary<string, SuperuserIconButton> _checks = new Dictionary<string, SuperuserIconButton>();
	List<string> _active = new List<string>();
	bool _queue;
	bool _submissions;

	public SBRegistryReview( SBRegistry owner, JsonArray rows, string view )
	{
		_owner = owner;
		_queue = view == "queue";
		_submissions = view == "submissions";
		AddClass( _queue || _submissions ? "mod-split" : "mod-column mod-modules" );
		var table = AddChild<Sandbox.UI.Panel>( "superuser-table dense mod-table" );
		if ( _queue || _submissions )
		{
			table.AddClass( "mod-rail" );
			_inspector = AddChild<Sandbox.UI.Panel>( "mod-inspector" );
		}
		else
		{
			var header = table.AddChild<Sandbox.UI.Panel>( "table-header" );
			System.Action toggle = () => SelectAll( !_pickAll.Active );
			_pickAll = Check( header, "Select all on this page", toggle );
			SBRegistryModeration.Header( header, "mod-module", "Module" );
			SBRegistryModeration.Header( header, "mod-author", "Author" );
			SBRegistryModeration.Header( header, "mod-version", "Version" );
			SBRegistryModeration.Header( header, "mod-status", "Status" );
			SBRegistryModeration.Header( header, "mod-date", "Published" );
			SBRegistryModeration.Header( header, "mod-quick", "Actions" );
		}
		var body = table.AddChild<Sandbox.UI.Panel>( "table-body superuser-scroll" );
		for ( int i = 0; i < rows.Count; i++ ) Module( body, rows[i] as JsonObject, i );
		if ( _queue || _submissions ) return;
		_pickAll.SetEnabled( _checks.Count > 0, "Deleted modules cannot be selected." );
		_bulk = AddChild<Sandbox.UI.Panel>( "mod-bulk hidden" );
		_count = SBRegistryRow.Plain( _bulk, "mod-name", "" );
		System.Action unlist = () => Bulk( "unlist" );
		_unlist = _bulk.AddChild( new SuperuserButton( "Bulk Unlist", "secondary", unlist ) );
		System.Action delete = () => Bulk( "delete" );
		_bulk.AddChild( new SuperuserButton( "Bulk Delete", "destructive", delete ) );
		System.Action clear = () => SelectAll( false );
		_bulk.AddChild( new SuperuserIconButton( "close", "Clear selection", "", clear ) );
	}

	static string Text( JsonObject row, string key ) => SuperuserMenuHostRows.Text( row, key );

	static SuperuserIconButton Check( Sandbox.UI.Panel parent, string label, System.Action toggle )
	{
		var box = parent.AddChild( new SuperuserIconButton( "check", label, "", toggle ) );
		box.AddClass( "mod-check" );
		return box;
	}

	void SelectAll( bool value )
	{
		foreach ( var id in _checks.Keys ) _checks[id].Active = value;
		Selection();
	}

	void Selection()
	{
		int total = 0;
		int active = 0;
		foreach ( var id in _checks.Keys )
		{
			if ( !_checks[id].Active ) continue;
			total++;
			if ( _active.Contains( id ) ) active++;
		}
		_pickAll.Active = total > 0 && total == _checks.Count;
		_pickAll.SetIcon( total > 0 && !_pickAll.Active ? "remove" : "check" );
		_pickAll.SetClass( "partial", total > 0 && !_pickAll.Active );
		_count.Text = total + " selected";
		_bulk.SetClass( "hidden", total == 0 );
		SetClass( "has-selection", total > 0 );
		_unlist.SetEnabled( active > 0, "Already unlisted." );
	}

	void Bulk( string action )
	{
		var ids = new JsonArray();
		var names = new List<string>();
		foreach ( var id in _checks.Keys )
		{
			if ( !_checks[id].Active || action == "unlist" && !_active.Contains( id ) ) continue;
			ids.Add( JsonValue.Create( id ) );
			names.Add( id );
		}
		if ( ids.Count == 0 ) return;
		var input = SBRegistryAction.Request( action, "" );
		input["ids"] = ids;
		_owner.Prompt( input, ids.Count + (ids.Count == 1 ? " module: " : " modules: ") + string.Join( ", ", names ) );
	}

	static void Status( Sandbox.UI.Panel parent, JsonObject item )
	{
		var status = Text( item, "status" );
		if ( status == "pending" ) SuperuserStatusBadge.Add( parent, "Pending", "warn" );
		else if ( status == "deleted" ) SuperuserStatusBadge.Add( parent, "Deleted", "error" );
		else if ( status == "unlisted" ) SuperuserStatusBadge.Add( parent, "Unlisted", "warn" );
		else SuperuserStatusBadge.Add( parent, "Active", "ok" );
	}

	void Module( Sandbox.UI.Panel body, JsonObject item, int index )
	{
		var id = Text( item, "id" );
		var title = Text( item, "title" );
		if ( title == "" ) title = id;
		var author = Text( item, "author" );
		var status = Text( item, "status" );
		Sandbox.UI.Panel row = null;
		System.Action inspect = () => Inspect( row, item );
		row = SBRegistryModeration.Row( body, index, inspect );
		if ( _queue || _submissions )
		{
			if ( _submissions )
			{
				SuperuserIcons.Add( row, "module" );
				SBRegistryModeration.Words( row, id, author + "  ·  " + Text( item, "category" ) );
			}
			else
			{
				var automatic = Text( item, "origin" ) == "automatic";
				SuperuserIcons.Add( row, automatic ? "warning" : "flag" );
				SBRegistryModeration.Words( row, title, author + "  ·  " + Text( item, "reason" ) );
			}
			if ( index == 0 ) inspect();
			return;
		}
		if ( status != "deleted" )
		{
			System.Action toggle = () => { _checks[id].Active = !_checks[id].Active; Selection(); };
			_checks[id] = Check( row, "Select module", toggle );
			if ( status == "active" ) _active.Add( id );
		}
		else row.AddChild<Sandbox.UI.Panel>( "mod-check" );
		var identity = row.AddChild<Sandbox.UI.Panel>( "table-cell mod-module" );
		SuperuserIcons.Add( identity, "module" );
		SBRegistryModeration.Words( identity, title, id );
		if ( SuperuserMenuHostRows.Bool( item, "verified" ) ) SuperuserIcons.Add( identity, "check" ).AddClass( "mod-verified" );
		SBRegistryRow.Plain( row, "table-cell mod-author", author );
		SBRegistryRow.Plain( row, "table-cell mod-version", Text( item, "version" ) );
		Status( row.AddChild<Sandbox.UI.Panel>( "table-cell mod-status" ), item );
		SBRegistryRow.Plain( row, "table-cell mod-date", SuperuserUtc.Day( SuperuserMenuHostRows.Long( item, "published" ) ) );
		var actions = row.AddChild<Sandbox.UI.Panel>( "table-cell mod-quick ui-compact-actions" );
		actions.AddChild( new SuperuserIconButton( "search", "Inspect", "", inspect ) );
		if ( status == "deleted" ) return;
		var active = status == "active";
		System.Action list = () => _owner.Change( active ? "unlist" : "relist", id, title );
		actions.AddChild( new SuperuserIconButton( active ? "eye-off" : "eye", active ? "Unlist" : "Relist", "", list ) );
		System.Action delete = () => _owner.Change( "delete", id, title );
		actions.AddChild( new SuperuserIconButton( "delete", "Delete", "", delete ) ).AddClass( "mod-delete" );
	}

	public bool Back()
	{
		if ( _preview is not null ) { ClosePreview(); return true; }
		if ( _drawer is not null ) { Dismiss(); return true; }
		return false;
	}

	void Dismiss()
	{
		ClosePreview();
		_drawer.Delete( true );
		_drawer = null;
		_inspector = null;
		_selected.RemoveClass( "selected" );
		_selected = null;
	}

	void Inspect( Sandbox.UI.Panel row, JsonObject item )
	{
		if ( _drawer is not null ) return;
		ClosePreview();
		if ( _selected is not null ) _selected.RemoveClass( "selected" );
		_selected = row;
		row.AddClass( "selected" );
		if ( !_queue && !_submissions )
		{
			_drawer = AddChild<Sandbox.UI.Panel>( "players-drawer" );
			System.Action dismiss = Dismiss;
			_drawer.AddChild<Sandbox.UI.Panel>( "drawer-shade" ).AddEventListener( "onclick", dismiss );
			_inspector = _drawer.AddChild<Sandbox.UI.Panel>( "player-profile mod-inspector" );
			var exit = SuperuserIconButton.Close( _inspector, dismiss );
			exit.Rename( "Close inspector" );
			exit.AddClass( "mod-close" );
		}
		else _inspector.DeleteChildren( true );
		var scroll = _inspector.AddChild<Sandbox.UI.Panel>( "mod-column mod-scroll superuser-scroll" );
		var id = Text( item, "id" );
		var title = Text( item, "title" );
		var author = Text( item, "author" );
		var status = Text( item, "status" );
		var verified = SuperuserMenuHostRows.Bool( item, "verified" );
		var heading = scroll.AddChild<Sandbox.UI.Panel>( "mod-line" );
		Status( heading, item );
		if ( verified ) SuperuserStatusBadge.Add( heading, "Verified", "ok" );
		var prefix = _submissions ? "Submitted " : "v" + Text( item, "version" ) + "  ·  ";
		SBRegistryRow.Plain( heading, "mod-sub", prefix + SuperuserUtc.Day( SuperuserMenuHostRows.Long( item, "published" ) ) );
		SBRegistryRow.Plain( scroll, "mod-title", title == "" ? id : title );
		SBRegistryRow.Plain( scroll, "mod-id", id ).Selectable = true;
		SBRegistryRow.Plain( scroll, "mod-copy", "By " + author );
		if ( _submissions )
		{
			SBRegistryRow.Plain( scroll, "mod-copy", "Category: " + Text( item, "category" ) );
			var description = Text( item, "description" );
			if ( description != "" ) SBRegistryRow.Plain( scroll, "mod-copy", description ).Selectable = true;
		}
		if ( _queue )
		{
			SuperuserSectionHeader.Add( scroll, Text( item, "origin" ) == "automatic" ? "Automatic flag" : "User report" );
			SBRegistryRow.Plain( scroll, "mod-copy mod-reason", Text( item, "reason" ) ).Selectable = true;
		}
		SuperuserSectionHeader.Add( scroll, "Compiler-inferred capabilities" );
		var capabilities = SuperuserMenuHostRows.Texts( item, "capabilities" );
		if ( capabilities.Count == 0 ) SBRegistryRow.Plain( scroll, "mod-copy", "None" );
		else
		{
			var group = scroll.AddChild<Sandbox.UI.Panel>( "mod-line mod-tags" );
			foreach ( var value in capabilities )
			{
				var tone = SBRegistryEntry.Tone( value );
				var pill = SuperuserTagPill.Add( group, "", tone, null );
				SBRegistryRow.SetPlain( pill.GetChild( 0, false ) as Sandbox.UI.Label, value );
				pill.SetClass( "heavy", tone == "heavy" );
				pill.AcceptsFocus = false;
			}
		}
		var tools = scroll.AddChild<Sandbox.UI.Panel>( "mod-line" );
		System.Action preview = () => Preview( item );
		var source = tools.AddChild( new SuperuserButton( "Source Preview", "secondary", preview ) );
		source.LeadingIcon( "code" );
		var footer = _inspector.AddChild<Sandbox.UI.Panel>( "mod-line mod-footer" );
		if ( _submissions )
		{
			var ticket = Text( item, "ticket" );
			var caption = id + "  ·  " + author;
			System.Action reject = () => _owner.Change( "reject", ticket, caption );
			System.Action approve = () => _owner.Change( "approve", ticket, caption );
			footer.AddChild( new SuperuserButton( "Reject", "destructive", reject ) );
			footer.AddChild( new SuperuserButton( "Approve", "primary", approve ) );
			return;
		}
		if ( _owner.Admin && status != "deleted" )
		{
			System.Action verify = () => _owner.Change( verified ? "unverify" : "verify", id, title );
			tools.AddChild( new SuperuserButton( verified ? "Unverify" : "Verify", "ghost", verify ) );
		}
		if ( _queue )
		{
			System.Action dismiss = () => _owner.Change( "dismiss", Text( item, "flag" ), id + ": " + Text( item, "reason" ) );
			footer.AddChild( new SuperuserButton( "Dismiss", "ghost", dismiss ) );
		}
		if ( status != "deleted" )
		{
			var active = status == "active";
			System.Action list = () => _owner.Change( active ? "unlist" : "relist", id, title );
			footer.AddChild( new SuperuserButton( active ? "Unlist" : "Relist", "secondary", list ) );
			System.Action delete = () => _owner.Change( "delete", id, title );
			footer.AddChild( new SuperuserButton( "Delete", "destructive", delete ) );
		}
		else if ( _owner.Admin )
		{
			System.Action purge = () => _owner.Change( "purge", id, title );
			footer.AddChild( new SuperuserButton( "Purge permanently", "destructive", purge ) );
		}
		var publisher = Text( item, "publisher" );
		System.Action ban = () => _owner.Change( "ban", publisher, author );
		footer.AddChild( new SuperuserButton( "Ban Author", "destructive", ban ) ).SetEnabled( publisher != "", "No publisher on record." );
	}

	void ClosePreview()
	{
		if ( _preview is null ) return;
		_owner.CancelRead();
		SuperuserMenuSections.ReleaseKeys( _preview );
		_preview.Delete( true );
		_preview = null;
	}

	void Preview( JsonObject item )
	{
		ClosePreview();
		_preview = _inspector.AddChild<Sandbox.UI.Panel>( "mod-preview" );
		var head = _preview.AddChild<Sandbox.UI.Panel>( "mod-line" );
		System.Action close = ClosePreview;
		head.AddChild( new SuperuserIconButton( "arrow-left", _submissions ? "Back to submission" : "Back to module", "Esc", close ) ).Focus();
		var revision = _submissions ? "Pending" : "v" + Text( item, "version" );
		SuperuserText.Clip( SBRegistryRow.Plain( head, "mod-name", Text( item, "id" ) + "  ·  " + revision ) );
		var body = _preview.AddChild<Sandbox.UI.Panel>( "mod-column" );
		SuperuserEmptyState.Add( body, "Loading source…" ).Loading( true );
		System.Action<JsonObject> received = reply =>
		{
			body.DeleteChildren( true );
			if ( !SuperuserMenuHostRows.Bool( reply, "ok" ) )
			{
				System.Action retry = () => Preview( item );
				SBRegistryModeration.Error( body, reply, retry );
				return;
			}
			var source = Text( reply, "source" );
			var pin = Text( item, "hash" );
			if ( source == "" || source.Length > SBRegistryWire.MaxSource || _submissions && Text( reply, "hash" ) != pin || SBRegistryHost.Hash( source ) != pin )
			{
				SBRegistryRow.Plain( body, "mod-copy mod-error", "Source does not match the selection. Refresh the list and inspect it again." );
				return;
			}
			ReadSource( body, source );
		};
		var request = _submissions ? SBRegistryAction.Request( "submissionSource", Text( item, "ticket" ) ) : SBRegistryAction.Request( "source", Text( item, "id" ) );
		_owner.ModRequest( request, false, received );
	}

	static void ReadSource( Sandbox.UI.Panel body, string source )
	{
		var reader = body.AddChild( new SuperuserCodeEntry() );
		reader.AddClass( "mod-reader superuser-scroll" );
		reader.MakeCode();
		reader.ReadOnly = true;
		// A joined 96 KiB bundle can exceed the editor's 64 Ki-character limit. Never hide its tail.
		var limit = SuperuserUiLimits.MostCodeLength;
		if ( source.Length <= limit ) { LoadSource( reader, source ); return; }
		var split = SuperuserCodeText.LineStart( source, limit );
		if ( source.Length - split > limit )
		{
			split = limit;
			if ( char.IsHighSurrogate( source[split - 1] ) || source[split - 1] == '\r' ) split--;
		}
		var pager = body.AddChild( new SuperuserPager() );
		pager.Set( 0, 2 );
		System.Action<int> turn = page => LoadSource( reader, page == 0 ? source.Substring( 0, split ) : source.Substring( split ) );
		pager.Changed = turn;
		turn( 0 );
	}

	static void LoadSource( SuperuserCodeEntry reader, string text )
	{
		reader.LoadText( text );
		reader.ScrollOffset = Vector2.Zero;
		reader.Paint( SBStudioHints.Highlight( reader.Source ), 0 );
	}
}
