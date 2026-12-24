/// <summary>Owner-only inventory in Settings. Never show a speculative change, even while the confirmation is open.</summary>
public sealed class SuperuserSharedStats
{
	public const string Category = "core/shared-stats";
	public SuperuserPropertySection Panel;
	SuperuserMenuData _data;
	int _viewer;
	public bool Current => _data.IsOwner() && _viewer == _data.ViewerVersion && Panel.IsValid();
	SuperuserIconButton _refresh;
	SuperuserModal _warning;
	Sandbox.UI.Label _status;
	List<SuperuserSharedStat> _stats = new List<SuperuserSharedStat>();
	List<Sandbox.UI.Label> _examples = new List<Sandbox.UI.Label>();
	string _words, _reply;
	bool _wanted, _pending, _stale = true;

	public SuperuserSharedStats( Sandbox.UI.Panel column, SuperuserMenuData data )
	{
		_data = data;
		_viewer = data.ViewerVersion;
		_words = (SuperuserSharedStat.Title + " " + SuperuserLocale.Text( SuperuserSharedStat.Title )).ToLowerInvariant();
		Panel = column.AddChild( new SuperuserPropertySection( SuperuserSharedStat.Title, true ) );
		Panel.AsCategory( Category, "", true );
		Panel.AddClass( "shared-stats" );
		var info = Panel.Content.AddChild<Sandbox.UI.Panel>( "sharing-info" );
		_status = info.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Loading…" ), "settings-description" ) );
		System.Action reload = () => { _stale = true; };
		_refresh = info.AddChild( new SuperuserIconButton( "reset", SuperuserLocale.Text( "Refresh" ), "", reload ) );
	}

	public void Hide()
	{
		if ( _warning is not null && _warning.IsValid() ) _warning.Close();
		_stale = true;
	}

	public bool Show( bool selected, string[] terms, bool modified )
	{
		var searching = terms is not null || modified;
		if ( selected && !_wanted ) _stale = true;
		_wanted = selected || searching;
		var visible = !searching;
		if ( _wanted )
		{
			Panel.SetClass( "searching", searching );
			for ( int i = 0; i < _stats.Count; i++ )
			{
				var match = _stats[i].Matches( terms, _words, modified );
				Panel.Rows[i].SetClass( "hidden", !match );
				if ( match ) visible = true;
			}
		}
		Panel.SetClass( "hidden", !_wanted || !visible );
		return _wanted && visible;
	}

	public bool Update()
	{
		if ( !Current ) return false;
		if ( _stale && _wanted && !_pending && !SBClient.Busy() ) Request( "list", "" );
		if ( _reply is null ) return false;
		var text = _reply;
		_reply = null;
		_pending = false;
		_refresh.SetEnabled( true, "" );
		Read( text );
		return true;
	}

	void Request( string action, string key )
	{
		if ( _pending || !Current ) return;
		_pending = true;
		_stale = false;
		_refresh.SetEnabled( false, "" );
		_status.Text = SuperuserLocale.Text( "Loading…" );
		for ( int i = 0; i < Panel.Rows.Count; i++ ) Panel.Rows[i].Toggle.AddClass( "disabled" );
		var query = new JsonObject();
		query["action"] = JsonValue.Create( action );
		query["key"] = JsonValue.Create( key );
		// A listen host can reply inside the click. Apply it on the next section update.
		System.Action<string> received = text => { if ( Current ) _reply = text; };
		SBClient.Send( "sharing", query.ToJsonString(), received );
	}

	void Read( string text )
	{
		var items = new List<SuperuserSharedStat>();
		var problem = "";
		try
		{
			var reply = SuperuserJson.Parse( text );
			problem = SuperuserJson.Text( reply, "error", 256, SuperuserSharedStat.Title );
			if ( problem == "" )
			{
				var rows = SuperuserJson.Array( reply, "rows", 96, SuperuserSharedStat.Title );
				for ( int i = 0; i < rows.Count; i++ ) items.Add( new SuperuserSharedStat( SuperuserJson.Item( rows, i, SuperuserSharedStat.Title ) ) );
			}
		}
		catch ( Exception )
		{
			items.Clear();
			problem = "Invalid sharing request.";
		}
		if ( problem != "" )
		{
			if ( problem != "Server owner required." && problem != "Unknown game." && problem != "Invalid sharing request." && problem != "Property unavailable."
				&& problem != "At most 32 shared properties." && problem != "Could not save shared properties." ) problem = "Try again in a moment.";
			_status.Text = SuperuserLocale.Text( problem );
		}
		else _status.Text = SuperuserLocale.Text( items.Count == 0 ? "No player stats were found to share. Sandbox needs no setup here."
			: "Modules can show shared stats to everyone. Only you can see the examples below." );
		Bind( items );
	}

	void Bind( List<SuperuserSharedStat> items )
	{
		// The host lists approved entries first. Keep a switch under the cursor after a change.
		items.Sort( ( a, b ) => a.Label == b.Label ? string.CompareOrdinal( a.Key, b.Key ) : string.CompareOrdinal( a.Label, b.Label ) );
		var rebuild = items.Count != _stats.Count;
		for ( int i = 0; !rebuild && i < items.Count; i++ )
			rebuild = items[i].Key != _stats[i].Key || items[i].Label != _stats[i].Label || items[i].Source != _stats[i].Source;
		_stats = items;
		if ( rebuild )
		{
			for ( int i = 0; i < Panel.Rows.Count; i++ ) Panel.Rows[i].Delete( true );
			Panel.Rows.Clear();
			_examples.Clear();
		}
		for ( int i = 0; i < items.Count; i++ )
		{
			var stat = items[i];
			if ( rebuild ) Add( i, stat );
			var row = Panel.Rows[i];
			Literal( _examples[i], stat.Example );
			_examples[i].SetClass( "hidden", stat.Example == "" );
			row.SetClass( "is-modified", stat.Modified );
			row.Toggle.Default = stat.Enabled;
			row.Toggle.Set( stat.Enabled, false );
			row.Toggle.SetClass( "disabled", !stat.Editable );
			row.Toggle.AcceptsFocus = stat.Editable;
		}
	}

	static void Literal( Sandbox.UI.Label label, string text )
	{
		label.IsRich = false;
		label.Tokenize = false;
		label.Text = text;
		label.SetClass( "superuser-cjk", SuperuserLocale.HasCjkCharacters( text ) );
	}

	void Add( int index, SuperuserSharedStat stat )
	{
		var row = Panel.Add( new SuperuserPropertyRow( stat.Label, "toggle" ) );
		var words = row.GetChild( 0, false );
		words.Tooltip = stat.Key;
		Literal( (Sandbox.UI.Label)words.GetChild( 0, false ), stat.Label );
		Literal( words.AddChild( new Sandbox.UI.Label( "", "settings-description" ) ), stat.Source );
		_examples.Add( row.AddChild( new Sandbox.UI.Label( "", "sharing-example" ) ) );
		var toggle = row.AddToggle();
		System.Action<bool> change = on =>
		{
			if ( !row.IsValid() || !Current ) return;
			var current = _stats[index];
			toggle.Set( current.Enabled, false );
			if ( _pending || !current.Editable || current.Enabled == on ) return;
			if ( !current.Warn ) { Request( on ? "allow" : "deny", current.Key ); return; }
			Confirm( row, current );
		};
		toggle.Changed = change;
	}

	void Confirm( SuperuserPropertyRow row, SuperuserSharedStat stat )
	{
		var modal = SuperuserModal.Open( row, "md", SuperuserLocale.Text( "Share this stat?" ), "" );
		_warning = modal;
		var identity = modal.Body.AddChild( new Sandbox.UI.Label( "", "modal-text" ) );
		identity.Style.Set( "word-break", "break-word" );
		Literal( identity, stat.Label + " · " + stat.Source + "\n" + stat.Key );
		modal.Body.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Everyone will be able to see this. In games with secret roles, this can give players away." ), "modal-text" ) );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		System.Action allow = () =>
		{
			if ( modal.Layer.IsClosing ) return;
			modal.Close();
			if ( row.IsValid() && _stats.Contains( stat ) ) Request( "allow", stat.Key );
		};
		modal.AddAction( SuperuserLocale.Text( "Share" ), "destructive danger", allow );
	}
}
