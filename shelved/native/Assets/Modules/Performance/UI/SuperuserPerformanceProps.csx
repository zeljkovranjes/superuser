/// <summary>Host-ranked footprints and a read-only owner inspector. The menu owns all page caches.</summary>
public sealed class SuperuserPerformanceProps
{
	public const string Styles = "/Modules/Performance/UI/SuperuserPerformanceProps.scss";
	SuperuserPerformancePropPage _players;
	SuperuserPerformancePropPage _models;
	SuperuserPerformancePropPage _view;
	SuperuserPerformancePropPage _detail;
	SuperuserMenuData _data;
	SuperuserModal _dialog;
	System.Func<bool> _validTarget;
	JsonArray _classes;
	int _npcCount;
	int _request;
	int _version = -1;
	float _next;
	bool _cleanup;
	bool _shown;
	bool _paused;
	Task _loading;

	public bool CanClean => _cleanup;

	public void Build( Sandbox.UI.Panel body )
	{
		_players = new SuperuserPerformancePropPage( this, body, "players", "props" );
		_models = new SuperuserPerformancePropPage( this, body, "models", "" );
		_models.Table.AddClass( "hidden" );
		_view = _players;
	}

	public void Select( bool models, string search )
	{
		var view = models ? _models : _players;
		search = (search ?? "").Trim();
		if ( search.Length > SuperuserMenuQuery.MostSearch ) search = search.Substring( 0, SuperuserMenuQuery.MostSearch );
		if ( view == _view && search == view.Query.Search ) return;
		if ( _view != view )
		{
			_view.Reset();
			_view.Table.AddClass( "hidden" );
			_view = view;
			_view.Table.RemoveClass( "hidden" );
			_classes = null;
			_npcCount = 0;
		}
		if ( search != view.Query.Search )
		{
			view.Query.Search = search;
			view.Query.Page = 0;
		}
		Changed( view );
	}

	public void Changed( SuperuserPerformancePropPage view )
	{
		if ( view == _view ) CloseDialog();
		view.Reset();
		_version = -1;
	}

	public void Shown()
	{
		_data = SuperuserMenuSections.Data( _view.Table );
		_shown = true;
		Changed( _view );
	}

	public void Hidden()
	{
		_shown = false;
		CloseDialog();
		_view.Reset();
		_classes = null;
		_npcCount = 0;
	}

	public void ShowClasses( JsonObject stats )
	{
		if ( _view != _models || !Visible() || (_paused && stats is not null) ) return;
		_classes = stats is null ? null : stats["npcTypes"] as JsonArray;
		_npcCount = stats is null ? 0 : stats["npcs"].GetValue<int>();
		_version = -1;
	}

	public void CleanupAccess( bool allowed )
	{
		if ( _cleanup == allowed ) return;
		_cleanup = allowed;
		if ( !allowed && _validTarget is not null ) CloseDialog();
		_version = -1;
	}

	bool Visible() => _shown && _view.Table.IsValid && _data.Has( SuperuserPerformanceModule.View ) && SuperuserPerformanceFeed.Running( _data, "performance" );

	string Unavailable()
	{
		if ( !SuperuserPerformanceFeed.Running( _data, "propprotection" ) ) return SuperuserLocale.Text( "Prop Protection is off." );
		return _data.Has( "propprotection.owner" ) ? "" : SuperuserLocale.Text( "You can't see prop owners." );
	}

	bool CanChange() => !_paused && _cleanup && _request == 0 && Visible() && _data.Has( "propprotection.clean" ) && Unavailable() == "";

	public void Update( bool paused )
	{
		if ( !_shown ) return;
		if ( paused != _paused )
		{
			_paused = paused;
			if ( paused && _validTarget is not null ) CloseDialog();
			_version = -1;
		}
		if ( _version != _data.Version() || RealTime.Now >= _next ) Refresh();
		if ( _loading is not null && !_loading.IsCompleted ) return;
		if ( _detail is not null ) _loading = _detail.Reveal();
		else if ( _view == _models ) _loading = _models.Reveal();
	}

	void Refresh()
	{
		_version = _data.Version();
		_next = RealTime.Now + 0.5f;
		if ( !Visible() )
		{
			Hidden();
			return;
		}
		if ( _request != 0 )
		{
			var result = _data.Result( _request );
			if ( result is null || result.State != "pending" ) _request = 0;
		}

		var reason = Unavailable();
		var profiles = SuperuserMenuSections.Root( _view.Table ).Allowed( "players" );
		var clean = reason == "" && !_paused && _cleanup && _request == 0 && _data.Has( "propprotection.clean" );
		_view.Refresh( _data, reason, _paused, profiles, clean, _classes, _npcCount );
		if ( _dialog is null ) return;
		if ( _detail is not null )
		{
			if ( _view.Find( _data, _detail.Query.Key, "" ) is null ) CloseDialog();
			else _detail.Refresh( _data, reason, _paused, false, false, null, 0 );
		}
		else if ( !clean || !_validTarget() ) CloseDialog();
	}

	bool Current( JsonObject item ) => item is not null && Visible() && Unavailable() == "" && _view.Current( _data ) && _view.Page.Items.Contains( item );

	public void Profile( JsonObject item )
	{
		if ( !Current( item ) || !SuperuserMenuSections.Root( _view.Table ).Allowed( "players" ) ) return;
		var id = SuperuserMenuHostRows.Text( item, "id" );
		if ( id != "" ) SuperuserMenuSections.PlayerWindow( _view.Table, id );
	}

	public void Inspect( JsonObject item )
	{
		if ( _paused || _view != _players || !Current( item ) ) return;
		var id = SuperuserMenuHostRows.Text( item, "id" );
		if ( !SuperuserSteamId.IsValid( id ) ) return;
		CloseDialog();
		_dialog = SuperuserModal.Open( _view.Table, "sheet", SuperuserMenuHostRows.Text( item, "name" ), SuperuserLocale.Text( "Models & classes" ) + "  /  " + id );
		_dialog.StyleSheet.Load( Styles );
		_dialog.AddClass( "perf-inspector" );
		_dialog.Tools.AddChild( new SuperuserAvatar() ).Show( id );
		_detail = new SuperuserPerformancePropPage( this, _dialog.Body, "detail", id );
		System.Action closed = Dismiss;
		_dialog.Layer.Closed = closed;
		_version = -1;
	}

	void Dismiss()
	{
		_detail = null;
		_dialog = null;
		_validTarget = null;
	}

	void CloseDialog()
	{
		if ( _dialog is not null && _dialog.IsValid ) _dialog.Close();
		Dismiss();
	}

	public void Freeze( JsonObject item )
	{
		if ( _view != _players || !CanChange() || !Current( item ) || !Manageable( item ) ) return;
		_request = SuperuserMenuSections.Change( _view.Table, "freezeprops " + SuperuserCommandLine.Quote( item["id"].ToString() ), "", "" );
	}

	public static bool Manageable( JsonObject item ) => item is not null && SuperuserMenuHostRows.Bool( item, "canManage" )
		&& item["props"].GetValue<int>() > 0 && SuperuserSteamId.IsValid( SuperuserMenuHostRows.Text( item, "id" ) );

	/// <summary>Retain the target, never a pooled row or rank. A refreshed model must still have the same host token.</summary>
	public void Confirm( JsonObject item )
	{
		if ( !CanChange() || !Current( item ) ) return;
		var model = _view == _models;
		var id = item["id"].ToString();
		var target = model ? item["model"].ToString() : id;
		var token = SuperuserMenuHostRows.Text( item, "token" );
		if ( model ? token == "" : !Manageable( item ) ) return;
		System.Func<bool> valid = () => model ? _models.Find( _data, target, token ) is not null : Manageable( _players.Find( _data, id, "" ) );
		var command = (model ? "cleanmodel " : "cleanprops ") + SuperuserCommandLine.Quote( model ? token : id );
		var count = item[model ? "count" : "props"].ToString();
		var message = model ? "Remove all player-spawned copies across the map, including your own? Protected owners keep theirs."
			: "Remove every prop this player currently owns, across all models?";
		var text = SuperuserLocale.Text( message ) + "\n" + SuperuserLocale.Format( "Last count: {0}. This can't be undone.", count, null, null );
		Ask( model ? "Clear all copies?" : "Clear this player's props?", text, command, valid );
		if ( model )
		{
			SuperuserText.Clip( _dialog.Body.AddChild( new Sandbox.UI.Label( item["title"].ToString(), "modal-text" ) ) );
			SuperuserText.Clamp( _dialog.Body.AddChild( new Sandbox.UI.Label( target, "modal-text" ) ), 3, 21f );
		}
		var who = _dialog.Body.AddChild<Sandbox.UI.Panel>( "perf-target" );
		who.AddChild( new SuperuserAvatar() ).Show( id );
		var owners = model ? item["owners"].ToString() : item["name"].ToString() + " (" + id + ")";
		SuperuserText.Clip( who.AddChild( new Sandbox.UI.Label( owners, "modal-text" ) ) );
	}

	public void Category( string category, string source, string title )
	{
		if ( !CanChange() ) return;
		System.Func<bool> valid = () => category == "props" ? _view.Current( _data )
			: _view == _models && _classes is not null && (category == "npcs" ? _npcCount > 0 : category == "npc" && _models.HasClass( _classes, source ));
		if ( !valid() ) return;
		var command = "cleancategory " + category + " confirm";
		if ( category == "npc" ) command += " " + SuperuserCommandLine.Quote( source );
		var target = category == "npc" ? "all NPCs of this type: " + source : "all player-spawned " + title;
		var message = "Remove " + target + ", including your own? Map objects and protected players' creations are kept. This can't be undone.";
		Ask( "Clear " + title + "?", message, command, valid );
	}

	void Ask( string title, string message, string command, System.Func<bool> valid )
	{
		CloseDialog();
		var modal = SuperuserModal.Open( _view.Table, "sm", SuperuserLocale.Text( title ), "" );
		_dialog = modal;
		_validTarget = valid;
		modal.StyleSheet.Load( Styles );
		modal.AddClass( "confirm" );
		modal.Body.AddChild( new Sandbox.UI.Label( message, "modal-text" ) );
		System.Action closed = Dismiss;
		modal.Layer.Closed = closed;
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		System.Action yes = () =>
		{
			if ( _dialog != modal || modal.Layer.IsClosing ) return;
			if ( CanChange() && valid() ) _request = SuperuserMenuSections.Change( _view.Table, command, "", "" );
			modal.Close();
		};
		modal.AddAction( SuperuserLocale.Text( "Clear" ), "destructive danger", yes );
	}

	/// <summary>Export only the last matching owner and global model queries, never detail pages or cleanup tokens.</summary>
	public JsonObject Report()
	{
		var report = new JsonObject();
		if ( _view is null || !_view.Table.IsValid ) return report;
		var data = SuperuserMenuSections.Data( _view.Table );
		if ( !data.Has( SuperuserPerformanceModule.View ) || !data.Has( "propprotection.owner" ) || !SuperuserPerformanceFeed.Running( data, "propprotection" ) ) return report;
		foreach ( SuperuserMenuPage page in data.Pages() )
		{
			if ( page.Stamp == 0 || page.Stale || page.State == "failed" || page.Problem != "" ) continue;
			if ( !_players.Query.Same( page.Query ) && !_models.Query.Same( page.Query ) ) continue;
			var part = new JsonObject();
			part["ageSeconds"] = JsonValue.Create( (int)(RealTime.Now - page.AnsweredAt) );
			part["page"] = JsonValue.Create( page.Query.Page + 1 );
			part["count"] = JsonValue.Create( page.Count );
			part["sort"] = JsonValue.Create( page.Query.Key == "" ? "count" : page.Query.Key );
			var items = new JsonArray();
			for ( int i = 0; i < page.Items.Count && i < SuperuserMenuPage.PageSize; i++ )
			{
				var item = page.Items[i] as JsonObject;
				var copy = JsonNode.Parse( item.ToJsonString() ) as JsonObject;
				copy.Remove( "token" );
				items.Add( copy );
			}
			part["items"] = items;
			report[page.Query.Key == "" ? "models" : "players"] = part;
		}
		return report;
	}
}
